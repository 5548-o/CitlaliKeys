using System;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class Studio {
    // The sleeve and bracelet are cut at their own seams on arm.png.
    static Bitmap Cut(Bitmap arm,int top,int height,params Point[] outline){
        var part=new Bitmap(256,height);
        using(var g=Graphics.FromImage(part))
        using(var path=new GraphicsPath()){
            g.TranslateTransform(0,-top);
            path.AddPolygon(outline);g.SetClip(path);g.DrawImageUnscaled(arm,0,0);
        }
        return part;
    }
    static void PrepareArms(Bitmap arm,out Bitmap sleeve,out Bitmap cuff){
        sleeve=Cut(arm,0,228,new Point(0,0),new Point(256,0),new Point(256,228),
            new Point(175,209),new Point(160,211),new Point(138,219),new Point(110,218),
            new Point(93,211),new Point(79,223),new Point(0,228));
        cuff=Cut(arm,315,141,new Point(0,315),new Point(76,315),new Point(76,344),
            new Point(96,335),new Point(128,330),new Point(156,335),new Point(176,344),
            new Point(176,315),new Point(256,315),new Point(256,441),new Point(175,441),
            new Point(170,439),new Point(158,426),new Point(143,424),new Point(128,426),
            new Point(108,424),new Point(93,427),new Point(81,439),new Point(76,441),new Point(0,441));
    }
    static PointF Shift(PointF p,PointF n,float a){return new PointF(p.X+n.X*a,p.Y+n.Y*a);}
    static PointF Unit(float x,float y){
        float len=Math.Max(.01f,(float)Math.Sqrt(x*x+y*y));
        return new PointF(x/len,y/len);
    }
    static PointF Normal(PointF tangent){return new PointF(-tangent.Y,tangent.X);}
    // Two tapered segments share a tangent at the elbow. The shoulder follows
    // the torso and the palm stays anchored to its key or mouse button.
    static GraphicsPath Contour(PointF a,PointF e,PointF b,PointF upper,PointF lower,float l1,float l2){
        var t=Unit(upper.X+lower.X,upper.Y+lower.Y);
        var n=Normal(upper);var m=Normal(t);var r=Normal(lower);
        var p=new GraphicsPath();
        PointF a1=Shift(a,n,12.1f),e1=Shift(e,m,10.1f),b1=Shift(b,r,8.4f);
        PointF a2=Shift(a,n,-12.1f),e2=Shift(e,m,-10.1f),b2=Shift(b,r,-8.4f);
        float bend=Math.Min(8,Math.Min(l1,l2)*.22f);
        p.AddBezier(a1,Shift(a1,upper,l1*.53f),Shift(e1,t,-bend),e1);
        p.AddBezier(e1,Shift(e1,t,bend),Shift(Shift(b1,lower,-l2*.54f),r,4f),b1);
        p.AddBezier(b1,Shift(b1,lower,11.7f),Shift(b2,lower,11.7f),b2);
        p.AddBezier(b2,Shift(Shift(b2,lower,-l2*.54f),r,-4f),Shift(e2,t,bend),e2);
        p.AddBezier(e2,Shift(e2,t,-bend),Shift(a2,upper,l1*.53f),a2);
        p.AddBezier(a2,Shift(a2,upper,-16),Shift(a1,upper,-16),a1);
        p.CloseFigure();return p;
    }
    float ArmTo(Graphics g,PointF sleeve,float wx,float wy,Hand hand,float grip){
        int side=hand.side;
        var shoulder=new PointF(sleeve.X,sleeve.Y+5);
        var wrist=new PointF(wx,wy);
        float dx=wx-shoulder.X,dy=wy-shoulder.Y;
        float dist=Math.Max(1,(float)Math.Sqrt(dx*dx+dy*dy));
        // The elbow hangs close to the ribs at rest. Let the wrist lead a
        // lateral sweep, then unfold both bones together on a long reach.
        float reachRatio=ease((dist-57)/86);
        float cross=ease((side*dx-8)/58);
        float bend=14-4*reachRatio+cross*2;
        float sweep=hand.x.v*(1-grip);
        if(hand==near)sweep+=padX.v*grip+(MouseCX-hand.x.x)*reach.v;
        float lag=reduced?0:limit(sweep*.004f,-3.5f,3.5f);
        float ex=shoulder.X+dx*(.46f-.06f*cross)-side*bend*dy/dist-lag;
        float ey=shoulder.Y+dy*.52f+side*bend*dx/dist*.62f+hand.lift.x*.28f;
        var elbow=new PointF(ex,ey);
        var upper=Unit(ex-shoulder.X,ey-shoulder.Y);var lower=Unit(wx-ex,wy-ey);
        float l1=(ex-shoulder.X)*upper.X+(ey-shoulder.Y)*upper.Y;
        float l2=(wx-ex)*lower.X+(wy-ey)*lower.Y;
        using(var path=Contour(shoulder,elbow,wrist,upper,lower,l1,l2))
        using(var skin=new LinearGradientBrush(shoulder,dist>1?wrist:new PointF(wx,wy+2),C(role.shade),C(role.light))){
            // Keep the cast shadow under the ruffle even when the arm extends.
            float shadow=limit(26/dist,.12f,.40f);
            skin.InterpolationColors=new ColorBlend{Positions=new[]{0f,shadow,shadow+.09f,.56f,.75f,1f},
                Colors=new[]{C(role.shade),C(role.shade),C(Tint(role.light,role.shade,.14f)),
                    C(Tint(role.light,role.shade,.42f)),C(role.light),C(Tint(role.shade,role.light,.28f))}};
            g.FillPath(skin,path);
            var saved=g.Save();g.SetClip(path,CombineMode.Intersect);
            using(var shade=new Pen(Color.FromArgb(110,C(role.shade)),5.6f)){
                g.TranslateTransform(-1.9f,-1.8f);g.DrawPath(shade,path);
            }
            g.Restore(saved);
            using(var outline=new Pen(C(role.outline),1.23f)){
                outline.LineJoin=LineJoin.Round;g.DrawPath(outline,path);
            }
        }
        var state=g.Save();g.TranslateTransform(sleeve.X,sleeve.Y);
        float angle=(float)(Math.Atan2(-upper.X,upper.Y)*180/Math.PI);
        g.RotateTransform(limit(angle*.64f,-38,38)*role.config.SleeveTurn);
        g.ScaleTransform(side,1);
        if(role.images[7]!=null)g.DrawImage(role.images[7],-33,-15,66,58);
        g.Restore(state);
        return (float)(Math.Atan2(-lower.X,lower.Y)*180/Math.PI);
    }
    // Local origin is the wrist. Fingers are ordered from little finger to index.
    void Fingers(Graphics g,Hand h,float grip,float wristTurn){
        float[] end=new float[4];
        float press=0;
        for(int i=0;i<4;i++)press=Math.Max(press,h.finger[i].x);
        float curl=(1-grip)*(reduced?0:press*2.15f+h.lift.x*.40f+grip*9);
        for(int i=0;i<4;i++){
            float push=i==3?Math.Max(switches[0].x,switches[2].x):i==2?switches[1].x:0;
            push*=ease((grip-.68f)/.30f);
            float flex=h.finger[i].x;
            end[i]=30-Shorter(i)+(1-grip)*flex*5-curl*(1-ease(flex/.72f))
                +grip*(i<2?-5:1+push*4);
        }
        float middle=grip*switches[2].x;
        float[] edges={-14.4f-grip*5,-7.2f-grip*6-middle,-grip*7-middle*2,
            7.2f-grip*4-middle*5,14.4f-grip-middle*6};
        using(var path=new GraphicsPath()){
            path.AddBezier(-9,-3,-11,4,-16-grip*2,8,edges[0],end[0]-4);
            for(int i=0;i<4;i++){
                float y=end[i],x=edges[i],r=edges[i+1],mid=(x+r)*.5f;
                path.AddBezier(x,y-4,x,y-1,x+1,y,mid,y);
                path.AddBezier(mid,y,r-1,y,r,y-1.2f,r,y-4);
                if(i<3)path.AddLine(r,y-4,r,end[i+1]-4);
            }
            float web=14-middle*2;
            float thumb=18+grip*3-curl*.3f;
            path.AddBezier(edges[4],end[3]-4,edges[4]+.3f,19,web,18,web,15);
            path.AddBezier(web,15,thumb-1,24,thumb+5,19,thumb+1,13);
            path.AddBezier(thumb+1,13,thumb-2,7,11,5,9,-3);
            path.CloseFigure();
            using(var shade=new SolidBrush(Color.FromArgb(51,77,35,84))){
                var shadow=g.Save();g.TranslateTransform(1,2.1f);g.FillPath(shade,path);g.Restore(shadow);
            }
            using(var skin=new LinearGradientBrush(new RectangleF(-24,-6,48,44),C(role.shade),C(role.light),90f)){
                skin.InterpolationColors=new ColorBlend{Positions=new[]{0f,.23f,.46f,.66f,.89f,1f},
                    Colors=new[]{C(role.shade),C(role.shade),C(role.light),C(Tint(role.light,role.shade,.15f)),C(role.shade),C(role.shade)}};
                g.FillPath(skin,path);
            }
            using(var pen=new Pen(C(role.outline),1.13f)){pen.LineJoin=LineJoin.Round;g.DrawPath(pen,path);}
            using(var line=new Pen(C(Tint(role.outline,role.shade,.58f)),.94f)){
                line.StartCap=line.EndCap=LineCap.Round;
                for(int i=1;i<4;i++){
                    float x=edges[i],y=Math.Min(end[i-1],end[i])-4;
                    g.DrawBezier(line,x,y+.4f,x,y-2,x*.97f,y-5,x*.86f-1,y-7);
                }
                g.DrawBezier(line,web,15,web-.5f,14,web-1,13,web-2.5f,12.6f);
            }
        }
        if(role.images[8]!=null){
            var saved=g.Save();
            // Keep the bracelet aligned between palm and forearm.
            g.RotateTransform(h.side*wristTurn);
            g.DrawImage(role.images[8],-30,-16.5f,60,33);
            g.Restore(saved);
        }
    }
    void DrawHand(Graphics g,Hand h,PointF shoulder){
        float r=h==near?reach.x:0,arc=4*r*(1-r);
        float baseAngle=h.angle.x+(MouseAngle+6-h.angle.x)*r;
        float angle=baseAngle;
        float wx=h.x.x,wy=h.y.x-h.lift.x;
        // A distant key brings the palm around toward the forearm. Rotate
        // around the pressing fingertip, so the contact point stays put.
        float dx=wx-shoulder.X;
        float extension=ease((Math.Abs(dx)-24)/54)*(1-r);
        if(!reduced && extension>0){
            float line=(float)(Math.Atan2(-dx,Math.Max(30,wy-30-shoulder.Y))*180/Math.PI);
            float turn=limit((line-baseAngle)*(h.side*dx>0?.48f:.25f),-16,16);
            angle+=turn*extension;
        }
        float radians=angle*(float)Math.PI/180;
        float sin=(float)Math.Sin(radians),cos=(float)Math.Cos(radians);
        if(angle!=baseAngle){
            float lateral=0,depth=0,total=0;
            for(int i=0;i<4;i++){
                float flex=h.finger[i].x;
                float weight=ease((flex-.20f)/.50f);
                lateral+=weight*h.side*Offset(i);
                depth+=weight*(5*flex-Shorter(i));
                total+=weight;
            }
            float origin=baseAngle*(float)Math.PI/180;
            float dc=((float)Math.Cos(origin)-cos)/Math.Max(1,total);
            float ds=((float)Math.Sin(origin)-sin)/Math.Max(1,total);
            wx+=lateral*dc-depth*ds;
            wy+=lateral*ds+depth*dc;
        }
        wx+=30*sin;wy-=30*cos;
        wx+=(MouseCX+16*sin-wx)*r;
        wy+=(MouseCY-16*cos-wy)*r-14*arc;
        float forearmAngle=ArmTo(g,shoulder,wx,wy,h,r);
        var s=g.Save();
        g.TranslateTransform(wx,wy);g.RotateTransform(angle);g.ScaleTransform(h.side,1);
        Fingers(g,h,r,limit((forearmAngle-angle)*.46f,-21,21));
        g.Restore(s);
    }
}

