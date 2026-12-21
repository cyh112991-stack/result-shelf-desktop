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
        string root=ResultCopy.Root();
        string folder=Path.Combine(root,Valid(job),"正文");
        Directory.CreateDirectory(folder);
        string target=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".txt");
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
        Put(new Label(),20,18,510,23,"来源对话   ·   切换聊天后，请在这里重新选择");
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

static class Capsule {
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
        var color=hover?Color.FromArgb(15,83,65):Color.FromArgb(26,109,86);
        using(var g=Graphics.FromImage(image)){
            g.Clear(color);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.ScaleTransform(w/90f,h/28f);
            using(var pen=new Pen(Color.White,1.3f)){
                pen.LineJoin=LineJoin.Round;
                g.DrawPolygon(pen,new[]{new PointF(11.5f,8),new PointF(20.5f,8),new PointF(20.5f,20),new PointF(16,17),new PointF(11.5f,20)});
            }
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using(var f=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                g.DrawString(busy?"保存中…":"保存结果",f,Brushes.White,new RectangleF(25,0,57,28),fmt);
        }
        // Measure coverage on one quadrant and mirror it to avoid asymmetric caps.
        double r=h/2.0;
        const int samples=16, count=samples*samples;
        for(int y=0;y<(h+1)/2;y++)for(int x=0;x<(h+1)/2;x++){
            double dx=r-x,dy=r-y;
            if(dx*dx+dy*dy<=r*r)continue;
            int inside=0;
            for(int j=0;j<samples;j++)for(int i=0;i<samples;i++){
                double u=dx-(i+0.5)/samples,v=dy-(j+0.5)/samples;
                if(u*u+v*v<=r*r)inside++;
            }
            var edge=Color.FromArgb((inside*255+count/2)/count,color);
            image.SetPixel(x,y,edge);image.SetPixel(w-1-x,y,edge);
            image.SetPixel(x,h-1-y,edge);image.SetPixel(w-1-x,h-1-y,edge);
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
    string chosen,customTitle;
    bool saving;
    Point down,start,offset,anchor;
    bool dragging,pressed,hover;
    Bitmap normalImage,hoverImage;
    void DrawButton(){
        if(!IsHandleCreated||IsDisposed||Width<1||Height<1)return;
        if(normalImage==null||normalImage.Size!=Size){
            ReleaseImages();
            normalImage=Capsule.Render(Width,Height,false,saving);
            hoverImage=Capsule.Render(Width,Height,true,saving);
        }
        Capsule.Present(Handle,Location,hover?hoverImage:normalImage);
    }
    void ReleaseImages(){
        if(normalImage!=null)normalImage.Dispose();
        if(hoverImage!=null)hoverImage.Dispose();
        normalImage=hoverImage=null;
    }
    readonly ToolTip hint=new ToolTip();
    readonly NotifyIcon tray=new NotifyIcon();
    bool showing;
    public FloatButton(string id,string title=null){
        using(var self=Process.GetCurrentProcess()){ownPid=self.Id;}
        onWindowEvent=ReceiveWindowEvent;
        chosen=id;customTitle=title;Text="保存结果 · DEMO 测试中";ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;Cursor=Cursors.Hand;
        Size=new Size(90,28);Location=new Point(-2000,-2000);
        var menu=new ContextMenuStrip();
        menu.Items.Add("切换来源 / 预览",null,(o,e)=>OpenPreview());
        menu.Items.Add("恢复默认位置",null,(o,e)=>{offset=Point.Empty;Location=anchor;});
        menu.Items.Add("退出悬浮按钮",null,(o,e)=>Close());
        ContextMenuStrip=menu;hint.InitialDelay=180;SetHint();
        menu.Opening+=(o,e)=>{menu.Items[0].Enabled=menu.Items[2].Enabled=!saving;};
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
        MouseDown+=(o,e)=>{if(e.Button!=MouseButtons.Left)return;pressed=true;dragging=false;down=Cursor.Position;start=Location;Capture=true;};
        MouseMove+=(o,e)=>{if(!pressed)return;var pos=Cursor.Position;int x=pos.X-down.X,y=pos.Y-down.Y;if(Math.Abs(x)+Math.Abs(y)>4)dragging=true;
            if(dragging){Location=new Point(start.X+x,start.Y+y);offset=new Point(Left-anchor.X,Top-anchor.Y);}};
        MouseUp+=(o,e)=>{if(!pressed)return;pressed=false;Capture=false;if(!dragging&&!saving&&ClientRectangle.Contains(e.Location)){
            if(String.IsNullOrEmpty(chosen))OpenPreview();else Publish(null);
        }};
    }
    void SetHint(){
        string source=null;
        try{var c=Local.Chats().FirstOrDefault(t=>t.Id==chosen);if(c!=null)source=c.Title;}catch(IOException){}
        if(source==null)chosen=null;
        hint.SetToolTip(this,"DEMO · 测试中，请先备份并避免发送敏感信息\n"+(source==null?"点击选择本地来源对话":"来源："+source+"\n点击新建结果对话  ·  右键切换来源"));
    }
    async void Publish(Answer selected){
        if(saving||closing)return;
        string id=chosen,title=customTitle;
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
        if(showing||saving)return;
        showing=true;timer.Stop();Track(IntPtr.Zero,0);Hide();tray.Visible=false;
        Answer selected=null;
        try{using(var form=new Preview(chosen,saved)){
            if(form.ShowDialog()==DialogResult.OK){
                chosen=form.Chosen;customTitle=form.SelectedTitle;selected=form.ToPublish;SetHint();
            }
        }}
        finally{showing=false;tray.Visible=true;Follow();timer.Start();}
        if(selected!=null)Publish(selected);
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
            Size size=new Size((int)Math.Round(90*z),(int)Math.Round(28*z));
            if(Size!=size)Size=size;
            int border=IsZoomed(h)?(int)(8*z):0;
            anchor=new Point(rect.R-border-(int)(144*z),rect.T+border+(int)(43*z));
            Point pt=new Point(Math.Max(rect.L+border,Math.Min(rect.R-Width-border,anchor.X+offset.X)),
                Math.Max(rect.T+border,Math.Min(rect.B-Height-border,anchor.Y+offset.Y)));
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
            if(!first){MessageBox.Show("已有悬浮按钮运行。请右键切换来源，或先退出旧版再启动。");return;}
            string id=args.Length>0?args[0]:Environment.GetEnvironmentVariable("CODEX_THREAD_ID");
            Application.Run(new FloatButton(id,args.Length>1?args[1]:null));GC.KeepAlive(mutex);
        }
    }
}


