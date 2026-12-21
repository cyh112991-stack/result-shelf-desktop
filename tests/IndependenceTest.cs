using System;
using System.IO;
using System.Linq;
class IndependenceTest{
 static int Main(){
  string dir=Path.GetFullPath("work/float/snapshot-"+Guid.NewGuid().ToString("N").Substring(0,8));
  string src=Path.Combine(dir,"对话 2"), dst=Path.Combine(dir,"结果"), outdir=Path.Combine(src,"outputs");
  Directory.CreateDirectory(Path.Combine(outdir,"nested"));
  string file=Path.Combine(outdir,"待处理 (2).zip"),other=Path.Combine(outdir,"nested","待处理 (2).zip");
  File.WriteAllText(file,"one");File.WriteAllText(other,"two");
  string link="[下载](<"+file.Replace("\\","/")+">)";
  string data="## 独立性\n"+link+" ![图](<"+other+">) "+link;
  var a=ResultCopy.Capture("同名工作",data,src,dst);
  File.WriteAllText(file,"changed");
  var b=ResultCopy.Capture("同名工作",data,src,dst);
  if(a.Folder==b.Folder||a.Files!=2||a.Body.Contains("对话 2"))return 2;
  Directory.Move(src,Path.Combine(dir,"已归档"));
  if(File.ReadAllText(Path.Combine(a.Folder,"01-待处理 (2).zip"))!="one"||
    File.ReadAllText(Path.Combine(a.Folder,"02-待处理 (2).zip"))!="two"||
    File.ReadAllText(Path.Combine(b.Folder,"01-待处理 (2).zip"))!="changed"||
    !File.ReadAllText(a.Report).Contains("02-待处理 (2).zip"))return 3;
  try{ResultCopy.Capture("missing",data,src,dst);return 4;}catch(FileNotFoundException){}
  Console.WriteLine("PASS: two snapshots, repeated link, same filenames, CJK, spaces, original directory unavailable, missing-file guard.");
  return 0;
 }
}
