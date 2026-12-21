using System;
using System.IO;
using System.Linq;

// Local skill entry point. Never sends a message or invokes a model.
sealed class Snapshot {
    public static int Main(string[] args){
        Console.OutputEncoding=Local.Utf;
        try{
            if(args.Length>1)throw new ArgumentException("最多接受一个工作名称。");
            string id=Environment.GetEnvironmentVariable("CODEX_THREAD_ID");
            Guid parsed;
            if(!Guid.TryParseExact(id,"D",out parsed))throw new Exception("未取得当前本地对话标识。");
            var chat=Local.Chats().FirstOrDefault(c=>c.Id==id);
            string title=ResultThreads.Title(args.Length==1?args[0]:chat==null?"工作结果":chat.Title);
            var answer=Local.Read(id);
            var copy=ResultCopy.Capture(title,answer.Text,Environment.CurrentDirectory,ResultCopy.Root());
            Console.WriteLine(Local.Json.Serialize(new {title=title,report=copy.Report,folder=copy.Folder,files=copy.Files}));
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
    }
}
