using UIA=System.Windows.Automation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Chat {
    public string Id, Title;
    public override string ToString(){return Title+"  ·  "+Id.Substring(Id.Length-6);}
}
class Answer {
    public string Text, Turn;
    public DateTime When;
}
static class Local {
    public static readonly string Root=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    public static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=32*1024*1024};
    public static readonly UTF8Encoding Utf=new UTF8Encoding(false);
    public static string Get(Dictionary<string,object> d,string k){object o;return d.TryGetValue(k,out o)?o as string:null;}
    public static IEnumerable<string> Lines(string path){
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var sr=new StreamReader(f,Utf)){
            string s;while((s=sr.ReadLine())!=null)yield return s;
        }
    }
    public static List<Chat> Chats(){
        var result=new List<Chat>();
        var seen=new HashSet<string>();
        foreach(string line in Lines(Path.Combine(Root,"session_index.jsonl")).Reverse()){
            try{
                var obj=Json.Deserialize<Dictionary<string,object>>(line);
                string id=Get(obj,"id"), title=Get(obj,"thread_name");
                Guid guid;
                if(Guid.TryParseExact(id,"D",out guid) && seen.Add(id) && !String.IsNullOrWhiteSpace(title))
                    result.Add(new Chat{Id=id,Title=title});
            }catch(ArgumentException){}
        }
        return result;
    }
    public static Answer Read(string id){
        Guid guid;
        if(!Guid.TryParseExact(id,"D",out guid))throw new Exception("请先选择来源对话。");
        var path=Directory.EnumerateFiles(Path.Combine(Root,"sessions"),"rollout-*-"+id+".jsonl",SearchOption.AllDirectories).SingleOrDefault();
        if(path==null)throw new Exception("找不到这条对话的本地记录。请选择其他本地对话。");
        return Parse(Lines(path));
    }
    public static Answer Parse(IEnumerable<string> lines){
        Answer result=null;
        foreach(string s in lines){
            if(!s.Contains("\"task_complete\"") || !s.Contains("\"event_msg\""))continue;
            try{
                var row=Json.Deserialize<Dictionary<string,object>>(s);
                if(Get(row,"type")!="event_msg")continue;
                var body=row["payload"] as Dictionary<string,object>;
                if(body==null||Get(body,"type")!="task_complete")continue;
                string turn=Get(body,"turn_id"), root=Get(body,"root_turn_id");
                if(String.IsNullOrEmpty(turn)||(!String.IsNullOrEmpty(root)&&root!=turn))continue;
                string message=Get(body,"last_agent_message");
                result=String.IsNullOrWhiteSpace(message)?null:new Answer{Turn=turn,Text=message,When=DateTimeOffset.Parse(Get(row,"timestamp")).LocalDateTime};
            }catch(ArgumentException){result=null;}
        }
        if(result==null)throw new Exception("未找到已完成的正文，等待回复完成后再刷新。");
        return result;
    }
    public static string Valid(string value){
        value=value.Trim();
        if(value.Length<1||value.Length>70||value.IndexOfAny(Path.GetInvalidFileNameChars())>=0||value.EndsWith(".")||
            Regex.IsMatch(value,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase))
            throw new Exception("请填写 1 到 70 字的有效工作名称，避免路径符号。");
        return value;
    }
    public static string Save(string job,Answer a){
        job=Valid(job);
        string folder=ResultCopy.Root();
        Directory.CreateDirectory(folder);
        string target=Path.Combine(folder,job+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".txt");
        using(var s=new FileStream(target,FileMode.CreateNew,FileAccess.Write))
        using(var writer=new StreamWriter(s,Utf)){writer.Write(a.Text);}
        if(File.ReadAllText(target,Utf)!=a.Text)throw new IOException("保存后校验失败。");
        return target;
    }
}
class Preview:Form {
    readonly ComboBox chats=new ComboBox();
    readonly TextBox job=new TextBox(), body=new TextBox();
    readonly Label status=new Label();
    readonly Button save=new Button(), send=new Button();
    readonly Color accent=Color.FromArgb(23,103,80);
    Answer answer;
    public string Chosen,SelectedTitle;
    public Answer ToPublish;
    readonly HashSet<string> saved;
    void Put(Control c,int x,int y,int w,int h,string s){
        c.SetBounds(x,y,w,h);c.Text=s;Controls.Add(c);
    }
    public Preview(string id,HashSet<string> savedTurns){
        Chosen=id;saved=savedTurns;Text="工作结果  ·  保存回复  ·  DEMO 测试中";
        Font=new Font("Microsoft YaHei UI",10); BackColor=Color.White; ForeColor=Color.FromArgb(35,43,49);
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;MinimizeBox=false;
        ClientSize=new Size(562,513);StartPosition=FormStartPosition.CenterScreen;TopMost=true;
        Put(new Label(),20,18,510,23,"请选择并核对来源对话，本次选择不会影响下次自动识别");
        chats.DropDownStyle=ComboBoxStyle.DropDownList;
        Put(chats,20,46,436,28,"");
        var reload=new Button();Put(reload,464,44,78,30,"刷新");
        Put(new Label(),20,90,100,25,"工作名称");Put(job,111,87,431,27,"");
        Put(status,20,130,520,24,"请选择来源对话");status.ForeColor=accent;
        body.Multiline=true;body.ReadOnly=true;body.ScrollBars=ScrollBars.Vertical;body.BackColor=Color.FromArgb(246,248,248);
        body.BorderStyle=BorderStyle.FixedSingle;Put(body,20,158,522,246,"");
        Put(new Label{ForeColor=Color.DimGray},20,415,530,44,"新建结果对话会把正文发给 Codex，并将汇报与链接中的本地文件保存到独立目录。");
        var cancel=new Button();Put(cancel,20,463,78,34,"取消");cancel.Click+=(o,e)=>Close();CancelButton=cancel;
        Put(save,233,463,145,34,"仅保存 TXT");Put(send,386,463,156,34,"新建结果对话");
        send.FlatStyle=FlatStyle.Flat;send.FlatAppearance.BorderSize=0;send.BackColor=accent;send.ForeColor=Color.White;
        chats.SelectedIndexChanged+=(o,e)=>{var c=chats.SelectedItem as Chat;if(c!=null){Chosen=c.Id;job.Text=ResultThreads.Title(c.Title);}LoadAnswer();};
        Shown+=(o,e)=>ListChats();
        reload.Click+=(o,e)=>{string prior=job.Text;string last=Chosen;ListChats();if(Chosen==last&&prior.Length>0)job.Text=prior;};
        save.Click+=(o,e)=>Run(false);send.Click+=(o,e)=>Run(true);
    }
    void ListChats(){
        save.Enabled=send.Enabled=false;body.Clear();answer=null;
        try{
            chats.Items.Clear();
            var all=Local.Chats();chats.Items.AddRange(all.Cast<object>().ToArray());
            int n=all.FindIndex(t=>t.Id==Chosen);
            if(n>=0)chats.SelectedIndex=n;else status.Text="请选择一条本地对话";
        }catch(Exception ex){body.Text=ex.Message;}
    }
    void LoadAnswer(){
        answer=null;body.Clear();save.Enabled=send.Enabled=false;
        if(chats.SelectedIndex<0)return;
        try{
            answer=Local.Read(Chosen);
            body.Text=answer.Text.Replace("\r\n","\n").Replace("\n","\r\n");body.SelectionStart=0;
            status.Text="最近已完成的回复    "+answer.When.ToString("yyyy-MM-dd HH:mm:ss")+"    ·    "+answer.Text.Length+" 字符";
            save.Enabled=!saved.Contains(answer.Turn);send.Enabled=true;
            if(!save.Enabled)status.Text+="    ·    已保存";
        }catch(Exception ex){status.Text="暂时无法读取";body.Text=ex.Message;}
    }
    void Run(bool publish){
        try{
            string name=publish?ResultThreads.Title(job.Text):Local.Valid(job.Text);
            if(answer==null)return;
            var live=Local.Read(Chosen);
            if(live.Turn!=answer.Turn||live.Text!=answer.Text){LoadAnswer();MessageBox.Show(this,"有新回复，已更新预览，请重新确认。");return;}
            if(publish){
                ToPublish=answer;SelectedTitle=name;DialogResult=DialogResult.OK;Close();return;
            }
            save.Enabled=false;string file=Local.Save(name,answer);saved.Add(answer.Turn);
            status.Text="本地 TXT 已保存并核对";
            MessageBox.Show(this,file,"已保存到工作结果",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }catch(Exception ex){save.Enabled=answer!=null&&!saved.Contains(answer.Turn);MessageBox.Show(this,ex.Message,"操作未完成");}
    }
}

static class BookmarkIcon {
    // Win32 window regions clip at whole pixels. Supply premultiplied BGRA
    // to the desktop compositor so even the outermost pixel can blend.
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend{public byte Op,Flags,Opacity,Alpha;}
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Point pt,ref Size size,IntPtr src,ref Point origin,uint key,ref Blend blend,uint flags);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr handle);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,int[] info,uint usage,out IntPtr bits,IntPtr section,uint offset);

    public static Bitmap Render(int w,int h,bool hover,bool busy=false){
        var image=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(image)){
            // Alpha 1 keeps the full target clickable on a layered window.
            g.Clear(Color.FromArgb(1,128,128,128));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.ScaleTransform(w/28f,h/28f);
            if(hover)using(var bg=new SolidBrush(Color.FromArgb(32,128,128,128)))
                g.FillEllipse(bg,0,0,28,28);
            using(var pen=new Pen(busy?Color.FromArgb(26,150,115):Color.FromArgb(104,109,116),1.35f)){
                pen.LineJoin=LineJoin.Round;
                pen.StartCap=pen.EndCap=LineCap.Round;
                if(busy)g.DrawArc(pen,8,8,12,12,-60,275);
                else using(var path=new GraphicsPath()){
                    path.AddArc(9,7.5f,3,3,180,90);
                    path.AddArc(16,7.5f,3,3,270,90);
                    path.AddLines(new[]{new PointF(19,9),new PointF(19,20.5f),new PointF(14,17.3f),new PointF(9,20.5f)});
                    path.CloseFigure();
                    g.DrawPath(pen,path);
                }
            }
        }
        return image;
    }
    public static void Present(IntPtr hwnd,Point at,Bitmap image){
        int w=image.Width,h=image.Height;
        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        var pixels=new byte[w*h*4];
        try{Marshal.Copy(data.Scan0,pixels,0,pixels.Length);}finally{image.UnlockBits(data);}
        IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bits,old=IntPtr.Zero,dib=IntPtr.Zero;
        try{
            int[] info={40,w,-h,0x00200001,0,0,0,0,0,0};
            dib=CreateDIBSection(dc,info,0,out bits,IntPtr.Zero,0);
            if(dc==IntPtr.Zero||dib==IntPtr.Zero)throw new InvalidOperationException("无法建立按钮画布。");
            Marshal.Copy(pixels,0,bits,pixels.Length);
            old=SelectObject(dc,dib);
            var origin=Point.Empty;var sz=image.Size;var blend=new Blend{Opacity=255,Alpha=1};
            if(!UpdateLayeredWindow(hwnd,IntPtr.Zero,ref at,ref sz,dc,ref origin,0,ref blend,2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }finally{
            if(old!=IntPtr.Zero)SelectObject(dc,old);
            if(dib!=IntPtr.Zero)DeleteObject(dib);
            if(dc!=IntPtr.Zero)DeleteDC(dc);
        }
    }
}

static class ActiveChat {
    // Only read visible title-bar labels when the user clicks our own button.
    // No keystrokes, clipboard, screen capture, text patterns or window control.
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder text,int size);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
    static string Clean(string s){
        return Regex.Replace((s??"").Trim(),@"\s+"," ").TrimEnd('▾','⌄','▼').TrimEnd();
    }
    public static Chat Match(IEnumerable<Chat> chats,IEnumerable<string> labels){
        var names=new HashSet<string>(labels.Select(Clean).Where(x=>x.Length>0&&!x.EndsWith("…")&&!x.EndsWith("...")&&
            !Regex.IsMatch(x,@"^(ChatGPT|Codex|分享|Share|新建对话|New chat|最近|Recents|工作结果|项目|Projects|搜索|Search)$",RegexOptions.IgnoreCase)),StringComparer.Ordinal);
        var matches=chats.Where(c=>names.Contains(Clean(c.Title))).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    public static Chat Detect(IntPtr h,Rectangle area,float dpi){
        if(h==IntPtr.Zero||GetForegroundWindow()!=h)return null;
        var chats=Local.Chats();
        var title=new StringBuilder(512);
        GetWindowText(h,title,title.Capacity);
        string caption=Regex.Replace(title.ToString(),@"^(?:ChatGPT|Codex) [—–\-|] | [—–\-|] (?:ChatGPT|Codex)$","");
        var labels=new HashSet<string>{caption};
        // Restrict point lookups to the header row, not conversation contents.
        var y=area.Top+(int)(57*dpi);
        var xMax=Math.Min(area.Right-(int)(135*dpi),area.Left+(int)(760*dpi));
        var cache=new System.Windows.Automation.CacheRequest();
        cache.Add(System.Windows.Automation.AutomationElement.NameProperty);
        cache.Add(System.Windows.Automation.AutomationElement.BoundingRectangleProperty);
        cache.Add(System.Windows.Automation.AutomationElement.ControlTypeProperty);
        cache.Add(System.Windows.Automation.AutomationElement.IsOffscreenProperty);
        using(cache.Activate()){
            for(int x=area.Left+(int)(18*dpi);x<xMax;x+=(int)(30*dpi)){
                if(GetForegroundWindow()!=h)return null;
                if(GetAncestor(WindowFromPoint(new Point(x,y)),2)!=h)continue;
                var hit=System.Windows.Automation.AutomationElement.FromPoint(new System.Windows.Point(x,y));
                if(hit==null)continue;
                var info=hit.Cached;
                var b=info.BoundingRectangle;
                if(info.IsOffscreen||b.IsEmpty||b.Height>48*dpi||b.Top<area.Top+30*dpi||b.Bottom>area.Top+84*dpi)continue;
                var kind=info.ControlType;
                if(kind==System.Windows.Automation.ControlType.Button||kind==System.Windows.Automation.ControlType.Text||
                    kind==System.Windows.Automation.ControlType.MenuItem)labels.Add(info.Name);
            }
        }
        return GetForegroundWindow()==h?Match(chats,labels):null;
    }
}
class FloatButton:Form{
    [StructLayout(LayoutKind.Sequential)]struct Box{public int L,T,R,B;}
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08080080;return p;}}
    // Receive only foreground changes and the tracked process's window geometry.
    // Keep native callbacks rooted until the form closes.
    delegate void WinEvent(IntPtr hook,uint code,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEvent callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    const uint ForegroundChanged=3,WindowMoved=0x800B,SkipOwnProcess=2;
    readonly Timer timer=new Timer{Interval=220};
    readonly WinEvent onWindowEvent;
    readonly int ownPid;
    IntPtr foregroundHook,positionHook,tracked;
    int trackedPid;
    bool following,closing;
    void ReceiveWindowEvent(IntPtr hook,uint code,IntPtr hwnd,int obj,int child,uint thread,uint time){
        if(code==ForegroundChanged||(hwnd==tracked&&obj==0&&child==0))Follow();
    }
    void Track(IntPtr window,int pid){
        if(window==tracked&&pid==trackedPid)return;
        if(positionHook!=IntPtr.Zero){UnhookWinEvent(positionHook);positionHook=IntPtr.Zero;}
        tracked=window;trackedPid=pid;
        if(pid!=0)positionHook=SetWinEventHook(WindowMoved,WindowMoved,IntPtr.Zero,onWindowEvent,(uint)pid,0,SkipOwnProcess);
        int interval=pid!=0?15:220;
        if(timer.Interval!=interval)timer.Interval=interval;
    }
    readonly HashSet<string> saved=new HashSet<string>();
    bool detecting;
    int position;
    static readonly string PositionPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ResultShelfButton-position-v4.txt");
    static int LoadPosition(){
        try{
            int n;
            if(File.Exists(PositionPath)&&int.TryParse(File.ReadAllText(PositionPath),out n)&&n>=0&&n<=2)return n;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return 0;
    }
    void SelectPosition(int slot){
        position=slot;
        try{File.WriteAllText(PositionPath,slot.ToString(),Local.Utf);}
        catch(Exception){tray.ShowBalloonTip(3000,"保存结果","位置仅在本次运行生效。",ToolTipIcon.Warning);}
        Follow();
    }
    bool saving;
    Point anchor;
    bool pressed,hover;
    Bitmap normalImage,hoverImage;
    void DrawButton(){
        if(!IsHandleCreated||IsDisposed||Width<1||Height<1)return;
        if(normalImage==null||normalImage.Size!=Size){
            ReleaseImages();
            normalImage=BookmarkIcon.Render(Width,Height,false,saving||detecting);
            hoverImage=BookmarkIcon.Render(Width,Height,true,saving||detecting);
        }
        BookmarkIcon.Present(Handle,Location,hover?hoverImage:normalImage);
    }
    void ReleaseImages(){
        if(normalImage!=null)normalImage.Dispose();
        if(hoverImage!=null)hoverImage.Dispose();
        normalImage=hoverImage=null;
    }
    readonly ToolTip hint=new ToolTip();
    readonly NotifyIcon tray=new NotifyIcon();
    bool showing;
    public FloatButton(){
        using(var self=Process.GetCurrentProcess()){ownPid=self.Id;}
        onWindowEvent=ReceiveWindowEvent;position=LoadPosition();
        AccessibleName="保存结果";AccessibleRole=AccessibleRole.PushButton;Text="保存结果 · DEMO 测试中";ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;Cursor=Cursors.Hand;
        Size=new Size(28,28);Location=new Point(-2000,-2000);
        var menu=new ContextMenuStrip();
        var preview=menu.Items.Add("选择来源 / 预览",null,(o,e)=>OpenPreview());
        var choices=new ToolStripMenuItem("固定位置");
        string[] names={"分享左侧","右侧中间","右下角"};
        for(int n=0;n<names.Length;n++){
            int slot=n;
            choices.DropDownItems.Add(names[n],null,(o,e)=>{SelectPosition(slot);});
        }
        menu.Items.Add(choices);
        var exit=menu.Items.Add("退出按钮",null,(o,e)=>Close());
        ContextMenuStrip=menu;hint.InitialDelay=180;SetHint();
        menu.Opening+=(o,e)=>{
            preview.Enabled=exit.Enabled=!saving&&!detecting;
            for(int n=0;n<names.Length;n++)((ToolStripMenuItem)choices.DropDownItems[n]).Checked=(n==position);
        };
        tray.Icon=SystemIcons.Application;tray.ContextMenuStrip=menu;tray.Text="工作结果 · DEMO 测试中";tray.Visible=true;
        tray.DoubleClick+=(o,e)=>OpenPreview();
        FormClosed+=(o,e)=>{
            closing=true;timer.Stop();Track(IntPtr.Zero,0);
            if(foregroundHook!=IntPtr.Zero)UnhookWinEvent(foregroundHook);
            timer.Dispose();tray.Visible=false;tray.Dispose();hint.Dispose();ReleaseImages();
        };
        timer.Tick+=(o,e)=>Follow();Shown+=(o,e)=>{
            foregroundHook=SetWinEventHook(ForegroundChanged,ForegroundChanged,IntPtr.Zero,onWindowEvent,0,0,SkipOwnProcess);
            Follow();timer.Start();
        };
        MouseEnter+=(o,e)=>{hover=true;DrawButton();};MouseLeave+=(o,e)=>{hover=false;DrawButton();};
        MouseDown+=(o,e)=>{pressed=e.Button==MouseButtons.Left;};
        MouseCaptureChanged+=(o,e)=>{if(Control.MouseButtons==MouseButtons.None)pressed=false;};
        MouseUp+=(o,e)=>{
            pressed=false;
            if(e.Button==MouseButtons.Left&&ClientRectangle.Contains(e.Location))DetectAndSave();
        };
    }
    void SetHint(){
        hint.SetToolTip(this,"保存结果 · 点击识别当前会话  ·  右键预览或切换固定位置\nDEMO 测试中，请勿用于敏感信息");
    }
    async void DetectAndSave(){
        if(detecting||saving||showing||closing)return;
        IntPtr h=tracked;Box b;
        if(h==IntPtr.Zero||h!=GetForegroundWindow()||!GetWindowRect(h,out b)){OpenPreview();return;}
        float scale=Math.Max(1f,GetDpiForWindow(h)/96f);
        int border=IsZoomed(h)?(int)(8*scale):0;
        var rect=Rectangle.FromLTRB(b.L+border,b.T+border,b.R-border,b.B-border);
        Chat found=null;
        detecting=true;ReleaseImages();DrawButton();
        try{
            var read=System.Threading.Tasks.Task.Run(()=>ActiveChat.Detect(h,rect,scale));
            if(await System.Threading.Tasks.Task.WhenAny(read,System.Threading.Tasks.Task.Delay(2300))==read)found=await read;
        }catch(Exception){found=null;}
        finally{detecting=false;if(!closing){ReleaseImages();DrawButton();}}
        if(closing||h!=GetForegroundWindow())return;
        if(found==null){OpenPreview();return;}
        Publish(found.Id,null,null);
    }
    async void Publish(string id,string title,Answer selected){
        if(saving||closing)return;
        saving=true;ReleaseImages();DrawButton();
        hint.SetToolTip(this,"正在保存独立文件并新建对话…");
        string folder=null,created=null;
        try{
            string msg=await System.Threading.Tasks.Task.Run(delegate{
                var a=selected??Local.Read(id);
                using(var sender=new ResultThreads()){
                    try{return sender.Publish(id,a,title);}
                    finally{created=sender.Created;if(sender.Copy!=null)folder=sender.Copy.Folder;}
                }
            });
            tray.ShowBalloonTip(5000,"工作结果",msg,ToolTipIcon.Info);
        }catch(Exception ex){
            string message=ex.Message;
            if(!String.IsNullOrEmpty(folder))message+="\n独立文件已保留在 "+folder;
            if(!String.IsNullOrEmpty(created))message+="\n已创建对话，请先检查侧栏，避免重复发送。";
            MessageBox.Show(this,message,"未能完成全部保存步骤",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{
            saving=false;ReleaseImages();if(!closing){SetHint();DrawButton();Follow();}
        }
    }
    void OpenPreview(){
        if(showing||saving||detecting)return;
        showing=true;timer.Stop();Track(IntPtr.Zero,0);Hide();tray.Visible=false;
        Answer selected=null;string chosen=null,customTitle=null;
        try{using(var form=new Preview(chosen,saved)){
            if(form.ShowDialog()==DialogResult.OK){
                chosen=form.Chosen;customTitle=form.SelectedTitle;selected=form.ToPublish;SetHint();
            }
        }}
        finally{showing=false;tray.Visible=true;Follow();timer.Start();}
        if(selected!=null)Publish(chosen,customTitle,selected);
    }
    public static Point LeftOfShare(Rectangle share,float z){
        return new Point(share.Left-(int)Math.Round(6*z)-(int)Math.Round(28*z),
            share.Top+(share.Height-(int)Math.Round(28*z))/2);
    }
    static UIA.AutomationElement lastShare;
    static IntPtr lastOwner;
    static Rectangle ShareBounds(UIA.AutomationElement el,Rectangle r,float z){
        if(el==null)return Rectangle.Empty;
        var info=el.Current;
        var b=info.BoundingRectangle;
        if(!b.IsEmpty&&b.Width<=72*z&&b.Height<=52*z&&b.Width>=14*z&&b.Height>=14*z&&
           b.Left>=r.Left+48*z&&b.Right<=r.Right&&b.Top>=r.Top+16*z&&b.Bottom<=r.Top+96*z&&
           !info.IsOffscreen&&info.ControlType==UIA.ControlType.Button&&
           Regex.IsMatch((info.Name??"").Trim(),@"^(分享|共享|Share)(此对话|对话|聊天|链接| conversation| chat| link)?(\s*[\(（].*)?$",RegexOptions.IgnoreCase))
            return Rectangle.FromLTRB((int)Math.Round(b.Left),(int)Math.Round(b.Top),(int)Math.Round(b.Right),(int)Math.Round(b.Bottom));
        return Rectangle.Empty;
    }
    static Rectangle FindShare(IntPtr h,Rectangle r,float z){
        if(GetForegroundWindow()!=h)return Rectangle.Empty;
        if(lastOwner==h&&lastShare!=null){
            try{
                var b=ShareBounds(lastShare,r,z);
                if(!b.IsEmpty)return b;
            }catch(Exception){}
        }
        lastShare=null;
        var root=UIA.AutomationElement.FromHandle(h);
        if(root==null)return Rectangle.Empty;
        var names=new[]{"分享","分享对话","分享此对话","分享聊天","分享链接","共享","共享对话","Share","Share chat","Share conversation","Share link"};
        var filter=new UIA.AndCondition(new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Button),
            new UIA.OrCondition(names.Select(n=>(UIA.Condition)new UIA.PropertyCondition(UIA.AutomationElement.NameProperty,n)).ToArray()));
        UIA.AutomationElement match=null;
        Rectangle result=Rectangle.Empty;
        foreach(UIA.AutomationElement el in root.FindAll(UIA.TreeScope.Descendants,filter)){
            var b=ShareBounds(el,r,z);
            if(b.IsEmpty)continue;
            if(match!=null)return Rectangle.Empty;
            match=el;result=b;
        }
        if(match==null){
            // Scan only header points for localized labels with a shortcut suffix.
            var cache=new UIA.CacheRequest();
            cache.Add(UIA.AutomationElement.ControlTypeProperty);
            using(cache.Activate()){
                for(int dx=54;dx*z<r.Width-48*z;dx+=20){
                    if(GetForegroundWindow()!=h)return Rectangle.Empty;
                    var pt=new Point(r.Right-(int)Math.Round(dx*z),r.Top+(int)Math.Round(57*z));
                    if(GetAncestor(WindowFromPoint(pt),2)!=h)continue;
                    var el=UIA.AutomationElement.FromPoint(new System.Windows.Point(pt.X,pt.Y));
                    if(el==null||el.Cached.ControlType!=UIA.ControlType.Button)continue;
                    var b=ShareBounds(el,r,z);
                    if(!b.IsEmpty){match=el;result=b;break;}
                }
            }
        }
        lastOwner=h;lastShare=match;
        return result;
    }
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);
    DateTime nextCheck;
    IntPtr measuredWindow;
    Size measuredSize;
    float measuredScale;
    Point? shareOffset;
    bool measuring;
    bool Unchanged(IntPtr h,Rectangle r){
        Box now;
        return !closing&&tracked==h&&position==0&&GetForegroundWindow()==h&&GetWindowRect(h,out now)&&
               now.L+now.R==r.Left+r.Right&&now.T+now.B==r.Top+r.Bottom;
    }
    async void MeasureShare(IntPtr h,Rectangle r,float z){
        bool same=measuredWindow==h&&measuredSize==r.Size&&measuredScale==z;
        if(!same)shareOffset=null;
        if(measuring||(same&&DateTime.UtcNow<nextCheck))return;
        measuring=true;
        if(measuredWindow!=h||measuredScale!=z)shareOffset=null;
        measuredWindow=h;measuredSize=r.Size;measuredScale=z;
        try{
            if(!same)await System.Threading.Tasks.Task.Delay(100);
            if(!Unchanged(h,r)){measuredWindow=IntPtr.Zero;return;}
            var share=await System.Threading.Tasks.Task.Run(()=>FindShare(h,r,z));
            if(!Unchanged(h,r)){measuredWindow=IntPtr.Zero;return;}
            if(!share.IsEmpty){
                var p=LeftOfShare(share,z);
                shareOffset=new Point(p.X-r.Right,p.Y-r.Top);
            }else shareOffset=null;
        }catch(Exception){shareOffset=null;}
        finally{nextCheck=DateTime.UtcNow.AddMilliseconds(shareOffset.HasValue?240:1800);measuring=false;}
    }
    public static Point FixedAnchor(Rectangle rect,int slot,float z){
        if(slot==1)return new Point(rect.Right-(int)(42*z),rect.Top+rect.Height/2-(int)(14*z));
        if(slot==2)return new Point(rect.Right-(int)(42*z),rect.Bottom-(int)(54*z));
        return Point.Empty;
    }
    void Follow(){
        if(closing||showing||pressed||following||ContextMenuStrip.Visible)return;
        following=true;
        try{
            IntPtr h=GetForegroundWindow();int pid;Box rect;
            if(h==IntPtr.Zero){if(Visible)Hide();return;}
            GetWindowThreadProcessId(h,out pid);
            if(pid==ownPid)return;
            if(h!=tracked||pid!=trackedPid){
                string app;using(var p=Process.GetProcessById(pid)){app=p.ProcessName;}
                if(!app.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)&&!app.Equals("Codex",StringComparison.OrdinalIgnoreCase)){
                    Track(IntPtr.Zero,0);if(Visible)Hide();return;
                }
                Track(h,pid);
            }
            if(IsIconic(h)||!GetWindowRect(h,out rect)||rect.R-rect.L<340||rect.B-rect.T<180){if(Visible)Hide();return;}
            float z=GetDpiForWindow(h)/96f;if(z<0.8f)z=1;
            Size size=new Size((int)Math.Round(28*z),(int)Math.Round(28*z));
            if(Size!=size)Size=size;
            int border=IsZoomed(h)?(int)(8*z):0;
            var frame=Rectangle.FromLTRB(rect.L+border,rect.T+border,rect.R-border,rect.B-border);
            anchor=FixedAnchor(frame,position,z);
            if(position==0){
                MeasureShare(h,frame,z);
                if(!shareOffset.HasValue){if(Visible)Hide();return;}anchor=new Point(frame.Right+shareOffset.Value.X,frame.Top+shareOffset.Value.Y);
            }else measuredWindow=IntPtr.Zero;
            Point pt=new Point(Math.Max(rect.L+border,Math.Min(rect.R-Width-border,anchor.X)),
                Math.Max(rect.T+border,Math.Min(rect.B-Height-border,anchor.Y)));
            if(pt!=Location)Location=pt;
            if(!Visible||normalImage==null||normalImage.Size!=Size)DrawButton();
            if(!Visible)Show();
        }catch(Exception){Track(IntPtr.Zero,0);if(Visible)Hide();}
        finally{following=false;}
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){}
    [STAThread]static void Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var mutex=new System.Threading.Mutex(true,@"Local\ResultShelfFloatPreview_11",out first)){
            if(!first){MessageBox.Show("已有悬浮按钮运行。请先退出旧版再启动。");return;}

            Application.Run(new FloatButton());GC.KeepAlive(mutex);
        }
    }
}
