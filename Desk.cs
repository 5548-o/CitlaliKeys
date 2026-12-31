using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class Studio {
    // Logical coordinates match the supplied skin's fingertip landmarks.
    class Keycap {
        public int id;
        public float x,y,w;
        public string legend;
        public bool down;
        public long glow=-1000,strike=-1000,release=-1000;
    }
    readonly List<Keycap> board=new List<Keycap>();
    void Row(int row, int[] ids, string labels, params float[] widths){
        var text=labels.Split('|');
        if(text.Length!=ids.Length)throw new Exception("Row "+row);
        float x=260f;
        for(int i=0;i<ids.Length;i++){
            float unit=i<widths.Length?widths[i]:1;
            board.Add(new Keycap{id=ids[i],legend=text[i],x=x,y=533+row*10.65f,w=unit*15.1f-1.1f});
            x+=unit*15.1f;
        }
        if(Math.Abs(x-486.5f)>.01)throw new Exception("Key width "+row);
    }
    void LayoutDesk(){
        Row(0,new[]{27,112,113,114,115,116,117,118,119,120,121,122,123,46},"Esc|F1|F2|F3|F4|F5|F6|F7|F8|F9|F10|F11|F12|Del",1.5f,1,1,1,1,1,1,1,1,1,1,1,1,1.5f);
        Row(1,new[]{192,49,50,51,52,53,54,55,56,57,48,189,187,8},"~|1|2|3|4|5|6|7|8|9|0|-|=|Back",1,1,1,1,1,1,1,1,1,1,1,1,1,2);
        Row(2,new[]{9,81,87,69,82,84,89,85,73,79,80,219,221,220},"Tab|Q|W|E|R|T|Y|U|I|O|P|[|]|\\",1.5f,1,1,1,1,1,1,1,1,1,1,1,1,1.5f);
        Row(3,new[]{20,65,83,68,70,71,72,74,75,76,186,222,13},"Caps|A|S|D|F|G|H|J|K|L|;|'|Enter",1.75f,1,1,1,1,1,1,1,1,1,1,1,2.25f);
        Row(4,new[]{160,90,88,67,86,66,78,77,188,190,191,161,38,33},"Shift|Z|X|C|V|B|N|M|,|.|/|Shift|↑|P↑",1.75f,1,1,1,1,1,1,1,1,1,1,1.25f,1,1);
        Row(5,new[]{162,91,164,32,165,163,37,40,39,34},"Ctrl|Win|Alt||Alt|Ctrl|←|↓|→|P↓",1.4f,1.2f,1.2f,5,1.1f,1.1f,1,1,1,1);
    }
    static Color C(int rgb){return Color.FromArgb(255,Color.FromArgb(rgb));}
    static GraphicsPath PathBox(float x,float y,float w,float h,float r){
        var p=new GraphicsPath();
        float d=Math.Min(2*r, Math.Min(w,h));
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    static void Box(Graphics g,float x,float y,float w,float h,float r,int top,int bottom,int line,float lw){
        using(var p=PathBox(x,y,w,h,r))
        using(var b=new LinearGradientBrush(new RectangleF(x,y-.2f,w,h+.4f),C(top),C(bottom),90f)){
            g.FillPath(b,p);
            if(lw>0)using(var pen=new Pen(C(line),lw))g.DrawPath(pen,p);
        }
    }
    static void Star(Graphics g,float x,float y,float r,int color){
        using(var b=new SolidBrush(C(color)))g.FillPolygon(b,new PointF[]{
            new PointF(x,y-r),new PointF(x+r*.27f,y-r*.27f),new PointF(x+r*.85f,y),new PointF(x+r*.27f,y+r*.27f),
            new PointF(x,y+r),new PointF(x-r*.27f,y+r*.27f),new PointF(x-r*.85f,y),new PointF(x-r*.27f,y-r*.27f)});
    }
    static int Tint(int a,int b,float f){
        int r=(int)((a>>16)*(1-f)+(b>>16)*f);
        int g=(int)(((a>>8)&255)*(1-f)+((b>>8)&255)*f);
        int blue=(int)((a&255)*(1-f)+(b&255)*f);
        return (r<<16)|(g<<8)|blue;
    }
    const int Plum=0x513766;
    void Key(Graphics g,Keycap k,bool active,Font large,Font small,StringFormat fmt){
        float travel=active?ease((t-k.strike+9)/34f)*(k.down?1:1-ease((t-k.release)/85f)):0;
        float x=k.x,y=k.y+1.65f*travel;
        bool pink=k.id==27||k.id==13||k.id==32||k.id==8;
        bool mod=k.w>15||k.id>=37&&k.id<=40||k.y<540;
        int top=active?0xfffdd6:pink?0xfff3fb:mod?0xf5edff:0xffffff;
        int bot=active?0xffae52:pink?0xffb2d6:mod?0xc8b2fa:0xf1e5ff;
        if(active&&!k.down){
            float light=clamp((k.glow-t)/85f);
            top=Tint(pink?0xfff3fb:mod?0xf5edff:0xffffff,top,light);
            bot=Tint(pink?0xffb2d6:mod?0xc8b2fa:0xf1e5ff,bot,light);
        }
        if(!active)Box(g,x,y+.8f,k.w,9,2,pink?0xcd74a1:0x9881c9,pink?0xd687b5:0x9878be,Plum,.65f);
        Box(g,x,y,k.w,8.2f,2,top,bot,active?0xff7a4c:0x795789,active?1:.52f);
        if(active)Box(g,x+1,y+7.2f,k.w-2,1.4f,.7f,0xfffaad,0xff804c,0,0);
        if(k.id==32){
            Star(g,x+k.w/2,y+4,3,active?0xffffff:0xae5c95);
            Star(g,x+k.w/2-8,y+4,1.6f,0xffffff);Star(g,x+k.w/2+8,y+4,1.6f,0xffffff);
        }else{
            using(var ink=new SolidBrush(C(active?0x763840:0x664980)))
                g.DrawString(k.legend,k.legend.Length>1?small:large,ink,new RectangleF(x-.5f,y-.4f,k.w+1,8.8f),fmt);
        }
    }
    void Keyboard(Graphics g,bool onlyLit){
        if(!onlyLit){
            Box(g,253,529,240,77,10,0xb999ea,0x9562b8,Plum,2.6f);
            Box(g,253,526,240,75,10,0xfff9ff,0xecc8ff,Plum,2.4f);
            Box(g,257.5f,530.5f,231,67,6,0xb29acd,0x9479b6,0xb295cf,1);
            Box(g,362,602,22,1.7f,1,0xfff8d6,0xffdfaa,0,0);
        }
        using(var large=new Font("Segoe UI",6.6f,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var small=new Font("Segoe UI",5.3f,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var fmt=new StringFormat(StringFormat.GenericTypographic)){
            fmt.LineAlignment=fmt.Alignment=StringAlignment.Center;fmt.FormatFlags|=StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            foreach(var k in board)if(!onlyLit||k.down||k.glow>t)Key(g,k,onlyLit,large,small,fmt);
        }
    }
    void DeskBase(Graphics g){
        Box(g,179,510,76,94,19,0xc898df,0x9063b5,Plum,2.5f);
        Box(g,179,508,76,92,18,0xffdeed,0xe3caff,Plum,2.4f);
        Box(g,183,512,68,84,15,0xe1cafa,0xb49ae6,0xfff0ff,1.6f);
        Star(g,192,572,5,0xfff9ee); Star(g,199,583,2.7f,0xfff3db);
        Star(g,238,584,5,0xfff2fe); Star(g,241,575,2.2f,0xfff2fe);
        Keyboard(g,false);
    }
    void MouseArt(Graphics g){
        int buttons=previousButton;
        for(int i=0;i<3;i++)if(t<litUntil[i])buttons|=1<<i;
        var s=g.Save();g.TranslateTransform(MouseCX,MouseCY);g.RotateTransform(MouseAngle+180);
        Box(g,-21,-23,42,59,20,0x997ac5,0x8a67b2,0,0);
        Box(g,-21,-28,42,60,20,0xfff7ff,buttons==0?0xd28fc0:0xffb350,Plum,2.2f);
        Box(g,-21,-29,42,57,20,0xffffff,0xffddef,Plum,2.1f);
        using(var boundary=PathBox(-20,-28,40,55,19)){
            var save=g.Save();g.SetClip(boundary,CombineMode.Intersect);
            for(int i=0;i<2;i++){
                bool lit=(buttons&(1<<i))!=0;
                Box(g,i==0?-23:0,-34+switches[i].x*1.7f,23,32,5,lit?0xffed90:0xfffaff,lit?0xffac68:0xe5d1ff,0x83578e,1.1f);
            }
            g.Restore(save);
        }
        bool mid=(buttons&4)!=0;
        Box(g,-3.7f,-21+switches[2].x*2,7.4f,15,4,mid?0xfff089:0xe78bc7,mid?0xff9854:0x9168c5,Plum,1.45f);
        Star(g,0,12,7,buttons==0?0xc273b2:0xff9141);Star(g,0,11.7f,4.2f,0xfff7d5);
        if((buttons&1)!=0)Star(g,-12,7,4,0xf08f3d);
        if((buttons&2)!=0)Star(g,12,7,4,0xf08f3d);
        g.Restore(s);
    }
}
