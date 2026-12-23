using System;
using B=nkast.Aether.Physics2D.Dynamics;
using Common=nkast.Aether.Physics2D.Common;
using Contacts=nkast.Aether.Physics2D.Dynamics.Contacts;
using Joints=nkast.Aether.Physics2D.Dynamics.Joints;
using V=nkast.Aether.Physics2D.Common.Vector2;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using C=System.Windows.Controls;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using F=System.Windows.Forms;
using D=System.Drawing;

using System.Collections.Generic;
using A=System.Windows.Automation;

partial class Drift {
    static void TestWater(){
        foreach(int fps in new[]{24,60,120}){
            var scene=new Drift(1280,672){Automatic=false,OutletHeight=fps==60?48:0};
            scene.Track(new Rect(106,304,942,112));
            scene.Windows(new List<Pane>{new Pane{id=(IntPtr)29,bounds=new Rect(86,465,980,84)}});
            scene.Mature();scene.StartSun();
            var q=new Orb{x=472,y=105,r=24,loose=492};
            scene.balls.Add(q);scene.Grab(q,new Point(q.x,q.y));
            double initial=q.Mass+scene.floor.Total()+scene.edges[0].Total()+scene.rim.Total();
            double peak=0;
            for(int k=0;k<fps*20;k++){
                scene.Step(1.0/fps,-80,-80);
                double remain=scene.floor.Total()+scene.edges[0].Total()+scene.rim.Total();
                if(scene.balls.Contains(q))remain+=q.Mass;
                double moving=scene.InTransit();peak=Math.Max(peak,moving);
                if(Math.Abs(initial-remain-scene.generated)>.001||Math.Abs(scene.generated-moving-scene.west-scene.east)>.001)
                    throw new Exception("water budget "+k+" "+(initial-remain-scene.generated));
            }
            if(scene.caughtDrops<5||scene.dripCount<50||peak<15000||scene.west<initial*.15||scene.east<initial*.15||Math.Abs(scene.west+scene.east-initial)>.01||scene.InTransit()>.01)
                throw new Exception("outlet or pool "+scene.west+" "+scene.east+" "+scene.InTransit());
            Console.WriteLine("PASS runoff {0} fps, {1} drops, {2} landed on lower windows, total {3:F2} left {4:F2} right {5:F2}",
                fps,scene.dripCount,scene.caughtDrops,initial,scene.west,scene.east);
        }
        var off=new Drift(1200,680){Automatic=false};
        off.options.Set("settle",0);off.options.Set("flakes",240);off.Configure();off.StartStorm(225,300);
        for(int n=0;n<500;n++)off.Step(.02,100,10);
        if(off.floor.Total()!=0)throw new Exception("disabled accumulation");
        off.options.Set("gravity",165);off.options.Set("flow",650);off.options.Set("auto",0);
        off.Configure();off.StartSun();
        if(Math.Abs(off.world.Gravity.Y*Scale-Gravity*1.65)>.01||off.flowSpeed!=650||off.Automatic)
            throw new Exception("live change");
        var center=new Drift(1000,500);
        center.MeltOn(center.floor,500,5000);
        center.Flow(.02);
        if(center.east!=0||center.west!=0||center.InTransit()<4999)throw new Exception("premature exit");
        for(int n=0;n<300;n++)center.Flow(.02);
        if(Math.Abs(center.east-2500)>.0001||Math.Abs(center.west-2500)>.0001)throw new Exception("asymmetric");
        Console.WriteLine("PASS accumulation switch, live gravity, independent flow and two outlets");
        string temp=Path.Combine(Environment.CurrentDirectory,"settings-test11.ini");
        try{
            var t=new Tuning();
            foreach(var entry in Tuning.Options)t.Set(entry.key,entry.max);
            if(!t.Save(temp))throw new Exception("settings create");
            var round=Tuning.Read(temp);
            foreach(var entry in Tuning.Options)if(round[entry.key]!=entry.max)throw new Exception(entry.key);
            round.Reset(2);
            if(round["height"]!=120||round["flow"]!=260||!round.Save(temp))throw new Exception("page reset");
            File.AppendAllText(temp,"flow=-9999\nheight=9999\nunknown=20\ncalm=oops\n");
            round=Tuning.Read(temp);
            if(round["flow"]!=70||round["height"]!=120||round["calm"]!=90)throw new Exception("range validation");
            if(!round.Is("volume"))throw new Exception("3D setting lost");
            round.Set("volume",0);
            if(!round.Save(temp)||Tuning.Read(temp).Is("volume"))throw new Exception("2D setting lost");
            Console.WriteLine("PASS {0} settings saved, loaded, reset per page and range checked",Tuning.Options.Length);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void TestWaterPhysics(){
        var sponge=new Drift(960,515){Automatic=false};
        for(int j=0;j<=320;j++)sponge.floor.snow[j]=24;
        for(int j=112;j<=208;j++)sponge.MeltOn(sponge.floor,j*3,92);
        for(int k=0;k<16;k++)sponge.Flow(.016);
        double heldWater=0;
        for(int i=0;i<=320;i++)heldWater+=sponge.soaked[i];
        if(heldWater<sponge.generated*.72||Math.Abs(sponge.generated-sponge.InTransit()-sponge.west-sponge.east)>.0001)
            throw new Exception("porosity "+heldWater);
        Console.WriteLine("PASS pore absorption {0:F1}% after 0.256 s",100*heldWater/sponge.generated);
        foreach(int dir in new[]{-1,1}){
            var basin=new Drift(960,515){Automatic=false,OutletHeight=45};
            for(int j=106;j<=124;j++)basin.floor.snow[j]=basin.floor.snow[320-j]=38;
            for(int j=128;j<=192;j++)basin.MeltOn(basin.floor,j*3,basin.liquidUnit*10);
            for(int k=0;k<80;k++)basin.Flow(.018);
            double contained=0;
            for(int j=115;j<=205;j++)contained+=basin.pond[j];
            if(contained<basin.generated*.91)throw new Exception("leaking dam "+contained/basin.generated);
            for(int j=136;j<=184;j++)
                if(Math.Abs(basin.head[j]-basin.head[160])>1.2||basin.head[j]<7)
                    throw new Exception("water climbing banks");
            for(int j=106;j<=124;j++)basin.floor.snow[dir<0?j:320-j]=2.25;
            for(int k=0;k<320;k++)basin.Flow(.018);
            double near=dir>0?basin.east:basin.west,far=dir>0?basin.west:basin.east;
            if(near<basin.generated*.20||far>near*.10)throw new Exception("overtop "+dir+" "+near+" "+far);
            for(int j=0;j<=320;j++)basin.floor.snow[j]=0;
            for(int k=0;k<490;k++)basin.Flow(.018);
            double remaining=basin.InTransit();
            if(Math.Abs(basin.generated-basin.east-basin.west)>.0001||remaining>.0001)
                throw new Exception("barrier cleared "+remaining);
            Console.WriteLine("PASS blocked {0:F1}%, lower sill {1} spilled {2:F0}, far side {3:F0}, drained after thaw",100*contained/basin.generated,dir,near,far);
        }
        var pool=new Drift(960,515){Automatic=false};
        for(int j=0;j<NWater;j++)pool.MeltOn(pool.floor,j*3,pool.liquidUnit*9);
        var q=new Orb{x=480,y=506,r=8,u=300};
        pool.balls.Add(q);pool.Fit(q);pool.Displace();
        if(pool.excludedDepth[160]<.8||Math.Abs(pool.generated-pool.InTransit())>.001)throw new Exception("immersed volume");
        pool.Evolve(FixedDt);
        if(q.u>=300||pool.velocity[160]>=0||pool.velocity[161]<=0)throw new Exception("water displacement");
        pool.drops.Add(new WaterDrop{x=480,y=499,amount=1600,r=2.2,vy=690});
        pool.generated+=1600;pool.Flow(.02);
        if(pool.splashes<2||pool.drops.Count!=2||Math.Abs(pool.generated-pool.InTransit()-pool.east-pool.west)>.0001)
            throw new Exception("impact");
        Console.WriteLine("PASS immersion drag, displaced liquid, impact ripple, real spray budget");
        foreach(int speed in new[]{70,650}){
            var test=new Drift(1230,680){Automatic=false,OutletHeight=60,flowSpeed=speed,gravityScale=2.3};
            for(int j=0;j<NWater;j++)test.floor.snow[j]=Math.Max(0,20*Math.Cos(j*.14));
            for(int k=0;k<90;k++){
                test.MeltOn(test.floor,k*53%1230,7150);
                test.Flow(k%2==0?.08:.007);
                double remain=test.InTransit();
                if(double.IsNaN(remain)||Math.Abs(remain+test.west+test.east-test.generated)>.0001)throw new Exception("large step");
                for(int j=0;j<NWater;j++)if(test.pond[j]<-1e-8||test.soaked[j]<-1e-8||test.seep[j]<-1e-8)throw new Exception("negative volume");
            }
        }
        Console.WriteLine("PASS runoff at 70/650, high gravity, variable steps and no negative volumes");
    }
}
