using System;
using System.Drawing;
using System.Windows.Forms;

partial class Studio {
    // Closed-form critically damped motion. All time constants use seconds.
    class Axis {
        public float x,v;
        public Axis(float initial){Reset(initial);}
        public void Reset(float to){x=to;v=0;}
        public bool Follow(float to,float rate,float dt){
            float d=x-to,k=v+rate*d,f=(float)Math.Exp(-rate*dt);
            x=to+(d+k*dt)*f;
            v=(v-rate*k*dt)*f;
            if(Math.Abs(x-to)<.001f && Math.Abs(v)<.04f){Reset(to);return false;}
            return true;
        }
    }
    const float RestY=540.5f;
    class Hand {
        public Axis x,y,angle=new Axis(0),lift=new Axis(0);
        public Axis[] finger={new Axis(0),new Axis(0),new Axis(0),new Axis(0)};
        public Keycap key;
        public float home;
        public int side;
        public Hand(int direction,float center){
            side=direction;home=center;x=new Axis(center);y=new Axis(RestY);
            Reset();
        }
        public void Reset(){
            key=null;x.Reset(home);y.Reset(RestY);angle.Reset(-8*side);lift.Reset(0);
            foreach(var f in finger)f.Reset(0);
        }
    }
    Hand near=new Hand(1,309),far=new Hand(-1,399);
    Axis reach=new Axis(0),padX=new Axis(0),padY=new Axis(0),tilt=new Axis(0);
    Axis eyeX=new Axis(0),eyeY=new Axis(0),headX=new Axis(0),headY=new Axis(0);
    Axis lean=new Axis(0),forward=new Axis(0),beat=new Axis(0);
    Axis shoulderRoll=new Axis(0),balance=new Axis(0),nod=new Axis(0);
    long lastStroke=-10000;
    Axis[] switches={new Axis(0),new Axis(0),new Axis(0)};
    long[] litUntil={-1,-1,-1};
    long lastStep=-1,lastTravel=-10000;
    bool havePoint,gripping;
    Point anchor;
    float targetX,targetY,mouseX,mouseY,glideX,glideY;
    static float limit(float x,float lo,float hi){return Math.Max(lo,Math.Min(hi,x));}
    float MouseCX {get{return 217+padX.x;}}
    float MouseCY {get{return 554+padY.x;}}
    float MouseAngle {get{return 11+tilt.x;}}
    void Locate(Point p,Rectangle desktop){
        // The gaze origin is on the scaled face, even for negative desktop coordinates.
        float sc=Area.Width/(float)W;
        float dx=p.X-pos.X-role.config.EyeCenter[0]*sc;
        float dy=p.Y-pos.Y-role.config.EyeCenter[1]*sc;
        float depth=205*sc;
        float dist=(float)Math.Sqrt(dx*dx+dy*dy+depth*depth);
        targetX=dx/dist;targetY=dy/dist;
        mouseX=21*(clamp((p.X-desktop.Left)/(float)Math.Max(1,desktop.Width-1))-.5f);
        mouseY=22*(clamp((p.Y-desktop.Top)/(float)Math.Max(1,desktop.Height-1))-.5f);
    }
    void Observe(Point p,Rectangle desktop,int buttons){
        Locate(p,desktop);
        if(!havePoint){anchor=prev=p;havePoint=true;}
        if(p!=prev){
            // Let short local strokes show at desktop-pet scale, then settle
            // back to the absolute pad position. Keep the mouse inside the mat.
            glideX=limit(glideX+(p.X-prev.X)*.042f,-4,4);
            glideY=limit(glideY+(p.Y-prev.Y)*.042f,-4,4);
            prev=p;move=t;dirty=true;
            if(Math.Abs(anchor.X-p.X)+Math.Abs(anchor.Y-p.Y)>=5){
                lastTravel=t;anchor=p;gripping=true;
            }
        }
        int rising=buttons&~previousButton;
        if(rising!=0){
            click=t;gripping=true;
            for(int i=0;i<3;i++)if((rising&(1<<i))!=0)litUntil[i]=t+85+(long)((1-reach.x)*95);
        }
        if(buttons!=previousButton)dirty=true;
        previousButton=buttons;
    }
    static bool Modifier(int id){return id==91||id>=160&&id<=165;}
    static int Digit(Keycap k){
        switch(k.id){
            case 65:case 81:case 90:case 49:case 80:case 186:case 191:case 48:return 0;
            case 83:case 87:case 88:case 50:case 79:case 76:case 190:case 57:return 1;
            case 68:case 69:case 67:case 51:case 73:case 75:case 188:case 56:return 2;
        }
        return k.x<282||k.x>445?0:3;
    }
    // Keep a key long enough to show a short tap. A chord favors the newest non-modifier.
    Keycap Pick(Hand h,bool shared){
        Keycap best=null;
        foreach(var k in board){
            if(k.strike<0||(!k.down&&t-k.strike>175))continue;
            if(!shared && (k.x+k.w*.5f<367)!=(h==near))continue;
            if(best==null||(!best.down&&k.down&&Modifier(k.id)==Modifier(best.id))||(Modifier(best.id)&&!Modifier(k.id))||
                (Modifier(k.id)==Modifier(best.id)&&k.down==best.down&&k.strike>best.strike))best=k;
        }
        return best;
    }
    static float Offset(int i){return (i-1.5f)*7.2f;}
    static float Shorter(int i){return i==0?5:i==1?1:i==2?0:1.5f;}
    static float Landing(Hand h,Keycap k){
        float center=k.x+k.w*.5f;
        return center+(k.w>21?limit(h.home-center,-k.w*.28f,k.w*.28f):0);
    }
    bool TypePose(Hand h,Keycap key,float spread,float dt){
        // A first event can arrive at the end of a long idle timer tick.
        if(h.key!=key)dt=Math.Min(dt,.016f);
        h.key=key;
        float x=h.home,y=RestY,angle=-8*h.side;
        int finger=-1;
        if(key!=null){
            finger=Digit(key);
            float center=Landing(h,key)-spread*h.side;
            float lateral=h.side*Offset(finger);
            angle=limit((h.home-center+lateral)*.23f-3*h.side,-24,24);
            double theta=angle*Math.PI/180;
            float depth=4-Shorter(finger);
            x=center-lateral*(float)Math.Cos(theta)+depth*(float)Math.Sin(theta);
            y=key.y+5-lateral*(float)Math.Sin(theta)-depth*(float)Math.Cos(theta);
        }
        float amt=reduced?.27f:1;
        // Arrive quickly, then let the hand relax back to the keyboard at half speed.
        float rate=key!=null?55:24;
        bool active=h.x.Follow(h.home+(x-h.home)*amt,rate,dt);
        active|=h.y.Follow(RestY+(y-RestY)*amt,rate+3,dt);
        active|=h.angle.Follow(angle*amt,key!=null?42:20,dt);
        // Lift on the way across the board. The cap contact is fixed at rest.
        float speed=Math.Abs(h.x.v)+Math.Abs(h.y.v)*.56f;
        active|=h.lift.Follow(reduced?0:Math.Min(6,speed*.007f),70,dt);
        for(int i=0;i<4;i++){
            float force=0;
            if(key!=null){
                long age=t-key.strike;
                float depth=ease((age-16)/30f)*(1-(key.down?.22f:1)*ease((age-106)/44f));
                force=i==finger?depth:Math.Abs(i-finger)==1?.16f*depth:0;
                // Adjacent held keys can share the same palm without moving its target.
                if(i!=finger && !reduced){
                    float tx=x+h.side*Offset(i),ty=y-Shorter(i)+4;
                    foreach(var other in board){
                        if(other==key||!other.down||Math.Abs(other.y+4-ty)>5)continue;
                        if(Math.Abs(other.x+other.w*.5f-tx)<Math.Min(4,other.w*.5f))force=.85f;
                    }
                }
                if(!key.down&&age<180)active=true;
                if(age<160)active=true;
            }
            active|=h.finger[i].Follow(force,force>h.finger[i].x?85:53,dt);
        }
        return active;
    }
    bool Animate(){
        float dt=lastStep<0?.016f:limit((t-lastStep)*.001f,0,.052f);
        lastStep=t;
        foreach(var k in board){
            if(!k.down&&k.strike>=0&&t-k.strike>195&&t>=k.glow)k.strike=k.release=k.glow=-1000;
        }
        float gain=reduced?.44f:1;
        bool active=eyeX.Follow(targetX*gain,42,dt);
        active|=eyeY.Follow(targetY*gain,42,dt);
        // Eyes acquire the pointer first. The head settles later and carries less travel.
        active|=headX.Follow(targetX*gain,13,dt);
        active|=headY.Follow(targetY*gain,14,dt);
        active|=padX.Follow(limit(mouseX+(reduced?0:glideX),-11,11)*gain,46,dt);
        active|=padY.Follow(limit(mouseY+(reduced?0:glideY),-11,11)*gain,46,dt);
        float coast=(float)Math.Exp(-dt*8);
        glideX*=coast;glideY*=coast;
        active|=tilt.Follow(limit(-padX.v*.075f-padX.x*.26f,-8,8),26,dt);
        for(int i=0;i<3;i++){
            float value=(previousButton&(1<<i))!=0||litUntil[i]>t?1:0;
            active|=switches[i].Follow(value,80,dt);
        }
        // Don't drop a drag to type. A brief pause in motion isn't a handoff either.
        long idle=t-Math.Max(click,lastTravel);
        if(previousButton==0&&idle>200){
            bool finishing=far.key!=null&&far.key.x+far.key.w*.5f<367&&
                (t-far.key.strike<190||far.key.down&&far.key.strike==tap);
            if(!finishing&&(tap>Math.Max(click,lastTravel)||idle>2600))gripping=false;
        }
        float reachStep=reach.x==0?Math.Min(.016f,dt):dt;
        active|=reach.Follow(gripping&&!reduced?1:0,t-click<170?40:gripping?28:23,reachStep);
        bool shared=gripping&&!reduced;
        Keycap left=shared?null:Pick(near,false),right=Pick(far,shared);
        // For a widely spaced chord on one half, let the free hand help.
        if(!shared && (left==null)!=(right==null)){
            Keycap first=left??right,extra=null;
            if(first.down)foreach(var k in board){
                if(k==first||!k.down)continue;
                float span=Math.Abs(k.x+k.w*.5f-first.x-first.w*.5f);
                if(span<44)continue;
                if(extra==null||k.strike>extra.strike)extra=k;
            }
            if(extra!=null){
                left=first.x<extra.x?first:extra;right=left==first?extra:first;
            }
        }
        // Diagonal pairs such as Y+H can be closer than the two palms.
        float spread=0;
        if(left!=null&&right!=null){
            float separation=Landing(far,right)-Landing(near,left);
            separation+=Offset(Digit(left))+Offset(Digit(right));
            spread=limit((36-separation)*.5f,0,4.8f);
        }
        active|=TypePose(near,left,spread,dt);
        active|=TypePose(far,right,spread,dt);
        bool posed=!reduced && role.config.Hands && role.config.Mode=="layers";
        float r=reach.x;
        float slide=(near.x.x-near.home)*(1-r)+far.x.x-far.home;
        float leftDepth=(near.y.x-RestY)*(1-r)+(MouseCY+14-RestY)*r;
        float rightDepth=far.y.x-RestY;
        float stretch=Math.Max(0,Math.Max(leftDepth,rightDepth));
        float weight=limit(slide*.12f-r*(11-padX.x*.18f)+headX.x*2.4f,-18,11);
        active|=lean.Follow(posed?weight:0,16,dt);
        active|=forward.Follow(posed?limit(stretch*.103f+r*1.65f,0,6.5f):0,18,dt);
        float roll=weight*.21f+(rightDepth-leftDepth)*.058f;
        active|=shoulderRoll.Follow(posed?limit(roll,-5.5f,5.5f):0,18,dt);
        // A slow counter-rotation lets the head recover independently of the shoulders.
        active|=balance.Follow(shoulderRoll.x,10,dt);
        float impulse=Math.Max(wave(t-lastStroke),wave(t-click)*.8f);
        active|=beat.Follow(reduced?0:impulse,40,dt);
        active|=nod.Follow(beat.x,24,dt);
        if(impulse>0&&!reduced)active=true;
        return active;
    }
    void ResetMotion(){
        havePoint=gripping=false;
        targetX=targetY=mouseX=mouseY=glideX=glideY=0;
        lastStep=-1;lastTravel=lastStroke=-10000;
        near.Reset();far.Reset();
        foreach(var a in new[]{reach,padX,padY,tilt,eyeX,eyeY,headX,headY,lean,forward,beat,shoulderRoll,balance,nod})a.Reset(0);
        for(int i=0;i<3;i++){switches[i].Reset(0);litUntil[i]=-1;}
    }
}

