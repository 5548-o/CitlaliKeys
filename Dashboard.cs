using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;
using UI=System.Windows;
using Controls=System.Windows.Controls;
using Media=System.Windows.Media;
using Images=System.Windows.Media.Imaging;
using Btn=System.Windows.Controls.Button;

partial class Studio {
    Dashboard panel;
    ToolStripMenuItem pauseItem,topItem,reduceItem,sizes;
    void OpenPanel(){
        if(panel==null)panel=new Dashboard(this);
        panel.Open();
    }
    sealed class Dashboard : IDisposable {
        readonly Studio app;
        readonly UI.Window window;
        readonly Timer timer=new Timer{Interval=45};
        readonly Images.WriteableBitmap surface;
        readonly Bitmap[] cache=new Bitmap[9];
        Bitmap background;
        Character viewed;
        long painted=-1;
        Bitmap lastFaceCache;
        bool syncing,gallery,guide,closing;
        T Get<T>(string name) where T:class{return (T)window.FindName(name);}
        static Media.Brush Ink(string color){return (Media.Brush)new Media.BrushConverter().ConvertFromString(color);}
        static UI.Visibility Show(bool yes){return yes?UI.Visibility.Visible:UI.Visibility.Collapsed;}
        void Click(string name,Action action){
            Get<Btn>(name).Click+=delegate{app.TryRole(action);Update();};
        }
        void Switch(string name,Action action){
            Get<Controls.CheckBox>(name).Click+=delegate{if(!syncing){action();Update();}};
        }
        void Check(string name,bool value){Get<Controls.CheckBox>(name).IsChecked=value;}
        void Label(string name,string value){Get<Controls.TextBlock>(name).Text=value;}
        void OpenDocument(params string[] names){
            var file=Array.Find(names,n=>File.Exists(Path.Combine(documents,n)));
            if(file==null){
                UI.MessageBox.Show(window,"未找到 "+names[0]+"。请完整解压下载包，再打开说明。","键鼠桌宠",UI.MessageBoxButton.OK,UI.MessageBoxImage.Information);
                return;
            }
            System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+Path.Combine(documents,file)+"\"");
        }
        void Import(){
            var previous=app.role;
            app.ImportCharacter();
            if(app.role!=previous)Page(false);
        }
        public Dashboard(Studio parent){
            app=parent;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Dashboard.xaml"))
                window=(UI.Window)UI.Markup.XamlReader.Load(s);
            var area=UI.SystemParameters.WorkArea;
            double scale=Math.Min(1,Math.Min(area.Width/928,area.Height/646));
            window.Width=928*scale;window.Height=646*scale;
            using(var mark=Assembly.GetExecutingAssembly().GetManifestResourceStream("KeyCat.ico")){
                var icon=new Images.IconBitmapDecoder(mark,Images.BitmapCreateOptions.PreservePixelFormat,Images.BitmapCacheOption.OnLoad);
                var source=icon.Frames[icon.Frames.Count-1];
                window.Icon=source;
                Get<Controls.Image>("AppMark").Source=source;
            }
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(window);
            surface=new Images.WriteableBitmap(416,464,96,96,Media.PixelFormats.Pbgra32,null);
            Get<Controls.Image>("Preview").Source=surface;
            Get<Controls.Grid>("TitleBar").MouseLeftButtonDown+=delegate(object sender,UI.Input.MouseButtonEventArgs e){
                if(e.ButtonState==UI.Input.MouseButtonState.Pressed)window.DragMove();
            };
            window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                if(!closing){e.Cancel=true;Hide();}
            };
            window.KeyDown+=delegate(object sender,UI.Input.KeyEventArgs e){
                if(e.Key==UI.Input.Key.Escape){Hide();e.Handled=true;}
                if(e.Key==UI.Input.Key.F1){Navigate("Guide");e.Handled=true;}
            };
            window.DragOver+=delegate(object sender,UI.DragEventArgs e){
                e.Effects=e.Data.GetDataPresent(UI.DataFormats.FileDrop)?UI.DragDropEffects.Copy:UI.DragDropEffects.None;e.Handled=true;
            };
            window.Drop+=delegate(object sender,UI.DragEventArgs e){
                var files=e.Data.GetData(UI.DataFormats.FileDrop) as string[];
                if(files==null)return;
                app.TryRole(delegate{
                    if(files.Length!=1)throw new InvalidDataException("请每次拖入一个角色。");
                    string p=files[0];
                    if(Directory.Exists(p)){
                        p=Path.Combine(p,"character.json");
                        if(!File.Exists(p))throw new InvalidDataException("请选择直接包含 character.json 的角色文件夹。");
                    }
                    app.Install(p);
                    Page(false);
                });
                Update();
            };
            Click("Min",()=>window.WindowState=UI.WindowState.Minimized);
            Click("Dismiss",Hide);
            Click("Dashboard",()=>Page(false));
            Click("Gallery",()=>Page(true));
            Click("Guide",()=>Navigate("Guide"));
            Click("GuideSync",app.pauseItem.PerformClick);
            Click("Manual",()=>OpenDocument("使用说明.txt","使用说明.md"));
            Get<Btn>("Quit").Click+=delegate{app.Close();};
            Click("Change",()=>Page(true));
            Click("Import",Import);
            Click("ShowPet",app.ToggleVisible);
            Click("Home",delegate{app.Home();app.Save();app.dirty=true;});
            Click("Smaller",()=>ResizeTo(Index()-1));
            Click("Larger",()=>ResizeTo(Index()+1));
            Get<Controls.Slider>("Scale").ValueChanged+=delegate(object sender,UI.RoutedPropertyChangedEventArgs<double> e){
                if(!syncing)ResizeTo((int)Math.Round(e.NewValue));
            };
            Switch("Sync",app.pauseItem.PerformClick);
            Switch("Top",app.topItem.PerformClick);
            Switch("Through",app.transparent.PerformClick);
            Switch("Reduce",app.reduceItem.PerformClick);
            Switch("Hands",delegate{app.role.config.Hands=!app.role.config.Hands;app.dirty=true;painted=-1;});
            Click("Refresh",Populate);
            Click("Folder",()=>OpenFolder(library));
            Click("Template",delegate{MakeTemplate();OpenFolder(template);});
            Click("Help",()=>OpenDocument("角色接口说明.md","角色接口说明.txt"));
            Click("Reload",()=>app.ApplyCharacter(Character.Load(app.role.folder),true));
            timer.Tick+=delegate{if(window.WindowState!=UI.WindowState.Minimized)Update();};
        }
        int Index(){
            int best=0,gap=Int32.MaxValue;
            for(int i=0;i<app.sizes.DropDownItems.Count;i++){
                int d=Math.Abs(app.percent-(int)app.sizes.DropDownItems[i].Tag);
                if(d<gap){gap=d;best=i;}
            }
            return best;
        }
        void ResizeTo(int i){
            if(i<0||i>=app.sizes.DropDownItems.Count)return;
            app.sizes.DropDownItems[i].PerformClick();
            Update();
        }
        void ClearCache(){
            for(int i=0;i<cache.Length;i++)if(cache[i]!=null){cache[i].Dispose();cache[i]=null;}
        }
        // Use a separate render cache, so the small desktop sprite never has to be upscaled.
        void Paint(){
            var saved=app.role.cache;var desk=app.backdrop;
            float sc=app.AreaScale;int face=app.lastFace;
            try{
                if(cache[1]!=null&&lastFaceCache!=saved[1]){cache[1].Dispose();cache[1]=null;}
                lastFaceCache=saved[1];
                app.role.cache=cache;app.backdrop=background;
                int w=surface.PixelWidth,h=surface.PixelHeight;
                using(var frame=app.Picture(w,h)){
                    var data=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                    try{surface.WritePixels(new UI.Int32Rect(0,0,w,h),data.Scan0,data.Stride*h,data.Stride);}
                    finally{frame.UnlockBits(data);}
                }
                painted=app.lastDraw;
            }finally{
                background=app.backdrop;app.backdrop=desk;app.role.cache=saved;
                app.AreaScale=sc;app.lastFace=face;
            }
        }
        int priorStatus=-1;
        bool priorHands;
        void Update(){
            if(syncing)return;
            syncing=true;
            try{
                bool changed=viewed!=app.role;
                if(changed){
                    ClearCache();viewed=app.role;painted=-1;
                    Label("PetName",viewed.config.Name);
                    Get<Controls.TextBlock>("PetName").ToolTip=viewed.config.Name;
                    Label("PetKind",viewed.folder==null?"内置角色":viewed.config.Mode=="layers"?"分层角色":"单图角色");
                    Get<Btn>("Reload").Visibility=Show(viewed.folder!=null);
                    if(gallery)app.TryRole(Populate);
                }
                int status=!app.Visible?2:app.paused?1:0;
                if(status!=priorStatus){
                    Label("Status",status==0?"同步中":status==1?"已暂停":"已隐藏");
                    Label("ShowLabel",app.Visible?"隐藏桌宠":"显示桌宠");
                    Get<UI.Shapes.Ellipse>("Indicator").Fill=Ink(status==0?"#26BA87":status==1?"#EEA044":"#A49DB7");
                    priorStatus=status;painted=-1;
                }
                Check("Sync",!app.paused);Check("Hands",viewed.config.Hands);
                Get<Btn>("GuideSync").Content=app.paused?"恢复同步":"暂停同步";
                Check("Top",app.TopMost);Check("Reduce",app.reduced);Check("Through",app.through);
                if(priorHands!=viewed.config.Hands){priorHands=viewed.config.Hands;painted=-1;}
                int idx=Index();
                Get<Controls.Slider>("Scale").Value=idx;
                Label("ScaleText",app.percent+"%");
                Get<Btn>("Smaller").IsEnabled=idx>0;Get<Btn>("Larger").IsEnabled=idx<app.sizes.DropDownItems.Count-1;
                if(!gallery&&!guide&&painted!=app.lastDraw)Paint();
            }finally{syncing=false;}
        }
        void Page(bool libraryPage){Navigate(libraryPage?"Gallery":"Dashboard");}
        void Navigate(string tabName){
            gallery=tabName=="Gallery";
            guide=tabName=="Guide";
            Get<Controls.Grid>("Controls").Visibility=Show(!gallery&&!guide);
            Get<Controls.Grid>("Library").Visibility=Show(gallery);
            Get<Controls.Grid>("GuidePage").Visibility=Show(guide);
            foreach(string key in new[]{"Gallery","Dashboard","Guide"}){
                bool active=key==tabName;
                Btn tab=Get<Btn>(key);
                tab.Background=Ink(active?"#F0E9FF":"Transparent");
                tab.Foreground=Ink(active?"#7141CE":"#736D83");
            }
            bool refresh=gallery&&viewed==app.role;
            Update();
            if(refresh)app.TryRole(Populate);
        }
        static Images.BitmapImage Thumb(Stream source){
            if(source.Length>24*1024*1024)throw new InvalidDataException();
            byte[] header=new byte[24];
            if(source.Read(header,0,24)!=24||header[0]!=137||header[1]!=80||header[2]!=78||header[3]!=71)
                throw new InvalidDataException();
            int w=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,16));
            int h=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,20));
            if(w<=0||h<=0||w>4096||h>4096)throw new InvalidDataException();
            source.Position=0;
            var img=new Images.BitmapImage();img.BeginInit();
            img.CacheOption=Images.BitmapCacheOption.OnLoad;
            if(w>h)img.DecodePixelWidth=Math.Min(288,w);else img.DecodePixelHeight=Math.Min(288,h);
            img.StreamSource=source;img.EndInit();img.Freeze();
            return img;
        }
        static Media.ImageSource Portrait(string dir){
            var visual=new Media.DrawingVisual();
            using(var dc=visual.RenderOpen()){
                foreach(string layer in new[]{"head","pupils","front"}){
                    string path=Path.Combine(dir,layer+".png");
                    if(layer!="head"&&!File.Exists(path))continue;
                    using(var file=File.OpenRead(path)){
                        var bitmap=Thumb(file);
                        double scale=Math.Min(288.0/bitmap.PixelWidth,240.0/bitmap.PixelHeight);
                        double w=bitmap.PixelWidth*scale,h=bitmap.PixelHeight*scale;
                        dc.DrawImage(bitmap,new UI.Rect((288-w)/2,(240-h)/2,w,h));
                    }
                }
            }
            var result=new Images.RenderTargetBitmap(288,240,96,96,Media.PixelFormats.Pbgra32);
            result.Render(visual);result.Freeze();return result;
        }
        static Controls.TextBlock Text(string label,int size,string color,bool bold){
            return new Controls.TextBlock{Text=label,FontSize=size,Foreground=Ink(color),
                FontWeight=bold?UI.FontWeights.Bold:UI.FontWeights.Normal,TextTrimming=UI.TextTrimming.CharacterEllipsis,
                HorizontalAlignment=UI.HorizontalAlignment.Center,MaxWidth=162};
        }
        void Card(string dir,string title,string type,Media.ImageSource image,bool valid,string problem=null){
            var cards=Get<Controls.WrapPanel>("Cards");
            bool add=type=="add",selected=!add&&dir==app.role.folder;
            var contents=new Controls.StackPanel{Width=176};
            if(image!=null)contents.Children.Add(new Controls.Image{Source=image,Height=132,Width=164,Margin=new UI.Thickness(0,2,0,10)});
            else {
                var symbol=Text(add?"＋":"!",36,"#895BDC",false);
                symbol.Margin=new UI.Thickness(0,0,0,14);contents.Children.Add(symbol);
            }
            contents.Children.Add(Text(title,16,add?"#7649CE":"#342A50",true));
            var note=Text(selected?"✓  正在使用":add?"PNG 或角色包":type,13,selected?"#7549CC":"#82798F",false);
            note.Margin=new UI.Thickness(0,6,0,0);contents.Children.Add(note);
            var button=new Btn{Content=contents,Width=192,Height=234,Padding=new UI.Thickness(0),
                Margin=new UI.Thickness(1,1,13,14),BorderThickness=new UI.Thickness(selected?2:1),
                Background=Ink(selected?"#F6F0FF":add?"#FAF8FF":"#FFFFFF"),
                BorderBrush=Ink(selected?"#8D5FE2":"#E5DFF0"),IsEnabled=valid,ToolTip=problem??dir??title,Tag=dir};
            UI.Controls.ToolTipService.SetShowOnDisabled(button,true);
            UI.Automation.AutomationProperties.SetName(button,title+" "+note.Text);
            button.Click+=delegate{
                app.TryRole(delegate{
                    if(add){Import();return;}
                    if(dir!=app.role.folder)app.ApplyCharacter(dir==null?Character.BuiltIn():Character.Load(dir),true);
                    Page(false);
                });
            };
            cards.Children.Add(button);
        }
        void Populate(){
            var cards=Get<Controls.WrapPanel>("Cards");cards.Children.Clear();
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("h1.png"))
                Card(null,"茜特菈莉","内置角色",Thumb(s),true);
            int invalid=0;
            foreach(var dir in LibraryFolders()){
                string f=Path.Combine(dir,"character.json");
                if(!File.Exists(f))continue;
                try{
                    var p=Profile.Read(f);
                    if(p.Mode=="layers"&&!File.Exists(Path.Combine(dir,"body.png")))throw new InvalidDataException("缺少 body.png");
                    Card(dir,p.Name,p.Mode=="layers"?"分层角色":"单图角色",Portrait(dir),true);
                }catch(Exception e){
                    ++invalid;
                    Card(dir,Path.GetFileName(dir),"素材或配置异常",null,false,dir+Environment.NewLine+e.Message);
                }
            }
            Label("Count",(cards.Children.Count-invalid)+" 个"+(invalid>0?" · "+invalid+" 个异常":""));
            Card(null,"导入新角色","add",null,true);
        }
        public void Open(){
            if(!window.IsVisible)window.Show();
            window.WindowState=UI.WindowState.Normal;
            window.Activate();Page(false);timer.Start();
        }
        void Hide(){timer.Stop();window.Hide();}
        public void Dispose(){
            closing=true;timer.Dispose();window.Close();ClearCache();
            if(background!=null)background.Dispose();
        }
        void Snapshot(string name){
            var scene=Get<Controls.Grid>("Scene");
            window.UpdateLayout();
            var b=new Images.RenderTargetBitmap(928,646,96,96,Media.PixelFormats.Pbgra32);
            b.Render(scene);
            var png=new Images.PngBitmapEncoder();png.Frames.Add(Images.BitmapFrame.Create(b));
            using(var file=File.Create(Path.Combine(here,"tests",name+".png")))png.Save(file);
        }
        public void Verify(){
            Open();timer.Stop();Snapshot("dashboard");
            Get<Btn>("Guide").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            if(!guide||Get<Controls.Grid>("GuidePage").Visibility!=UI.Visibility.Visible)throw new Exception("Usage guide");
            Snapshot("guide");
            bool prior=app.paused;
            Get<Btn>("GuideSync").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            if(app.paused==prior||Get<Controls.CheckBox>("Sync").IsChecked!=prior)throw new Exception("Guide pause");
            Get<Btn>("GuideSync").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            Get<Btn>("Dashboard").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            Get<Btn>("Change").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            if(!gallery||Get<Controls.WrapPanel>("Cards").Children.Count<2)throw new Exception("Gallery");
            Snapshot("gallery");
            string sample=Path.Combine(library,"sample");
            using(var c=Character.BuiltIn()){c.config.Name="界面测试";c.Export(sample);}
            Get<Btn>("Refresh").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            var cards=Get<Controls.WrapPanel>("Cards");
            foreach(Btn item in cards.Children){
                if((string)item.Tag!=sample)continue;
                item.RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));break;
            }
            if(gallery||app.role.folder!=sample||Get<Controls.TextBlock>("PetName").Text!="界面测试")
                throw new Exception("Gallery selection");
            Page(true);
            Get<Btn>("Reload").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            ((Btn)cards.Children[0]).RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            if(gallery||app.role.folder!=null)throw new Exception("Built-in selection");
            bool original=app.paused;
            foreach(var key in new[]{"Sync","Through","Top","Reduce","Hands"}){
                var item=Get<Controls.CheckBox>(key);
                var before=item.IsChecked;
                item.RaiseEvent(new UI.RoutedEventArgs(UI.Controls.CheckBox.ClickEvent));
                if(item.IsChecked==before)throw new Exception("Toggle "+key);
                item.RaiseEvent(new UI.RoutedEventArgs(UI.Controls.CheckBox.ClickEvent));
            }
            var scale=Get<Controls.Slider>("Scale");
            scale.Value=7;
            if(app.percent!=200)throw new Exception("Scale");
            scale.Value=1;
            Get<Btn>("ShowPet").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            if(app.Visible)throw new Exception("Hide");
            Get<Btn>("ShowPet").RaiseEvent(new UI.RoutedEventArgs(Btn.ClickEvent));
            if(!app.Visible||app.paused!=original)throw new Exception("Show");
            Hide();Open();Hide();
            File.WriteAllText(Path.Combine(here,"tests","dashboard.txt"),"Panel, guide, pause, gallery, switches, scale, visibility, reopen OK");
        }
    }
    void CheckDashboard(){
        string folder=Path.Combine(here,"tests");
        Directory.CreateDirectory(folder);
        options=Path.Combine(folder,"ui-window.ini");
        File.WriteAllLines(options,new[]{"40","40","85","True","False","False"});
        Setup();Show();tick.Stop();DeviceEvents(false);
        library=Path.Combine(folder,"ui-"+Guid.NewGuid().ToString("N"));
        selection=Path.Combine(library,"choice.txt");
        Directory.CreateDirectory(library);
        try{panel=new Dashboard(this);panel.Verify();}
        finally{
            if(Path.GetDirectoryName(Path.GetFullPath(library))==folder&&Path.GetFileName(library).StartsWith("ui-"))
                Directory.Delete(library,true);
        }
    }
}

