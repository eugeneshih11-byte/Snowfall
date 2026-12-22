using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using F=System.Windows.Forms;

// Sample the actual window rectangle in desktop DIPs. Mouse motion alone
// (including pushing a ball) cannot produce a kick.
sealed class WindowFlick {
    [StructLayout(LayoutKind.Sequential)]
    struct Gui {
        public int cb,flags;
        public IntPtr active,focus,capture,menu,move,caret;
        public int left,top,right,bottom;
    }
    [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint tid,ref Gui info);
    internal static IntPtr Dragged(){
        if((F.Control.MouseButtons&F.MouseButtons.Left)==0)return IntPtr.Zero;
        var info=new Gui{cb=Marshal.SizeOf(typeof(Gui))};
        if(GetGUIThreadInfo(0,ref info)&&info.move!=IntPtr.Zero)return info.move;
        // Frameless windows sometimes implement their own drag loop.
        return Composer.GetForegroundWindow();
    }
    IntPtr owner;
    Rect last;
    double when,origin,start,peak,turned,finalSpeed,fired;
    int direction;
    internal void Clear(){owner=IntPtr.Zero;}
    void Begin(IntPtr id,Rect b,double now){
        owner=id;last=b;when=start=turned=now;origin=peak=b.X;direction=0;finalSpeed=0;fired=now-1;
    }
    internal double Sample(IntPtr id,Rect b,double now){
        double dt=now-when,dx=b.X-last.X,dy=b.Y-last.Y;
        if(id==IntPtr.Zero||owner!=id||dt<=0||dt>.18||
           Math.Abs(b.Width-last.Width)>1||Math.Abs(b.Height-last.Height)>1||
           Math.Abs(dx)>Math.Min(350,40+5500*dt)||Math.Abs(dy)>Math.Max(8,.72*Math.Abs(dx))){
            Begin(id,b,now);return 0;
        }
        last=b;when=now;
        if(now-turned>.145){Begin(id,b,now);return 0;}
        if(direction==0){
            if(Math.Abs(b.X-origin)<3){start=now;turned=now;return 0;}
            direction=Math.Sign(b.X-origin);
        }
        double advance=(b.X-peak)*direction;
        if(advance>=0){
            if(advance>0){
                if(now-start>.32){origin=peak;start=turned;}
                double speed=advance/Math.Max(.012,now-turned);
                finalSpeed=finalSpeed==0?speed:.58*speed+.42*finalSpeed;
                peak=b.X;turned=now;
            }
            return 0;
        }
        // Hysteresis at the turning point filters hand tremor. The released
        // mass retains momentum in the direction of the preceding stroke.
        if(advance> -9)return 0;
        double length=Math.Abs(peak-origin),duration=turned-start;
        double incoming=Math.Min(finalSpeed,length/Math.Max(.016,duration)*1.35);
        double reverse=-advance/Math.Max(.012,now-turned);
        int sign=direction;
        direction=-direction;origin=peak;start=turned;peak=b.X;turned=now;finalSpeed=reverse;
        if(length<24||duration>.32||incoming<175||reverse<130||now-fired<.085)return 0;
        fired=now;
        return sign*Math.Min(855,62+(.32*incoming+.17*reverse)*Math.Min(1,.58+length/190));
    }
}

partial class Drift {
    readonly WindowFlick flick=new WindowFlick();
    Shelf flung;
    double flungSpeed;
    void FlingWindow(Shelf shelf,double speed){
        if(InVolume){flung=shelf;flungSpeed=speed;return;}
        foreach(var q in balls)if(q!=held&&q.bed==shelf&&shelf.Open(q.x)){
            Fit(q);
            if(q==swept)swept=null;
            if(q==driven)driven=null;
            q.bed=q.support=null;q.free=0;q.castFrom=shelf;
            double dv=speed*.88,up=52+Math.Abs(speed)*.30;
            var body=q.body;
            body.ApplyLinearImpulse(Vec(body.Mass*dv,-body.Mass*up),body.Position+Vec(0,q.r*.14));
        }
        ShakeBank(shelf,Math.Sign(speed),speed);
    }
    static void VerifyFling(){
        Func<double,double,double> sweep=delegate(double length,double dt){
            double hit=0;var f=new WindowFlick();
            int i=0;
            foreach(double k in new double[]{0,.5,1,.5,0}){
                hit+=f.Sample((IntPtr)7,new Rect(100+length*k,115,580,200),dt*i++);
            }
            return hit;
        };
        if(sweep(8,.02)!=0||sweep(36,.14)!=0||sweep(45,.06)<100||sweep(97,.04)<=sweep(45,.06)||sweep(-95,.05)>=0)
            throw new Exception("window shake threshold");
        for(int sign=-1;sign<=1;sign+=2){
            var d=new Drift(1200,630);d.options.Set("settle",0);d.options.Set("auto",0);d.Configure();
            var pane=new Pane{id=(IntPtr)51,bounds=new Rect(220,170,760,82)};
            var list=new List<Pane>{pane,new Pane{id=(IntPtr)57,bounds=new Rect(10,375,1170,88)}};
            d.Windows(list,pane.id,1);
            Shelf upper=d.windows[pane.id],lower=d.windows[(IntPtr)57];
            for(int i=90;i<230;i++){upper.snow[i]=10;lower.snow[i]=4;}
            var q=new Orb{x=540,y=145,r=15,bed=upper};
            var h=new Orb{x=650,y=145,r=15,bed=upper};
            var other=new Orb{x=365,y=355,r=16,bed=lower};
            d.balls.Add(q);d.balls.Add(h);d.held=h;d.balls.Add(other);
            double before=upper.Total()+lower.Total(),saved=lower.Total();
            int n=0;
            foreach(double x in new double[]{25,50,32}){
                pane.bounds=new Rect(220+sign*x,170,760,82);
                d.Windows(list,pane.id,1+.045*(++n));
            }
            if(d.fragments.Count<5||q.bed!=null||q.castFrom!=upper||q.body.LinearVelocity.X*sign*Scale<145||
                other.bed!=lower||h.bed!=upper||lower.Total()!=saved)throw new Exception("fling scope");
            double after=upper.Total()+lower.Total();
            foreach(var p in d.fragments)after+=p.volume;
            if(Math.Abs(before-after)>.005)throw new Exception("fling mass");
            d.held=null;d.balls.Remove(h);d.balls.Remove(other);
            d.shatter=5;
            bool landed=false;
            for(int j=0;j<100;j++){
                d.Step(.012,-999,-999);
                if(q.bed==upper)throw new Exception("fling stuck");
                if(q.bed==lower){landed=true;break;}
            }
            if(!landed)throw new Exception("fling missed lower ledge "+q.x+","+q.y);
        }
        Console.WriteLine("PASS window shake: two directions, speed, jitter, held ball, local mass and lower ledge");
    }
}
