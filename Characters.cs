using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Collections.Generic;

partial class Studio {
    // Version 1: coordinates are relative to the top-left of the unscaled 346 x 386 window.
    public sealed class Profile {
        public int Version;
        public string Name;
        public string Mode="layers";
        public float[] Head={79.5f,11,207,191},Body={50,162,266,151};
        public float[] EyeCenter={185,142},LeftShoulder={141,208},RightShoulder={225,208};
        // Optional chin pivot for fitted layers. Legacy profiles keep their original layout.
        public float ChinY;
        public float SleeveTurn=1;
        public float[] PupilTravel={4,2.5f};
        public bool Hands=true;
        public string SkinLight="#FFE9DF",SkinShade="#F5C3BA",Outline="#642F53";
        public static int RGB(string hex){
            int value;
            if(hex==null||hex.Length!=7||hex[0]!='#'||!int.TryParse(hex.Substring(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out value))
                throw new InvalidDataException("颜色必须使用 #RRGGBB 格式。");
            return value;
        }
        static void Range(float[] a,string key,params float[] limits){
            if(a==null||a.Length*2!=limits.Length)throw new InvalidDataException(key+" 的坐标数量不正确。");
            for(int i=0;i<a.Length;i++)if(!(a[i]>=limits[i*2]&&a[i]<=limits[i*2+1]))
                throw new InvalidDataException(key+" 超出画布允许的范围。");
        }
        public void Validate(){
            if(Version!=1)throw new InvalidDataException("仅支持 Version 为 1 的角色包。");
            if(String.IsNullOrWhiteSpace(Name)||Name.Length>36||Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new InvalidDataException("请填写 1 至 36 个可用于文件名的字符作为 Name。");
            if(Mode!="layers"&&Mode!="portrait")throw new InvalidDataException("Mode 应为 layers 或 portrait。");
            Range(Head,"Head",-346,W,-386,H,1,692,1,772);
            Range(Body,"Body",-346,W,-386,H,1,692,1,772);
            if(Head[0]+Head[2]<=0||Head[1]+Head[3]<=0||Head[1]>=293||Head[0]>=W)throw new InvalidDataException("头部位于可见区域之外。");
            Range(EyeCenter,"EyeCenter",0,W,0,H);
            if(!(ChinY>=0&&ChinY<=H))throw new InvalidDataException("ChinY 超出画布。");
            if(!(SleeveTurn>=0&&SleeveTurn<=1))throw new InvalidDataException("SleeveTurn 应在 0 到 1 之间。");
            Range(LeftShoulder,"LeftShoulder",30,315,30,266);
            Range(RightShoulder,"RightShoulder",30,315,30,266);
            Range(PupilTravel,"PupilTravel",0,50,0,50);
            RGB(SkinLight);RGB(SkinShade);RGB(Outline);
        }
        public static Profile Read(string path){
            if(new FileInfo(path).Length>32768)throw new InvalidDataException("角色配置过大。");
            var json=new JavaScriptSerializer{MaxJsonLength=32768,RecursionLimit=8};
            Profile p=json.Deserialize<Profile>(File.ReadAllText(path,Encoding.UTF8));
            if(p==null)throw new InvalidDataException("角色配置为空。");
            p.Validate();return p;
        }
    }
    sealed class Character : IDisposable {
        public Profile config;
        public Bitmap[] images=new Bitmap[9],cache=new Bitmap[9];
        public Eyes originalEyes;
        public int light,shade,outline;
        public string folder;
        public Icon avatar;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
        public Icon Avatar(){
            if(avatar!=null)return avatar;
            if(folder==null)return avatar=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            using(var tile=new Bitmap(48,48)){
                using(var g=Graphics.FromImage(tile)){
                    Quality(g);
                    var head=images[1];
                    float scale=48f/Math.Max(head.Width,head.Height);
                    float w=head.Width*scale,h=head.Height*scale;
                    foreach(int i in new[]{1,2,3})if(images[i]!=null)
                        g.DrawImage(images[i],(48-w)/2,(48-h)/2,w,h);
                }
                var ptr=tile.GetHicon();
                try{using(var icon=Icon.FromHandle(ptr))avatar=(Icon)icon.Clone();}
                finally{DestroyIcon(ptr);}
            }
            return avatar;
        }
        static readonly string[] slots={null,"head","pupils","front","blink","wink","body","sleeve","cuff"};
        Character(Profile p){
            config=p;light=Profile.RGB(p.SkinLight);shade=Profile.RGB(p.SkinShade);outline=Profile.RGB(p.Outline);
        }
        public static Character BuiltIn(){
            var c=new Character(new Profile{
                Version=1,Name="茜特菈莉",ChinY=195.5f,
                Head=new[]{71.5f,11.6f,220f,202.9f}, Body=new[]{50f,166f,266f,151f},
                EyeCenter=new[]{184f,150.6f},LeftShoulder=new[]{143f,211f},RightShoulder=new[]{223f,211f}
            });
            try{
                foreach(int i in new[]{1,4,5})c.images[i]=Part("h"+i);
                c.images[6]=Part("body");
                using(var arm=Part("arm"))PrepareArms(arm,out c.images[7],out c.images[8]);
                c.originalEyes=new Eyes(c.images[1]);
                return c;
            }catch{c.Dispose();throw;}
        }
        long remaining=24000000;
        static uint BigEndian(byte[] b,int i){
            return ((uint)b[i]<<24)|((uint)b[i+1]<<16)|((uint)b[i+2]<<8)|b[i+3];
        }
        Bitmap ReadImage(string file){
            using(var stream=File.OpenRead(file)){
                byte[] header=new byte[24];
                if(stream.Length>24*1024*1024||stream.Read(header,0,24)!=24||
                   BigEndian(header,0)!=0x89504e47||BigEndian(header,4)!=0x0d0a1a0a||BigEndian(header,12)!=0x49484452)
                    throw new InvalidDataException(Path.GetFileName(file)+" 不是有效的 PNG，或超过 24 MB。");
                uint w=BigEndian(header,16),h=BigEndian(header,20);
                if(w==0||h==0||w>4096||h>4096||(remaining-=(long)w*h)<0)
                    throw new InvalidDataException("单图边长上限 4096，整包最多 2400 万像素。");
                stream.Position=0;
                using(var source=Image.FromStream(stream,false,true)){
                    if(source.Width!=w||source.Height!=h)throw new InvalidDataException("PNG 尺寸异常。");
                    return new Bitmap(source);
                }
            }
        }
        public static Character Portrait(string file){
            string name=Path.GetFileNameWithoutExtension(file).Trim();
            if(name.Length>36)name=name.Substring(0,36);
            var p=new Profile{Version=1,Name=name,Mode="portrait"};
            var c=new Character(p);
            try{
                var b=c.images[1]=c.ReadImage(file);
                float scale=Math.Min(315f/b.Width,284f/b.Height);
                float w=Math.Max(1,b.Width*scale),h=Math.Max(1,b.Height*scale);
                p.Head=new[]{(W-w)/2,294-h,w,h};
                p.EyeCenter=new[]{W*.5f,294-h*.57f};
                p.LeftShoulder=new[]{W*.5f-w*.16f,Math.Min(260,294-h*.30f)};
                p.RightShoulder=new[]{W*.5f+w*.16f,p.LeftShoulder[1]};
                p.Validate();return c;
            }catch{c.Dispose();throw;}
        }
        public static Character Load(string dir){
            var p=Profile.Read(Path.Combine(dir,"character.json"));
            var c=new Character(p){folder=dir};
            try{
                for(int i=1;i<slots.Length;i++){
                    string path=Path.Combine(dir,slots[i]+".png");
                    if(!File.Exists(path)){
                        if(i==1||i==6&&p.Mode=="layers")throw new InvalidDataException("缺少 "+Path.GetFileName(path));
                        continue;
                    }
                    c.images[i]=c.ReadImage(path);
                    if((i==2||i==3)&&c.images[i].Size!=c.images[1].Size)
                        throw new InvalidDataException(slots[i]+".png 应与 head.png 画布大小相同。");
                }
                return c;
            }catch{c.Dispose();throw;}
        }
        public void Export(string dest){
            Directory.CreateDirectory(dest);
            for(int i=1;i<slots.Length;i++)if(images[i]!=null){
                using(var f=new FileStream(Path.Combine(dest,slots[i]+".png"),FileMode.CreateNew))
                    images[i].Save(f,ImageFormat.Png);
            }
            // Publish the manifest last so interrupted copies never appear in the menu.
            using(var f=new FileStream(Path.Combine(dest,"character.json"),FileMode.CreateNew))
            using(var writer=new StreamWriter(f,new UTF8Encoding(false)))
                writer.WriteLine(new JavaScriptSerializer().Serialize(config).Replace(",\"",",\r\n  \""));
        }
        public void Dispose(){
            if(avatar!=null)avatar.Dispose();
            foreach(var b in images)if(b!=null)b.Dispose();
            foreach(var b in cache)if(b!=null)b.Dispose();
        }
    }
    Character role;
    static string library=Path.Combine(here,"Characters");
    static string selection=Path.Combine(here,"character.txt");
    static string template=Path.Combine(here,"角色模板");
    static string bundled;
    static bool Writable(string dir){
        try{
            var probe=Path.Combine(dir,".write-"+Guid.NewGuid().ToString("N"));
            using(new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    static void ConfigureStorage(string root){
        options=Path.Combine(root,"window.ini");
        selection=Path.Combine(root,"character.txt");
        library=Path.Combine(root,"Characters");
        template=Path.Combine(root,"角色模板");
        bundled=String.Equals(root,here,StringComparison.OrdinalIgnoreCase)?null:Path.Combine(here,"Characters");
    }
    static string documents=here;
    static bool PrepareBundle(string root){
        var assembly=typeof(Studio).Assembly;
        const string prefix="Bundle/";
        if(assembly.GetManifestResourceInfo(prefix+"使用说明.txt")==null)return false;
        ConfigureStorage(root);
        documents=Path.Combine(root,"Bundled",assembly.GetName().Version.ToString());
        bundled=Path.Combine(documents,"Characters");
        foreach(string resource in assembly.GetManifestResourceNames()){
            if(!resource.StartsWith(prefix,StringComparison.Ordinal))continue;
            string path=Path.Combine(documents,resource.Substring(prefix.Length).Replace('/','\\'));
            if(File.Exists(path))continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Publish only complete files, even if two launches overlap.
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var input=assembly.GetManifestResourceStream(resource))
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    input.CopyTo(output);
                try{File.Move(temp,path);}
                catch(IOException){if(!File.Exists(path))throw;}
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        return true;
    }
    static void PrepareStorage(){
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CitlaliKeys");
        if(PrepareBundle(root))return;
        // Retain portable settings when possible. A protected installation
        // can still use its bundled art alongside the current user's imports.
        if(Writable(here)&&(!Directory.Exists(library)||Writable(library)))return;
        Directory.CreateDirectory(root);
        ConfigureStorage(root);
    }
    static string[] LibraryFolders(){
        var result=new List<string>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string dir in new[]{library,bundled}){
            if(!Directory.Exists(dir))continue;
            try{
                foreach(string folder in Directory.GetDirectories(dir))
                    if(File.Exists(Path.Combine(folder,"character.json"))&&seen.Add(Path.GetFileName(folder)))result.Add(folder);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        result.Sort(StringComparer.CurrentCultureIgnoreCase);
        return result.ToArray();
    }
    static string ResolveRole(string id){
        string local=Path.Combine(library,id);
        if(bundled!=null&&!File.Exists(Path.Combine(local,"character.json")))return Path.Combine(bundled,id);
        return local;
    }
    ToolStripMenuItem roles;
    string caption {get{return role.config.Name+" · 键鼠同步";}}
    static string AvailableFolder(string root,string name){
        string dir=Path.Combine(root,"角色-"+name.Trim().TrimEnd('.'));
        for(int i=2;Directory.Exists(dir)||File.Exists(dir)||bundled!=null&&Directory.Exists(Path.Combine(bundled,Path.GetFileName(dir)));i++)
            dir=Path.Combine(root,"角色-"+name.Trim().TrimEnd('.')+"-"+i);
        return dir;
    }
    void ApplyCharacter(Character next,bool remember){
        var old=role;
        role=next;
        try{
            next.Avatar();
            using(var trial=Picture(Area.Width,Area.Height)){}
            if(remember)File.WriteAllText(selection,next.folder==null?"":Path.GetFileName(next.folder),Encoding.UTF8);
        }catch{role=old;next.Dispose();throw;}
        Text=caption;
        if(tray!=null){tray.Icon=role.Avatar();tray.Text=caption;}
        if(old!=null)old.Dispose();
        ClearInput();lastFace=-1;dirty=true;
    }
    void LoadSprites(bool restore){
        role=Character.BuiltIn();
        if(!restore||!File.Exists(selection))return;
        try{
            string id=File.ReadAllText(selection).Trim();
            if(id=="")return;
            if(id=="."||id==".."||id.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new InvalidDataException("无效的目录名。");
            ApplyCharacter(Character.Load(ResolveRole(id)),false);
        }catch(Exception ex){startupWarning=ex.Message;}
    }
    string startupWarning;
    void TryRole(Action action){
        try{action();}
        catch(Exception ex){MessageBox.Show("无法完成角色操作。\n"+ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    void Install(string file){
        string dir=Path.GetDirectoryName(file);
        bool png=String.Equals(Path.GetExtension(file),".png",StringComparison.OrdinalIgnoreCase);
        if(!png&&!String.Equals(Path.GetFileName(file),"character.json",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择角色包中的 character.json 或一张 PNG。");
        if(!png&&(String.Equals(Path.GetDirectoryName(dir),library,StringComparison.OrdinalIgnoreCase)||
            bundled!=null&&String.Equals(Path.GetDirectoryName(dir),bundled,StringComparison.OrdinalIgnoreCase))){
            ApplyCharacter(Character.Load(dir),true);return;
        }
        string dest;
        using(var c=png?Character.Portrait(file):Character.Load(dir)){
            dest=AvailableFolder(library,c.config.Name);
            c.Export(dest);
        }
        ApplyCharacter(Character.Load(dest),true);
    }
    void ImportCharacter(){
        using(var dialog=new OpenFileDialog()){
            dialog.Title="选择角色包中的 character.json 或透明半身 PNG";
            dialog.Filter="角色包或图片|character.json;*.png|角色包|character.json|PNG 图片|*.png";
            dialog.RestoreDirectory=true;
            if(dialog.ShowDialog()==DialogResult.OK)Install(dialog.FileName);
        }
    }
    static void MakeTemplate(){
        if(Directory.Exists(template))return;
        using(var c=Character.BuiltIn()){c.config.Name="分层示例";c.Export(template);}
    }
    static void OpenFolder(string dir){
        Directory.CreateDirectory(dir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{FileName=dir,UseShellExecute=true});
    }
    void RoleItem(string label,string dir){
        var item=new ToolStripMenuItem(label.Replace("&","&&")){Checked=role.folder==dir};
        item.Click+=delegate{TryRole(()=>ApplyCharacter(dir==null?Character.BuiltIn():Character.Load(dir),true));};
        roles.DropDownItems.Add(item);
    }
    void BuildRoles(){
        var previous=new ToolStripItem[roles.DropDownItems.Count];
        roles.DropDownItems.CopyTo(previous,0);
        roles.DropDownItems.Clear();
        foreach(var item in previous)item.Dispose();
        RoleItem("茜特菈莉（内置）",null);
        TryRole(delegate{
            foreach(string dir in LibraryFolders()){
                string file=Path.Combine(dir,"character.json");
                if(!File.Exists(file))continue;
                try{
                    string name=Profile.Read(file).Name;
                    if(Path.GetFileName(dir)!="角色-"+name)name+="  ("+Path.GetFileName(dir)+")";
                    RoleItem(name,dir);
                }catch{roles.DropDownItems.Add(Path.GetFileName(dir)+"（配置无效）").Enabled=false;}
            }
        });
        roles.DropDownItems.Add(new ToolStripSeparator());
        roles.DropDownItems.Add("导入角色包或 PNG…",null,delegate{TryRole(ImportCharacter);});
        var showHands=new ToolStripMenuItem("显示联动手臂（本次）"){Checked=role.config.Hands,CheckOnClick=true};
        showHands.Click+=delegate{role.config.Hands=showHands.Checked;dirty=true;};
        roles.DropDownItems.Add(showHands);
        roles.DropDownItems.Add("打开角色库",null,delegate{TryRole(()=>OpenFolder(library));});
        roles.DropDownItems.Add("打开分层模板",null,delegate{TryRole(delegate{MakeTemplate();OpenFolder(template);});});
        roles.DropDownItems.Add("角色制作说明",null,delegate{
            TryRole(()=>System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+Path.Combine(documents,"角色接口说明.md")+"\""));
        });
        if(role.folder!=null){
            roles.DropDownItems.Add(new ToolStripSeparator());
            roles.DropDownItems.Add("打开当前角色目录",null,delegate{TryRole(()=>OpenFolder(role.folder));});
            roles.DropDownItems.Add("重新加载当前角色",null,delegate{TryRole(()=>ApplyCharacter(Character.Load(role.folder),true));});
        }
    }
    void AddRoleMenu(){
        roles=new ToolStripMenuItem("角色管理");
        roles.DropDownItems.Add("加载角色");
        roles.DropDownOpening+=delegate{BuildRoles();};
        menu.Items.Add(roles);
        menu.Items.Add("导入角色…",null,delegate{TryRole(ImportCharacter);});
        menu.Items.Add(new ToolStripSeparator());
    }
    void CheckRoles(){
        string tests=Path.Combine(here,"tests");
        Directory.CreateDirectory(tests);
        string scratch=Path.Combine(tests,"roles-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        library=Path.Combine(scratch,"Characters");
        selection=Path.Combine(scratch,"choice.txt");
        string src=Path.Combine(scratch,"source");
        try{
            using(var c=Character.BuiltIn()){c.config.Name="示例角色";c.Export(src);}
            string file=Path.Combine(src,"character.json");
            Install(file);
            if(role.config.Name!="示例角色"||role.originalEyes!=null||role.images[8]==null)throw new Exception("Layered import");
            string first=role.folder;
            Advance(20,0,new Point(100,100),65,13);
            Preview("layers");
            Install(file);
            if(first==role.folder||!File.Exists(Path.Combine(first,"head.png")))throw new Exception("Duplicate");
            Install(Path.Combine(src,"head.png"));
            if(role.config.Mode!="portrait"||role.images[6]!=null)throw new Exception("Portrait");
            string saved=role.folder;
            using(var next=new Studio()){
                next.LayoutDesk();next.LoadSprites(true);
                if(next.role.folder!=saved||next.startupWarning!=null)throw new Exception("Restore");
            }
            menu=new ContextMenuStrip();AddRoleMenu();
            BuildRoles();BuildRoles();
            if(roles.DropDownItems.Count<10)throw new Exception("Role menu");
            bool previousHands=role.config.Hands;
            foreach(ToolStripItem item in roles.DropDownItems)if(item.Text.StartsWith("显示联动手臂"))item.PerformClick();
            if(role.config.Hands==previousHands)throw new Exception("Hand visibility");
            roles.DropDownItems[0].PerformClick();
            if(role.folder!=null||role.originalEyes==null||File.ReadAllText(selection)!="")throw new Exception("Built-in");
            File.WriteAllText(file,"{\"Version\":1,\"Name\":\"Minimal\",\"Hands\":false}");
            File.Copy(Path.Combine(src,"head.png"),Path.Combine(src,"pupils.png"));
            File.Copy(Path.Combine(src,"head.png"),Path.Combine(src,"front.png"));
            Install(file);
            if(role.config.Hands||role.cache[2]==null||role.cache[3]==null)throw new Exception("Extra layers");
            var current=role;
            string choice=File.ReadAllText(selection);
            foreach(string bad in new[]{"{}","{\"Version\":1,\"Name\":\"../bad\"}","{\"Version\":1,\"Name\":\"bad\",\"Head\":[1]}","{\"Version\":2,\"Name\":\"v2\"}"}){
                File.WriteAllText(file,bad);
                try{Install(file);throw new Exception("Invalid manifest accepted");}catch(InvalidDataException){}
            }
            File.WriteAllText(file,"{\"Version\":1,\"Name\":\"bad\"}");
            File.Delete(Path.Combine(src,"body.png"));
            try{Install(file);throw new Exception("Missing body accepted");}catch(InvalidDataException){}
            File.WriteAllText(Path.Combine(src,"head.png"),"broken");
            try{Install(file);throw new Exception("Invalid image accepted");}catch(InvalidDataException){}
            if(current!=role||choice!=File.ReadAllText(selection))throw new Exception("Lost active role");
            File.WriteAllText(selection,"missing");
            using(var next=new Studio()){
                next.LayoutDesk();next.LoadSprites(true);
                if(next.role.folder!=null||next.startupWarning==null)throw new Exception("Fallback");
            }
            File.WriteAllText(Path.Combine(tests,"characters.txt"),
                "Layers, PNG, duplicate, menu switch, restore, pupils, invalid config, missing image, corrupt PNG, fallback OK");
        }finally{
            if(Path.GetDirectoryName(Path.GetFullPath(scratch))==tests&&Path.GetFileName(scratch).StartsWith("roles-"))
                Directory.Delete(scratch,true);
        }
    }
}


