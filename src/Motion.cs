using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using Windows.Devices.Sensors;
using C=System.Windows.Controls;

// Gravity is in units of the configured acceleration. A jolt is a signed,
// one-shot change of velocity shared by the planar and volumetric solvers.
internal struct MotionFrame {
    public double side,down,jolt;
    public static MotionFrame Level {get{return new MotionFrame{down=1};}}
    public void Apply(ref Volume3.Frame f){
        f.side=(float)(side*f.gravity);
        f.gravity*=(float)down;
        f.jolt=(float)jolt;
    }
}

internal sealed class MotionFilter {
    bool ready;
    double x,y,z,zero,previous,cooldown,quiet;
    int direction=1;
    public double Side {get;private set;}
    public double Impulse {get;private set;}
    public void Centre(){
        zero=x;Side=Impulse=0;quiet=previous+.32;
    }
    public void Sample(double ax,double ay,double az,double now,double gain){
        double norm=ax*ax+ay*ay+az*az;
        if(!(norm>=0&&norm<144)||now<previous)return;
        if(!ready||now-previous>.65){
            x=ax;y=ay;z=az;previous=now;ready=true;Centre();return;
        }
        double dt=now-previous;
        if(dt<.001)return;
        previous=now;
        double dx=ax-x,dy=ay-y,dz=az-z;
        double peak=Math.Sqrt(dx*dx+dy*dy+dz*dz);
        // Low frequencies represent tilt. Brief changes on any axis
        // shake the bed without leaving a permanent tilt behind.
        double k=(1-Math.Exp(-dt/.16))*Math.Min(1,.42/Math.Max(.001,peak));
        x+=dx*k;y+=dy*k;z+=dz*k;
        double tilt=x-zero;
        Side=Math.Sign(tilt)*Math.Min(.8,Math.Max(0,Math.Abs(tilt)-.035)*gain);
        if(now>=quiet&&now>=cooldown&&peak*gain>.46){
            direction=Math.Abs(dx)>.17?Math.Sign(dx):-direction;
            Impulse=direction*Math.Min(1.55,.47+.68*(peak*gain-.46));
            cooldown=now+.36;
        }
    }
    public double Take(){double n=Impulse;Impulse=0;return n;}
}

// The worker is created only on opt-in. No readings leave this process.
// Keep WinRT discovery and driver latency off the composition thread.
internal sealed class MotionInput {
    readonly object guard=new object();
    readonly MotionFilter filter=new MotionFilter();
    readonly Stopwatch clock=Stopwatch.StartNew();
    double gain=1,lastReading=-10,pending,manual;
    int generation,sign=-1;
    string status="體感重力已關閉";
    bool running;
    readonly bool hardware;
    public MotionInput(bool useHardware=true){hardware=useHardware;}
    public string Status{get{lock(guard)return status;}}
    public double Degrees{get{return manual;}}
    public void Tilt(double angle){manual=running?Math.Max(-45,Math.Min(45,angle)):0;}
    public void Shake(){if(running){sign=-sign;pending=sign*Math.Min(1.55,gain);}}
    public void Centre(){lock(guard){manual=pending=0;filter.Centre();}}
    public void Enable(bool request,double sensitivity){
        lock(guard){
            gain=sensitivity;
            if(request==running)return;
            running=request;
            int token=++generation;
            manual=pending=0;lastReading=-10;filter.Centre();
            status=request?"正在檢查加速度計…":"體感重力已關閉";
            if(request&&!hardware)status="未偵測到加速度計，可用下方手動控制";
            if(request&&hardware)new Thread(new ThreadStart(delegate{Read(token);})){IsBackground=true,Name="Snowfall tilt"}.Start();
        }
    }
    void Read(int token){
        Accelerometer sensor=null;
        try{
            sensor=Accelerometer.GetDefault();
            if(sensor==null){
                lock(guard)if(token==generation)status="未偵測到加速度計，可用下方手動控制";
                return;
            }
            uint interval=Math.Max(16u,sensor.MinimumReportInterval);
            sensor.ReportInterval=interval;
            long stamp=0;
            while(true){
                lock(guard)if(token!=generation)return;
                var reading=sensor.GetCurrentReading();
                lock(guard){
                    if(token!=generation)return;
                    double now=clock.Elapsed.TotalSeconds;
                    if(reading!=null&&reading.Timestamp.Ticks!=stamp){
                        stamp=reading.Timestamp.Ticks;
                        double x=reading.AccelerationX,y=reading.AccelerationY;
                        filter.Sample(x,y,reading.AccelerationZ,now,gain);
                        lastReading=now;status="加速度計已連接，可輕輕傾斜或按回正校準";
                    }else if(now-lastReading>.7)status="暫時沒有感測讀數，可用下方手動控制";
                }
                Thread.Sleep((int)Math.Min(100u,interval));
            }
        }catch(Exception){
            lock(guard)if(token==generation)status="無法讀取加速度計，可用下方手動控制";
        }finally{
            if(sensor!=null)try{
                bool release;
                lock(guard)release=!running||token==generation;
                if(release)sensor.ReportInterval=0;
            }catch(Exception){}
        }
    }
    public MotionFrame ReadFrame(){
        lock(guard){
            if(!running)return MotionFrame.Level;
            bool fresh=clock.Elapsed.TotalSeconds-lastReading<=.65;
            double angle=manual*Math.PI/180;
            if(fresh)angle+=Math.Asin(filter.Side);
            angle=Math.Max(-1,Math.Min(1,angle));
            double kick=filter.Take();
            if(pending!=0||!fresh)kick=pending;
            pending=0;
            return new MotionFrame{side=Math.Sin(angle),down=Math.Cos(angle),jolt=kick};
        }
    }
}

