using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

// The snapshot is independent of both rollouts. Only linked local deliverables
// are copied. Source files and the user's existing archives are never replaced.
sealed class ResultCopy {
    public string Folder,Report,Body;
    public int Files;
    static readonly Regex Link=new Regex(@"\]\(\s*(?:<(?<path>[^>\r\n]+)>|(?<path>(?:[^()\r\n]|\([^()\r\n]*\))+?))\s*\)",RegexOptions.Compiled,TimeSpan.FromSeconds(2));
    static readonly Regex Absolute=new Regex(@"^(?:file:/+|/?[A-Za-z]:[\\/])",RegexOptions.IgnoreCase);
    static string Hash(string p){
        using(var sha=SHA256.Create())using(var stream=File.OpenRead(p))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    static string Label(string value){
        foreach(char c in Path.GetInvalidFileNameChars())value=value.Replace(c,'_');
        value=value.Trim().TrimEnd('.');
        if(value.Length>46)value=value.Substring(0,46).TrimEnd('.');
        if(value.Length==0)value="工作结果";
        try{return Local.Valid(value);}catch{return "结果_"+value;}
    }
    public static string Root(){
        var appData=Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var file=Path.Combine(appData,"ResultShelf","folders.json");
        if(!File.Exists(file))return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"ResultShelf","结果");
        var json=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(file,Local.Utf));
        var root=Local.Get(json,"Results")??Local.Get(json,"results");
        if(String.IsNullOrEmpty(root)||!Regex.IsMatch(root,@"^[A-Za-z]:[\\/]")||!Directory.Exists(root))throw new Exception("结果目录不可用，请检查本地磁盘。");
        return Path.GetFullPath(root);
    }
    static bool Below(string file,string folder){
        return file.StartsWith(Path.GetFullPath(folder).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    static string Url(string p){
        return p.Replace('\\','/').Replace("%","%25").Replace("#","%23");
    }
    public static ResultCopy Capture(string title,string content,string sourceDirectory,string root){
        var result=new ResultCopy();
        string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
        string dest=Path.Combine(root,Label(title),"独立副本",stamp);
        string temp=dest+".partial";
        if(!Path.IsPathRooted(sourceDirectory)||Below(dest,sourceDirectory))throw new Exception("请将工作结果目录设在原对话目录以外。");
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        string body=Link.Replace(content,delegate(Match m){
            string raw=m.Groups["path"].Value.Trim();
            if(Regex.IsMatch(raw,@"^(sandbox:|/workspace/|/mnt/data/|file://[^/])",RegexOptions.IgnoreCase))
                throw new IOException("此链接还没有独立的本机副本，请先下载文件并提供本地链接。");
            if(!Absolute.IsMatch(raw)){
                if(Regex.IsMatch(raw,@"^(?:\./)?outputs[/\\]",RegexOptions.IgnoreCase))
                    raw=Path.Combine(sourceDirectory,raw);
                else return m.Value;
            }
            if(raw.StartsWith("file:",StringComparison.OrdinalIgnoreCase))raw=new Uri(raw).LocalPath;
            else raw=Uri.UnescapeDataString(raw.TrimStart('/'));
            if(!Regex.IsMatch(raw,@"^[A-Za-z]:[\\/]")||raw.IndexOf(':',2)>=0)throw new IOException("请使用本机文件路径。");
            string path=Path.GetFullPath(raw);
            if(!Below(path,Path.Combine(sourceDirectory,"outputs"))&&!Below(path,root))
                throw new IOException("文件不在本次交付目录或结果目录中，请先将文件放入 outputs 并更新链接。\n"+Path.GetFileName(path));
            if(!File.Exists(path))throw new FileNotFoundException("无法复制，未找到交付文件："+Path.GetFileName(path));
            for(string check=path;!String.IsNullOrEmpty(check);check=Path.GetDirectoryName(check)){
                if((File.GetAttributes(check)&FileAttributes.ReparsePoint)!=0)throw new IOException("请先将链接文件保存为普通本地文件。");
            }
            string name;
            if(!files.TryGetValue(path,out name)){
                name=(files.Count+1).ToString("00")+"-"+Path.GetFileName(path);
                files.Add(path,name);
            }
            return "](<"+Url(Path.Combine(dest,name))+">)";
        });
        Directory.CreateDirectory(temp);
        var written=new List<string>();
        try{
            var checks=new StringBuilder();
            foreach(var file in files){
                var tmp=Path.Combine(temp,file.Value);
                File.Copy(file.Key,tmp,false);written.Add(tmp);
                var hash=Hash(tmp);
                if(hash!=Hash(file.Key))throw new IOException("副本校验失败："+file.Value);
                checks.AppendLine(hash+"  "+file.Value);
            }
            const string report="工作结果.md";
            string reportPath=Path.Combine(temp,report);
            File.WriteAllText(reportPath,body,Local.Utf);written.Add(reportPath);
            if(File.ReadAllText(reportPath,Local.Utf)!=body)throw new IOException("正文校验失败。");
            checks.AppendLine(Hash(reportPath)+"  "+report);
            string manifest=Path.Combine(temp,"SHA256.txt");
            File.WriteAllText(manifest,checks.ToString(),Local.Utf);written.Add(manifest);
            Directory.Move(temp,dest);
            result.Folder=dest;result.Report=Path.Combine(dest,report);result.Files=files.Count;
            result.Body=body+"\n\n[打开独立保存的汇报](<"+Url(result.Report)+">)";
            return result;
        }catch{
            foreach(var p in written)try{File.Delete(p);}catch(IOException){}
            try{Directory.Delete(temp,false);}catch(IOException){}
            throw;
        }
    }
}

