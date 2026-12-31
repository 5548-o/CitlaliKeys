using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

[assembly:System.Reflection.AssemblyTitle("键鼠桌宠")]
[assembly:System.Reflection.AssemblyProduct("CitlaliKeys")]
[assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("1.0.0.0")]

partial class Studio : Form {
    const string Title="键鼠同步 · 角色管理";
    const int W=346,H=386,LeftEdge=163,TopEdge=233;
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte op,flag,opacity,alpha;}
    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort page,usage;public uint flags;public IntPtr hwnd;}
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] list,uint count,uint size);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point pt);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int button);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr win,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,int mode);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int style);
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80000|0x08000000|0x80;return p;}}
    protected override bool ShowWithoutActivation{get{return true;}}

    static string here=AppDomain.CurrentDomain.BaseDirectory;
    static string options=Path.Combine(here,"window.ini");
    static EventWaitHandle bring,quit;
    Stopwatch clock=Stopwatch.StartNew();
    long t,move=-10000,tap=-10000,click=-10000,wink=-10000,lastDraw=-10000;
    int previousButton,lastFace=-1;
    bool paused,reduced,through,dragging,ready,registered,dirty=true,held,tracking;
    int percent=110;
    Point pos,prev,down,origin;
    Bitmap backdrop;
    Timer tick;
    NotifyIcon tray;
    ContextMenuStrip menu;
    ToolStripMenuItem transparent,showItem;
    Size Area {get{return new Size(W*percent/100,H*percent/100);}}
    void Save(){
        try{File.WriteAllLines(options,new[]{pos.X.ToString(),pos.Y.ToString(),percent.ToString(),TopMost.ToString(),reduced.ToString(),through.ToString(),paused.ToString()});}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Home(){
        var a=Screen.PrimaryScreen.WorkingArea;
        pos=new Point(a.Right-Area.Width-20,a.Bottom-Area.Height-25);
    }
    void Constrain(Rectangle a){
        pos.X=Math.Max(a.Left,Math.Min(pos.X,a.Right-Area.Width));
        pos.Y=Math.Max(a.Top,Math.Min(pos.Y,a.Bottom-Area.Height));
    }
    void RestorePosition(){
        TopMost=true; Home();
        if(File.Exists(options))try{
            var s=File.ReadAllLines(options);
            int x=int.Parse(s[0]),y=int.Parse(s[1]);
            percent=Math.Max(65,Math.Min(200,int.Parse(s[2])));
            pos=new Point(x,y); TopMost=bool.Parse(s[3]);reduced=bool.Parse(s[4]);through=bool.Parse(s[5]);
            if(s.Length>=7)bool.TryParse(s[6],out paused);
        }catch{Home();}
        Constrain(Screen.FromRectangle(new Rectangle(pos,Area)).WorkingArea);
    }
    void DeviceEvents(bool enable){
        if(registered==enable)return;
        var d=new Device{page=1,usage=6,flags=enable?256u:1u,hwnd=enable?Handle:IntPtr.Zero};
        if(RegisterRawInputDevices(new[]{d},1,(uint)Marshal.SizeOf(d)))registered=enable;
    }
    // Use notification timing, never read the raw keyboard packet.
    protected override void WndProc(ref Message m){
        if(m.Msg==0xff && ready && !paused && Visible){
            long now=clock.ElapsedMilliseconds;
            Scan(now,true);
            tick.Interval=15;
        }
        base.WndProc(ref m);
    }
    static bool Pressed(int id){return GetAsyncKeyState(id)<0;}
    void Scan(long now,bool notified){
        UpdateCaps(now,notified,Pressed);
    }
    void UpdateCaps(long now,bool notified,Func<int,bool> sample){
        bool changed=false,pressed=false,any=false;
        foreach(var k in board){
            bool live=sample(k.id);
            if(live!=k.down){
                changed=true;k.down=live;
                if(live){pressed=true;k.strike=now;k.glow=now+165;}
                else {k.release=now;k.glow=Math.Max(k.glow,now+96);}
            }
            any|=live;
        }
        // The state of a key may update just after WM_INPUT.
        if(notified)scanUntil=now+100;
        if(pressed || (notified&&!changed&&any&&now-tap>130)){
            tap=now;
            dirty=true;
        }
        if(pressed)lastStroke=now;
        held=any;
        if(changed){dirty=true;refreshUntil=now+200;}
    }
    long scanUntil,refreshUntil;
    void ReadMouse(){
        Point p;if(!GetCursorPos(out p))return;
        int buttons=(Pressed(1)?1:0)|(Pressed(2)?2:0)|(Pressed(4)?4:0);
        Observe(p,SystemInformation.VirtualScreen,buttons);
    }
    void ClearInput(){
        held=false;previousButton=0;
        refreshUntil=scanUntil=0;
        tap=move=click=wink=-10000;
        foreach(var key in board){key.down=false;key.strike=key.glow=key.release=-1000;}
        ResetMotion();dirty=true;
    }
    static void Quality(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    }
    void Stage(Graphics g,float scale){
        Quality(g);g.ScaleTransform(scale,scale);g.TranslateTransform(-LeftEdge,-TopEdge);
    }
    float AreaScale;
    Bitmap Picture(int w,int h){
        float scale=AreaScale=w/(float)W;
        if(backdrop==null||backdrop.Width!=w||backdrop.Height!=h){
            if(backdrop!=null)backdrop.Dispose();
            // Oversample the key legends, enamel edges and pad stitching once per size.
            using(var hi=new Bitmap(W*4,H*4,PixelFormat.Format32bppPArgb)){
                using(var gg=Graphics.FromImage(hi)){Stage(gg,4);DeskBase(gg);}
                backdrop=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                using(var gg=Graphics.FromImage(backdrop)){Quality(gg);gg.DrawImage(hi,new Rectangle(0,0,w,h));}
            }
        }
        Bitmap frame=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(frame)){
            Stage(g,scale);
            DrawPet(g);
        }
        return frame;
    }
    void Foreground(Graphics g){
        var s=g.Save();
        g.ResetTransform();
        g.DrawImageUnscaled(backdrop,0,0);
        g.Restore(s);
        if(held||t<refreshUntil)Keyboard(g,true);
        MouseArt(g);
    }
    void Render(){
        var dim=Area;var z=Point.Empty;
        using(var frame=Picture(dim.Width,dim.Height)){
            IntPtr dc=GetDC(IntPtr.Zero),mem=CreateCompatibleDC(dc),bmp=frame.GetHbitmap(Color.FromArgb(0)),old=SelectObject(mem,bmp);
            try{
                var b=new Blend{opacity=255,alpha=1};
                if(!UpdateLayeredWindow(Handle,dc,ref pos,ref dim,mem,ref z,0,ref b,2))throw new System.ComponentModel.Win32Exception();
            }finally{SelectObject(mem,old);DeleteObject(bmp);DeleteDC(mem);ReleaseDC(IntPtr.Zero,dc);}
        }
        dirty=false;lastDraw=t;
    }
    void Frame(){
        if(quit.WaitOne(0)){Close();return;}
        if(bring.WaitOne(0))OpenPanel();
        if(!Visible)return;
        t=clock.ElapsedMilliseconds;
        if(!paused&&!dragging&&!menu.Visible){
            ReadMouse();
            if(!registered||held||t<=scanUntil)Scan(t,false);
        }
        bool changing=!paused&&Animate();
        bool fast=!paused&&(changing||t-tap<350||t-click<360||t-wink<470||t-move<175||t<refreshUntil+60);
        if(dirty||fast||Face()!=lastFace||!paused&&!reduced&&t-lastDraw>46)Render();
        int next=paused?160:fast||held||!registered?15:24;
        if(tick.Interval!=next)tick.Interval=next;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Left&&!through){dragging=true;Capture=true;GetCursorPos(out down);origin=pos;}
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);if(!dragging||!Capture)return;
        Point p;GetCursorPos(out p);
        pos=new Point(origin.X+p.X-down.X,origin.Y+p.Y-down.Y);
        Constrain(Screen.FromPoint(p).WorkingArea);Location=pos;
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(dragging&&!Capture){dragging=false;Save();}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Left){dragging=false;Capture=false;Save();
            if(Math.Abs(origin.X-pos.X)<3&&Math.Abs(origin.Y-pos.Y)<3){wink=clock.ElapsedMilliseconds;dirty=true;}}
    }
    void ModifyStyle(){
        var old=GetWindowLong(Handle,-20);
        SetWindowLong(Handle,-20,through?old|32:old&~32);
        transparent.Checked=through;
    }
    void ToggleVisible(){
        if(Visible){DeviceEvents(false);Hide();ClearInput();tick.Interval=190;}
        else{Show();ModifyStyle();DeviceEvents(!paused);dirty=true;tick.Interval=16;}
        showItem.Text=Visible?"暂时隐藏":"显示桌宠";
    }
    ToolStripMenuItem Toggle(string label,bool value,Action<bool> onChange){
        var item=new ToolStripMenuItem(label){CheckOnClick=true,Checked=value};
        item.Click+=delegate{onChange(item.Checked);dirty=true;Save();};menu.Items.Add(item);return item;
    }
    void Setup(){
        Text=caption;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        RestorePosition();Bounds=new Rectangle(pos,Area);
        menu=new ContextMenuStrip();
        menu.Items.Add("打开控制面板",null,delegate{OpenPanel();});
        menu.Items.Add(new ToolStripSeparator());AddRoleMenu();
        showItem=new ToolStripMenuItem("暂时隐藏",null,delegate{ToggleVisible();});menu.Items.Add(showItem);
        pauseItem=Toggle("暂停同步",paused,delegate(bool v){paused=v;DeviceEvents(Visible&&!paused);ClearInput();});
        topItem=Toggle("窗口置顶",TopMost,delegate(bool v){TopMost=v;});
        transparent=Toggle("鼠标穿透（从托盘取消）",through,delegate(bool v){through=v;ModifyStyle();});
        reduceItem=Toggle("减少动作",reduced,delegate(bool v){reduced=v;});
        sizes=new ToolStripMenuItem("显示大小");menu.Items.Add(sizes);
        foreach(int val in new[]{70,85,100,110,125,150,175,200}){
            int n=val;
            var it=new ToolStripMenuItem(n+" %"){Tag=n,Checked=percent==n};
            it.Click+=delegate{
                var rect=Screen.FromRectangle(new Rectangle(pos,Area)).WorkingArea;
                int x=pos.X+Area.Width/2,y=pos.Y+Area.Height;percent=n;
                pos=new Point(x-Area.Width/2,y-Area.Height);Constrain(rect);
                foreach(ToolStripMenuItem other in sizes.DropDownItems)other.Checked=other==it;
                Save();dirty=true;
            };sizes.DropDownItems.Add(it);
        }
        menu.Items.Add("移回主屏右下角",null,delegate{Home();Save();dirty=true;});
        menu.Items.Add(new ToolStripSeparator());menu.Items.Add("退出",null,delegate{Close();});
        ContextMenuStrip=menu;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray=new NotifyIcon{Icon=role.Avatar(),Text=caption,ContextMenuStrip=menu,Visible=true};
        if(startupWarning!=null)tray.ShowBalloonTip(5000,"角色加载失败，已使用内置角色",startupWarning,ToolTipIcon.Warning);
        tray.DoubleClick+=delegate{ToggleVisible();};
        ModifyStyle();GetCursorPos(out prev);Render();
        tick=new Timer{Interval=16};tick.Tick+=delegate{Frame();};ready=true;
        DeviceEvents(!paused);tick.Start();
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!tracking){
            tracking=true;ready=false;DeviceEvents(false);
            if(panel!=null)panel.Dispose();
            if(tick!=null)tick.Dispose();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            if(menu!=null)menu.Dispose();if(backdrop!=null)backdrop.Dispose();
            if(role!=null)role.Dispose();
        }
        base.Dispose(disposing);
    }
    void Advance(int frames,int buttons,Point cursor,params int[] keys){
        for(int i=0;i<frames;i++){
            t+=16;
            Observe(cursor,new Rectangle(0,0,2560,1440),buttons);
            UpdateCaps(t,false,k=>Array.IndexOf(keys,k)>=0);
            Animate();
        }
    }
    void Preview(string name){
        using(var f=Picture(W*2,H*2))f.Save(Path.Combine(here,"tests",name+".png"));
    }
    void Check(){
        string dir=Path.Combine(here,"tests");Directory.CreateDirectory(dir);
        t=1000;percent=70;pos=new Point(2229,1145);
        var center=new Point(pos.X+(int)Math.Round(role.config.EyeCenter[0]*Area.Width/(double)W),pos.Y+(int)Math.Round(role.config.EyeCenter[1]*Area.Width/(double)W));
        var left=new Point(1690,640);
        var right=new Point(2540,1330);
        Advance(20,0,center);Preview("idle");
        Advance(6,0,center,65,13);Preview("typing");
        Advance(25,0,left);Preview("mouse");
        if(eyeX.x>=0||eyeY.x>=0||reach.x<.99f)throw new Exception("Left target");
        using(var f=Picture(Area.Width,Area.Height))f.Save(Path.Combine(dir,"small.png"));
        Advance(16,0,new Point(1900,640));
        if(eyeX.x>=0)throw new Exception("Moving right while still left of eyes");
        Advance(7,1,left,87,160);Preview("drag");
        if(far.key==null||far.key.id!=87||switches[0].x<.9f)throw new Exception("Drag chord");
        Advance(30,2,right);Preview("right");
        if(eyeX.x<.5f||eyeY.x<=0||padX.x<8||padY.x<8)throw new Exception("Right target");
        Advance(8,4,right);Preview("middle");
        Advance(20,0,right,32);Preview("space");
        Advance(25,0,right);
        if(reach.x>.01f||held||near.key!=null||far.key!=null)throw new Exception("Release");
        ClearInput();
        foreach(var key in board){
            Advance(22,0,center,key.id);
            var h=near.key==key?near:far;
            int digit=Digit(key);
            float angle=h.angle.x*(float)Math.PI/180;
            float lateral=Offset(digit)*h.side;
            float push=5*h.finger[digit].x-Shorter(digit);
            float tipX=h.x.x+lateral*(float)Math.Cos(angle)-push*(float)Math.Sin(angle);
            float tipY=h.y.x+lateral*(float)Math.Sin(angle)+push*(float)Math.Cos(angle);
            if(h.key!=key||tipX<key.x||tipX>key.x+key.w||tipY<key.y||tipY>key.y+10)
                throw new Exception("Key contact "+key.id+" at "+tipX+", "+tipY);
            Advance(14,0,center);
        }
        ClearInput();
        Advance(1,0,center);
        Advance(1,1,center);
        if(reach.x>.25f)throw new Exception("Sudden jump on click");
        Advance(7,0,center);
        if(reach.x<.9f||switches[0].x<.95f)throw new Exception("Missed short click");
        Advance(1,0,center,87);
        Advance(6,0,center);
        if(far.key==null||far.key.id!=87||near.key!=null)throw new Exception("Mid-tap handoff");
        Advance(24,0,center);
        if(reach.x>.02f||far.key!=null)throw new Exception("Handoff release");
        ClearInput();
        foreach(int size in new[]{70,85,100,110,125,150,175,200}){
            percent=size;
            var eye=new Point(pos.X+(int)Math.Round(role.config.EyeCenter[0]*Area.Width/(double)W),pos.Y+(int)Math.Round(role.config.EyeCenter[1]*Area.Width/(double)W));
            Locate(eye,new Rectangle(-1920,0,4480,1440));
            if(Math.Abs(targetX)+Math.Abs(targetY)>.01f)throw new Exception("Scaled eye origin");
            Locate(new Point(-10,0),new Rectangle(-1920,0,4480,1440));
            if(targetX>=0)throw new Exception("Negative desktop");
            using(var f=Picture(Area.Width,Area.Height)){
                for(int x=0;x<f.Width;x++)if(f.GetPixel(x,0).A>8||f.GetPixel(x,f.Height-1).A>8)throw new Exception("Vertical clip");
                for(int y=0;y<f.Height;y++)if(f.GetPixel(0,y).A>8||f.GetPixel(f.Width-1,y).A>8)throw new Exception("Horizontal clip");
            }
        }
        File.WriteAllText(Path.Combine(dir,"check.txt"),board.Count+" key contacts, 8 sizes, 7 poses, gaze, drag, short click, handoff and release OK");
    }
    void Smoke(){
        Directory.CreateDirectory(Path.Combine(here,"tests"));
        Setup();tick.Stop();
        var result=new System.Text.StringBuilder();
        result.AppendLine("Layered window "+Width+" x "+Height+" raw notifications "+registered);
        if(Width!=Area.Width||Height!=Area.Height)throw new Exception("Window sizing");
        through=true;ModifyStyle();
        if((GetWindowLong(Handle,-20)&32)==0)throw new Exception("Pass-through");
        through=false;ModifyStyle();
        if((GetWindowLong(Handle,-20)&32)!=0)throw new Exception("Mouse interaction");
        DeviceEvents(false);ClearInput();
        t=300;UpdateCaps(t,true,id=>id==65||id==160||id==32);
        if(!held||board.FindAll(k=>k.down).Count!=3)throw new Exception("Chord");
        t=1000;UpdateCaps(t,false,id=>id==65);
        if(!held||board.FindAll(k=>k.down).Count!=1)throw new Exception("Held key");
        t=1200;UpdateCaps(t,true,id=>false);
        if(held||tap==t)throw new Exception("Release");
        result.AppendLine("Pass-through, chord, hold and release OK");
        paused=true;ClearInput();Render();
        if(Face()!=1||held)throw new Exception("Pause");
        paused=false;
        var sw=Stopwatch.StartNew();
        for(int i=0;i<65;i++){
            Advance(1,i>=25&&i<39?1:0,new Point(i*34,i*19),i%8<3?65:0);
            Render();
        }
        result.AppendLine("65 paints in "+sw.ElapsedMilliseconds+" ms");
        File.WriteAllText(Path.Combine(here,"tests","window.txt"),result.ToString());
    }
    [STAThread] static int Main(string[] args){
        try{
            try{SetThreadDpiAwarenessContext(new IntPtr(-4));}catch{SetProcessDPIAware();}
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string arg=args.Length==0?"":args[0];
            if(arg==""||arg=="--pet"||arg=="--template")PrepareStorage();
            using(var f=new Studio()){
                f.LayoutDesk();f.LoadSprites(arg==""||arg=="--pet");
                if(arg=="--bundle-check"){
                    if(!PrepareBundle(Path.Combine(here,"tests","bundle")))throw new Exception("No embedded bundle");
                    string[] folders=LibraryFolders();
                    if(folders.Length!=4)throw new Exception("Incomplete character library");
                    foreach(string folder in folders)f.ApplyCharacter(Character.Load(folder),false);
                    return 0;
                }
                if(arg=="--ui-check"){f.CheckDashboard();return 0;}
                if(arg=="--template"){MakeTemplate();return 0;}
                if(arg=="--characters"){f.CheckRoles();return 0;}
                if(arg=="--check"){f.Check();return 0;}
                if(arg=="--smoke"){f.Smoke();return 0;}
                bool owner;
                using(quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\VioletDeskClose_v2"))
                using(bring=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\VioletDeskBring_v2"))
                using(var single=new Mutex(true,@"Local\VioletDesk_v2",out owner)){
                    if(arg=="--exit"){if(!owner)quit.Set();return 0;}
                    if(!owner){bring.Set();return 0;}
                    f.Setup();
                    if(arg!="--pet")f.Shown+=delegate{f.OpenPanel();};
                    Application.Run(f);
                }
            }
            return 0;
        }catch(Exception ex){
            if(args.Length>0&&args[0]!="--pet"){
                try{File.WriteAllText(Path.Combine(here,"check-error.txt"),ex.ToString());}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            else MessageBox.Show(ex.Message,Title);
            return 1;
        }
    }
}
