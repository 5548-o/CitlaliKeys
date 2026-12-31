using System;
using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Linq;
class TestRun{
 [STAThread] public static int Main(string[] args){
  try { Application.EnableVisualStyles(); Studio.VerifyPacks(args[0],args[1]);return 0; }
  catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
partial class Studio{
 public static void VerifyPacks(string lib,string dest){
  int i=0;
  string[] names={"知更鸟","知更鸟·晴歌","桑多涅","奥黛塔","茜特菈莉"};
  using(var page=new Bitmap(346*5,386*2))
  using(var g=Graphics.FromImage(page)){
   g.Clear(Color.FromArgb(248,247,253));
   g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   foreach(string name in names){
    string dir=Path.GetFullPath(Path.Combine(lib,"角色-"+name));
    bool builtin=name=="茜特菈莉";
    string test=Path.GetFullPath(Path.Combine(dest,name));
    Directory.CreateDirectory(test);
    here=Path.GetDirectoryName(test);
    using(var f=new Studio()){
     f.LayoutDesk(); f.LoadSprites(false);
     var c=builtin?Character.BuiltIn():Character.Load(dir);
     f.ApplyCharacter(c,false);
     if(c.config.Name!=name || !c.config.Hands || !builtin && c.images.Skip(1).Any(b=>b==null))throw new Exception("Missing "+name);
     here=test;
     f.Check();
     var temp=Path.Combine(test,"tests");
     f.ClearInput(); f.t=3950; f.Preview("blink"); f.t=4200;f.wink=f.t; f.Preview("wink");
     f.CheckAction();
     f.VerifyRig();
     Console.WriteLine(name+" "+File.ReadAllText(Path.Combine(temp,"check.txt")));
     string[] poses={"chord","typing","drag","right","space"};
     for(int j=0;j<2;j++){
      using(var shot=new Bitmap(Path.Combine(temp,j==0?"idle.png":poses[i]+".png")))
       g.DrawImage(shot,i*346,j*386,346,386);
     }
    }
    i++;
   }
   if(i==5)page.Save(Path.Combine(dest,"五角色键鼠同步.png"),ImageFormat.Png);
  }
 }
 public void CheckAction(){
    var center=new Point(2360,1246);
    ClearInput();t=1100;Advance(20,0,center,162,67);
    if(near.key==null||far.key==null)throw new Exception("Ctrl+C");
    Preview("chord"); ClearInput();
    Advance(20,0,center,71,72); Preview("close");
    ClearInput();Advance(20,0,center);
    Advance(3,1,new Point(320,690));Preview("reach");
    Advance(22,1,new Point(320,690),27); Preview("long");
    Advance(22,0,new Point(320,690));ClearInput();
    t=4600;wink=4450;Preview("wink-tilt");
    reduced=true;Advance(45,0,new Point(10,10),65);Preview("reduced");
    if(Math.Abs(lean.x)>.01||reach.x>.01||Math.Abs(headRoll)>.01)throw new Exception("reduced motion");
    reduced=false;ClearInput();
    var sw=System.Diagnostics.Stopwatch.StartNew();
    for(int j=0;j<65;j++){
      Advance(1,j>16&&j<37?1:0,new Point(30*j,18*j),j%9<4?65:0);
      using(var bmp=Picture(294,328)){}
    }
    Console.WriteLine("85% render 65 frames "+sw.ElapsedMilliseconds+"ms");
 }
 // Render each palm independently to check the actual silhouette after wrist rotation.
 Bitmap HandPatch(Hand hand,float x,float y,int half,int zoom){
    Pose b,h;
    Poses(out b,out h);
    var p=b.Shoulder(hand==near?role.config.LeftShoulder:role.config.RightShoulder);
    var patch=new Bitmap(half*2*zoom,half*2*zoom);
    using(var g=Graphics.FromImage(patch)){
      Quality(g);g.ScaleTransform(zoom,zoom);g.TranslateTransform(half-x,half-y);
      DrawHand(g,hand,p);
    }
    return patch;
 }
 void VerifyRig(){
    var center=new Point(pos.X+(int)role.config.EyeCenter[0],pos.Y+(int)role.config.EyeCenter[1]);
    percent=100;
    foreach(int buttons in new[]{0,1})foreach(var key in board){
       ClearInput(); t=1000; Advance(30,buttons,center,key.id);
       var hand=buttons==1||far.key==key?far:near;
       int digit=Digit(key);
       double angle=hand.angle.x*Math.PI/180;
       float lateral=Offset(digit)*hand.side,depth=5*hand.finger[digit].x-Shorter(digit);
       float tx=hand.x.x+lateral*(float)Math.Cos(angle)-depth*(float)Math.Sin(angle);
       float ty=hand.y.x+lateral*(float)Math.Sin(angle)+depth*(float)Math.Cos(angle);
       using(var img=HandPatch(hand,tx,ty,4,5)){
         if(hand.key!=key||tx<key.x||tx>key.x+key.w||ty<key.y||ty>key.y+10||img.GetPixel(20,20).A<180)
          throw new Exception("Fingertip gap "+key.id+" drag "+buttons);
       }
    }
    foreach(var pair in new[]{new[]{89,72},new[]{89,78},new[]{117,55},new[]{89,55},new[]{117,72},new[]{71,72}}){
       ClearInput(); Advance(25,0,center,pair);
       if(near.key==null||far.key==null)throw new Exception("Missing chord");
       int count=0;
       using(var l=HandPatch(near,367,558,44,2))
       using(var r=HandPatch(far,367,558,44,2)){
         for(int y=0;y<l.Height;y++)for(int x=0;x<l.Width;x++)
           if(l.GetPixel(x,y).A>128&&r.GetPixel(x,y).A>128)count++;
       }
       if(count>0)throw new Exception("Overlap "+pair[0]+"+"+pair[1]+" area "+count/4.0);
    }
    foreach(int scale in new[]{70,85,100,110,125,150,175,200}){
       percent=scale;
       foreach(var direction in new[]{new Point(-1600,0),new Point(5000,0),new Point(3000,2400)}){
         ClearInput();t=4200;
         Advance(45,1,direction,27);
         wink=t-170;
         Pose b,h;Poses(out b,out h);
         if(Math.Abs(h.y-b.y)>2.26f||Math.Abs(h.x-b.x)>4.3f)throw new Exception("Chin detached");
         using(var frame=Picture(Area.Width,Area.Height)){
           for(int i=0;i<frame.Height;i++)
             if(frame.GetPixel(0,i).A>12||frame.GetPixel(frame.Width-1,i).A>12)
              throw new Exception("Side clip "+role.config.Name+" "+scale+" y="+i+" "+direction);
           for(int i=0;i<frame.Width;i++)
             if(frame.GetPixel(i,0).A>12||frame.GetPixel(i,frame.Height-1).A>12)
              throw new Exception("Top/bottom clip "+role.config.Name+" "+scale+" x="+i+" "+direction);
         }
       }
    }
    ClearInput();
    File.AppendAllText(Path.Combine(here,"tests","check.txt"),
     Environment.NewLine+"158 rendered contacts, 6 close key pairs, 24 extreme poses OK");
 }
}