partial class Drift {
    MotionFrame motion=MotionFrame.Level;
    internal void Motion(MotionFrame frame){
        if(!options.Is("motion"))frame=MotionFrame.Level;
        motion=frame;
        world.Gravity=Vec(Gravity*gravityScale*motion.side,Gravity*gravityScale*motion.down);
        if(InVolume||motion.jolt==0)return;
        double jolt=motion.jolt,k=Math.Abs(jolt);
        foreach(var q in balls){
            if(q==held||!Shown(q))continue;
            Fit(q);q.body.Awake=true;
            q.body.ApplyLinearImpulse(Vec(q.body.Mass*155*jolt,-q.body.Mass*228*k));
            q.bed=q.support=null;q.free=0;
        }
        swept=null;strokeTime=0;recent=0;
        ShakeBank(floor,jolt);
        if(visible)ShakeBank(rim,jolt);
        foreach(var shelf in edges)ShakeBank(shelf,jolt);
        if(allowWater&&generated>0){
            for(int i=1;i<NWater;i++)if(pond[i-1]+pond[i]>0)velocity[i]+=jolt*185;
            foreach(var d in drops){d.vx+=jolt*125;d.vy-=k*126;}
        }
    }
    void ShakeBank(Shelf shelf,double jolt,double fling=0){
        const int limit=245;
        if(shelf==null||shelf.w<=0||fragments.Count>=limit)return;
        int width=(int)Limit(320*23/shelf.w,5,48);
        double unit=shelf.w*24/320;
        for(int a=0;a<=320&&fragments.Count<limit;a+=width){
            double amount=0,center=0,top=0;
            double share=Math.Min(.78,Math.Abs(jolt)*(.17+.31*random.NextDouble()));
            if(fling!=0)share=Math.Min(.95,(.17+Math.Abs(fling)/840)*(.63+.52*random.NextDouble()));
            for(int i=a;i<=320&&i<a+width;i++){
                double x=shelf.x+i*shelf.w/320;
                if(shelf.snow[i]<.1||!shelf.Open(x))continue;
                double take=shelf.snow[i]*share;
                amount+=take;center+=x*take;top+=(shelf.y-shelf.snow[i])*take;
                shelf.snow[i]-=take;
            }
            if(amount<=0)continue;
            Shed(center/amount,top/amount,amount*unit,jolt*(82+random.NextDouble()*137));
            var piece=fragments[fragments.Count-1];
            piece.u=-Math.Abs(jolt)*(112+random.NextDouble()*200);
            if(fling!=0){
                piece.castFrom=shelf;
                piece.v=fling*(.68+.55*random.NextDouble());
                piece.u=-(45+.31*Math.Abs(fling))*(.68+.77*random.NextDouble());
            }
        }
    }
}

