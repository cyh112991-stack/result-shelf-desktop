using System;
class ReplyTest {
    static int Main(){
        var answer=Local.Parse(new[]{
            "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\",\"turn_id\":\"a\",\"last_agent_message\":\"中文\\n正文\"},\"timestamp\":\"2026-01-01T09:00:00Z\"}",
            "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\",\"turn_id\":\"x\",\"root_turn_id\":\"y\",\"last_agent_message\":\"nested\"}}",
            "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}"
        });
        if(answer.Text!="中文\n正文"||answer.Turn!="a")return 1;
        if(ResultThreads.Title("项目周报 · 初版")!="项目周报")return 2;
        if(ResultThreads.Title("工具 1.2")!="工具 1.2")return 3;
        try{Local.Valid("../bad");return 4;}catch{}
        try{Local.Parse(new string[0]);return 5;}catch{}
        var root=System.IO.Path.GetFullPath("save-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Environment.SetEnvironmentVariable("RESULT_SHELF_HOME",null);
        if(ResultCopy.Root()!=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"工作结果"))return 6;
        Environment.SetEnvironmentVariable("RESULT_SHELF_HOME",root);
        if(ResultCopy.Root()!=root||System.IO.Directory.Exists(root))return 7;
        try{Local.Save("../bad",answer);return 8;}catch{}
        if(System.IO.Directory.Exists(root))return 9;
        string text=Local.Save("演示",answer);
        if(System.IO.Path.GetDirectoryName(text)!=root||System.IO.File.ReadAllText(text)!=answer.Text||System.IO.Directory.GetDirectories(root).Length!=0)return 10;
        Console.WriteLine("PASS: no startup folders, direct TXT save and safe names.");
        var chats=new[]{new Chat{Id="1",Title="周报"},new Chat{Id="2",Title="会议纪要"}};
        if(ActiveChat.Match(chats,new[]{"ChatGPT","周报"})!=chats[0])return 11;
        if(ActiveChat.Match(chats,new[]{"会议纪要 ▾"})!=chats[1])return 12;
        if(ActiveChat.Match(chats,new[]{"会议…"})!=null||ActiveChat.Match(chats,new[]{"ChatGPT"})!=null)return 13;
        if(ActiveChat.Match(chats,new[]{"会议纪要","周报"})!=null)return 14;
        if(ActiveChat.Match(new[]{chats[0],new Chat{Id="3",Title="周报"}},new[]{"周报"})!=null)return 15;
        foreach(var z in new[]{1f,1.25f,1.5f,2f}){
            var bounds=new System.Drawing.Rectangle(50,90,1100,850);
            int side=(int)Math.Round(28*z);
            foreach(bool over in new[]{false,true})foreach(bool busy in new[]{false,true})
            using(var icon=BookmarkIcon.Render(side,side,over,busy)){
                int ink=0;
                for(int x=0;x<side;x++)for(int y=0;y<side;y++){
                    int alpha=icon.GetPixel(x,y).A;
                    if(alpha==0)return 20;
                    if(alpha>100)ink++;
                }
                if(ink<25||ink>side*side/4||icon.GetPixel(0,0).A>1)return 21;
            }
            var share=new System.Drawing.Rectangle(825,120,(int)(32*z),(int)(32*z));
            var save=FloatButton.LeftOfShare(share,z);
            if(share.Left-save.X-(int)Math.Round(28*z)!=(int)Math.Round(6*z)||
               Math.Abs(save.Y+14*z-share.Top-share.Height/2)>1)return 18;
            if(!FloatButton.FixedAnchor(bounds,0,z).IsEmpty)return 19;
            for(int j=1;j<3;j++){
                var pt=FloatButton.FixedAnchor(bounds,j,z);
                if(!bounds.Contains(new System.Drawing.Rectangle(pt,new System.Drawing.Size((int)(28*z),(int)(28*z)))))return 16;
                var moved=bounds;moved.Offset(99,21);pt.Offset(99,21);
                if(FloatButton.FixedAnchor(moved,j,z)!=pt)return 17;
            }
        }
        Console.WriteLine("PASS: switched, ambiguous, truncated and duplicate titles. Three fixed positions at four DPI settings.");
        Console.WriteLine("PASS: completed reply, subturn exclusion, names, missing reply.");
        return 0;
    }
}
