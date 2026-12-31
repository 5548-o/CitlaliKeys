using System;
using System.Text;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
partial class Studio {
    static Bitmap Part(string key){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(key+".png"))
        using(var b=new Bitmap(s)) return new Bitmap(b);
    }
    float headRoll;
    // Stagger lid closures. A deliberate wink takes priority over a blink.
    static bool Blinking(long now){
        long p=now%17780;
        return p>=3880&&p<4010 || p>=7310&&p<7425 ||
               p>=12480&&p<12610 || p>=12810&&p<12900 ||
               p>=16600&&p<16730;
    }
    int Face(){
        if(paused)return 1;
        if(t-wink<340&&role.images[5]!=null)return 5;
        if(Blinking(t)&&t-wink>720&&!reduced&&role.images[4]!=null)return 4;
        return 1;
    }
    static float clamp(float x){return Math.Max(0f,Math.Min(x,1f));}
    static float ease(float x){x=clamp(x);return x*x*(3f-2f*x);}
    static float wave(long age){return age<0||age>190?0f:age<46?ease((age+12)/58f):1f-ease((age-46)/144f);}
    // Remap only the interior of the two eye openings. Keep lashes and lids fixed.
    class Eyes {
        const int w=274,h=75,ox=110,oy=268;
        readonly int[] original=new int[w*h],pixels=new int[w*h];
        // Aperture and iris boundaries on the supplied front view, every four pixels.
        static readonly float[] outer={165,151,142,136,132,129,128,127,128,129,130,132,135,140,148,161};
        static readonly float[] inner={170,186,194,199,202,204,205,206,206,205,204,202,199,195,190,168};
        static readonly float[] irisL={161,154,150,147,145,143,142,142,142,143,144,146,148,151,156,163};
        static readonly float[] irisR={170,184,193,198,202,203,204,205,204,204,202,200,198,194,189,168};
        static float Edge(float[] curve,float y){
            float u=limit((y-277)/4,0,14.9999f);
            int i=(int)u;
            return curve[i]+(curve[i+1]-curve[i])*(u-i);
        }
        readonly Rectangle rect=new Rectangle(ox,oy,w,h);
        int oldX,oldY;
        public Eyes(Bitmap b){
            var data=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),original,y*w,w);
            b.UnlockBits(data);
        }
        static int Mix(int a,int b,int f){
            int inv=256-f;
            return unchecked((int)0xff000000)|((((a&0xff00ff)*inv+(b&0xff00ff)*f)>>8)&0xff00ff)
                |((((a&0xff00)*inv+(b&0xff00)*f)>>8)&0xff00);
        }
        public bool Look(Bitmap b,float dx,float dy){
            int ix=(int)Math.Round(dx*42),iy=(int)Math.Round(dy*26);
            if(ix==oldX&&iy==oldY)return false;
            oldX=ix;oldY=iy;
            for(int i=0;i<pixels.Length;i++){
                int px=i%w+ox,py=i/w+oy;
                bool mirror=px>244;
                int u=mirror?494-px:px;
                pixels[i]=original[i];
                if(py<=277||py>=337||u<126||u>207)continue;
                float coverage=clamp(Math.Min(u-Edge(outer,py),Edge(inner,py)-u)+.8f);
                if(coverage<=0)continue;
                float y=py-iy*.22f*ease(Math.Min(py-277,337-py)/22f);
                float sample=u-(mirror?-1:1)*ix*.25f*ease((py-277)/15f);
                float x=(mirror?494-sample:sample)-ox;
                y-=oy;
                int at=(int)y*w+(int)x,fx=(int)((x-(int)x)*256),fy=(int)((y-(int)y)*256);
                int color=Mix(Mix(original[at],original[at+1],fx),Mix(original[at+w],original[at+w+1],fx),fy);
                // Expose sclera behind the iris without stretching the dark rim or the eyelids.
                float outside=Math.Max(Edge(irisL,y+oy)-sample,sample-Edge(irisR,y+oy));
                if(outside>0){
                    int white=Mix(0xb4a4c3,0xfffafa,(int)(256*ease((py-281)/33f)));
                    color=Mix(color,white,(int)(256*clamp(outside/2)));
                }
                pixels[i]=Mix(original[i],color,(int)(256*coverage));
            }
            var data=b.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            for(int y=0;y<h;y++)Marshal.Copy(pixels,y*w,IntPtr.Add(data.Scan0,y*data.Stride),w);
            b.UnlockBits(data);
            return true;
        }
    }
    // Coordinates are local to the pet, except for the two hand solvers.
    // A single transform moves the collar, both shoulder sockets and the head pivot.
    struct Pose {
        public float cx,cy,x,y,angle;
        public PointF Shoulder(float[] p){
            double a=angle*Math.PI/180;
            float c=(float)Math.Cos(a),s=(float)Math.Sin(a);
            float dx=p[0]-cx,dy=p[1]-cy;
            return new PointF(LeftEdge+x+dx*c-dy*s,TopEdge+y+dy*c+dx*s);
        }
    }
    void Poses(out Pose body,out Pose head){
        var cfg=role.config;
        float chin=cfg.ChinY>0?cfg.ChinY:cfg.Head[1]+cfg.Head[3]*.88f;
        float axis=cfg.ChinY>0?(cfg.LeftShoulder[0]+cfg.RightShoulder[0])*.5f:cfg.EyeCenter[0];
        body=new Pose{cx=axis,x=axis,cy=chin,y=chin};
        head=body;headRoll=0;
        if(paused||reduced)return;

        float winkWeight=role.images[5]!=null?ease((t-wink)/128f)*(1-ease((t-wink-205)/278f)):0;
        // Rib cage leads the chin on inhalation. Keep the jaw in contact even looking up.
        double phase=t*.00168+.17*Math.Sin(t*.00071);
        float breath=(float)(1.34*Math.Sin(phase)+.28*Math.Sin(phase*2+.55));
        float sway=(float)Math.Sin(t*.00109+.6);
        body.x+=lean.x+1.25f*sway;
        body.y+=forward.x+breath+.95f*beat.x+.8f*winkWeight;
        body.angle=shoulderRoll.x+.52f*sway;
        head=body;
        head.x+=headX.x*2.65f-limit(.018f*lean.v,-1.6f,1.6f);
        head.y+=limit(1.45f*headY.x+.97f*nod.x+.64f*winkWeight-
            .35f*(float)Math.Cos(phase),-1.55f,2.25f);
        head.angle=headRoll=limit(headX.x*2.55f+.64f*body.angle-.39f*balance.x-
            3.85f*winkWeight+.36f*(float)Math.Sin(t*.00156),-5.4f,4.1f);
    }
    // Bake a soft occlusion under the jaw into the cached body only, preserving alpha.
    void ShadeCollar(Bitmap b,Profile cfg){
        var box=cfg.Body;
        float cx=(cfg.LeftShoulder[0]+cfg.RightShoulder[0])*.5f-box[0];
        float cy=cfg.ChinY-box[1];
        for(int y=0;y<b.Height;y++){
            float dy=(y+.5f)*box[3]/b.Height-cy;
            if(dy< -12||dy>13)continue;
            for(int x=0;x<b.Width;x++){
                float dx=((x+.5f)*box[2]/b.Width-cx)/50f;
                float strength=(1-ease(Math.Abs(dx)))*(1-ease((dy+3+dx*dx*8)/15f));
                if(strength<=0)continue;
                Color c=b.GetPixel(x,y);
                if(c.A>0)b.SetPixel(x,y,Color.FromArgb(c.A,C(Tint(c.ToArgb()&0xffffff,role.outline,strength*.24f))));
            }
        }
    }
    void Layer(Graphics g,int i,Pose pose,float offsetX=0,float offsetY=0){
        float sc=AreaScale;
        var box=i==6?role.config.Body:role.config.Head;
        int iw=Math.Max(1,(int)Math.Round(sc*box[2])),ih=Math.Max(1,(int)Math.Round(sc*box[3]));
        var b=role.cache[i];
        if(b==null||b.Width!=iw||b.Height!=ih){
            if(b!=null)b.Dispose();
            b=role.cache[i]=new Bitmap(iw,ih,PixelFormat.Format32bppPArgb);
            using(var gg=Graphics.FromImage(b)){
                Quality(gg);gg.DrawImage(role.images[i],new Rectangle(0,0,iw,ih));
            }
            if(i==6&&role.config.ChinY>0)ShadeCollar(b,role.config);
        }
        var saved=g.Save();g.ResetTransform();
        g.InterpolationMode=InterpolationMode.Bilinear;
        g.TranslateTransform(pose.x*sc,pose.y*sc);
        g.RotateTransform(pose.angle);
        g.DrawImage(b,(box[0]-pose.cx+offsetX)*sc,(box[1]-pose.cy+offsetY)*sc,box[2]*sc,box[3]*sc);
        g.Restore(saved);
    }
    void DrawPet(Graphics g){
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.CompositingQuality=CompositingQuality.HighSpeed;
        var cfg=role.config;
        int face=Face();
        Pose body,head;
        Poses(out body,out head);
        if(cfg.Mode=="layers"){
            var state=g.Save();
            g.SetClip(new RectangleF(LeftEdge,TopEdge,W,303));
            Layer(g,6,body);
            g.Restore(state);
        }else {
            DrawHead(g,face,head);
            body=head;
        }
        Foreground(g);
        if(cfg.Hands){
            DrawHand(g,near,body.Shoulder(cfg.LeftShoulder));
            DrawHand(g,far,body.Shoulder(cfg.RightShoulder));
        }
        if(cfg.Mode=="layers")DrawHead(g,face,head);
        lastFace=face;
    }
    void DrawHead(Graphics g,int face,Pose head){
        var config=role.config;
        var images=role.images;
        if(face==1&&role.originalEyes!=null&&role.originalEyes.Look(images[1],eyeX.x,eyeY.x)&&role.cache[1]!=null){
            role.cache[1].Dispose();role.cache[1]=null;
        }
        Layer(g,face,head);
        if(face!=1)return;
        if(images[2]!=null)Layer(g,2,head,eyeX.x*config.PupilTravel[0],eyeY.x*config.PupilTravel[1]);
        if(images[3]!=null)Layer(g,3,head);
    }
}