sealed partial class WeatherDesk {
    MotionInput tiltInput;
    bool tiltPaused;
    C.Grid manualTilt;
    C.TextBlock tiltStatus,angleValue;
    C.Slider tiltSlider;
    void AddMotionControls(){
        var body=new C.StackPanel();
        tiltStatus=Text("",12,"#9FD1DE",false);body.Children.Add(tiltStatus);
        manualTilt=new C.Grid{Margin=new Thickness(0,8,0,0)};
        manualTilt.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new GridLength(69)});
        manualTilt.ColumnDefinitions.Add(new C.ColumnDefinition());
        manualTilt.ColumnDefinitions.Add(new C.ColumnDefinition{Width=new GridLength(65)});
        manualTilt.ColumnDefinitions.Add(new C.ColumnDefinition{Width=GridLength.Auto});
        manualTilt.Children.Add(Text("左右傾斜",13,"#E0EFFB",true));
        tiltSlider=new C.Slider{Minimum=-45,Maximum=45,Value=tiltInput.Degrees,IsSnapToTickEnabled=true,
            TickFrequency=1,SmallChange=1,LargeChange=5,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center};
        NameControl(tiltSlider,"左右傾斜","向左時雪球會往左滾，向右時會往右滾。按回正可恢復水平");
        var mid=new C.Border{Width=1,Height=24,Background=Ink("#89B9CD"),IsHitTestVisible=false};
        C.Grid.SetColumn(mid,1);manualTilt.Children.Add(mid);
        C.Grid.SetColumn(tiltSlider,1);manualTilt.Children.Add(tiltSlider);
        angleValue=Text("",13,"#8AE3DA",true);angleValue.HorizontalAlignment=HorizontalAlignment.Center;
        C.Grid.SetColumn(angleValue,2);manualTilt.Children.Add(angleValue);
        var buttons=Row();
        var level=Button("回正");level.Padding=new Thickness(11,5,11,5);
        level.ToolTip="將手動角度歸零，並把目前機身姿勢設為水平";
        level.Click+=delegate{tiltInput.Centre();tiltSlider.Value=0;};
        var shake=Button("搖一下");shake.Background=Ink("#16565D");
        shake.Margin=new Thickness(6,0,0,0);shake.Click+=delegate{tiltInput.Shake();};
        buttons.Children.Add(level);buttons.Children.Add(shake);C.Grid.SetColumn(buttons,3);manualTilt.Children.Add(buttons);
        tiltSlider.ValueChanged+=delegate{tiltInput.Tilt(tiltSlider.Value);UpdateAngle();};
        body.Children.Add(manualTilt);
        rows.Children.Add(new C.Border{CornerRadius=new CornerRadius(9),Background=Ink("#172D43"),Child=body,
            Padding=new Thickness(14,11,13,12),Margin=new Thickness(0,2,4,9)});
        UpdateAngle();
    }
    void UpdateAngle(){
        double d=tiltSlider.Value;
        angleValue.Text=d==0?"水平":(d<0?"左 ":"右 ")+Math.Abs(d)+"°";
    }
    internal void MotionStatus(){
        if(page!=3||manualTilt==null)return;
        bool enabled=model.Is("motion");
        bool usable=enabled&&!tiltPaused;
        string status=tiltPaused?"雪景已暫停，繼續後可使用重力控制":
            enabled?tiltInput.Status:"開啟體感重力後，可手動傾斜或搖動雪景";
        if(tiltStatus.Text!=status)tiltStatus.Text=status;
        if(manualTilt.IsEnabled!=usable)EnabledStyle(manualTilt,usable);
        if(!usable&&tiltSlider.Value!=0)tiltSlider.Value=0;
        C.Grid sensitivity;
        if(weatherRows.TryGetValue("sensitivity",out sensitivity)&&sensitivity.IsEnabled!=enabled)
            EnabledStyle(sensitivity,enabled);
    }
}
