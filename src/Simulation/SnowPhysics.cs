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

internal static class SnowPhysics {
    internal static int serial;
    internal const double SunRadius=13;
    // Measure the edge-to-edge distance in screen space. Passing directly
    // below the sun near the taskbar should only cause the normal thaw.
    internal static double DirectHeat(Orb q,SolarPath solar){
        double dx=q.x-solar.position.X,dy=q.y-solar.position.Y;
        double gap=Math.Sqrt(dx*dx+dy*dy)-q.r-SunRadius;
        double exposure=1-Ease(gap/104);
        return exposure*exposure;
    }
    // Aether runs in metres with Y increasing down the desktop. WPF uses DIPs.
    internal const double Scale=45;
    internal const double FixedDt=1.0/180;
    internal static V Vec(double x,double y){return new V((float)(x/Scale),(float)(y/Scale));}
    internal static double Limit(double n,double a,double b){return Math.Max(a,Math.Min(b,n));}
    internal const double Gravity=1420;
    internal const double FourPiThird=4*Math.PI/3;
    internal static double Volume(double r){return FourPiThird*r*r*r;}
    internal static double Radius(double amount){return Math.Pow(amount/FourPiThird,1.0/3);}
    // Fracture energy scales with a cross section, kinetic energy with
    // volume. Calibrate a 20 DIP ball on hard ground to a 120 DIP drop.
    internal static double CriticalSpeed(double r,double depth){
        double height=Limit(2400/Math.Max(r,1),70,180)+.80*Limit(depth,0,64);
        return Math.Sqrt(2*Gravity*height);
    }
    internal static double Ease(double v){v=Limit(v,0,1);return v*v*(3-2*v);}
    internal static double Smooth(Shelf s,int i){
        double sum=0;
        for(int j=-3;j<=3;j++)sum+=s.snow[(int)Limit(i+j,0,320)]*(4-Math.Abs(j));
        return sum/16;
    }
    internal static double Surface(Shelf s,double x,double radius){
        // Interpolate the same smoothed bank used for drawing. Smaller balls
        // sink slightly into powder. Keep at least a thin floor underneath.
        double k=Limit((x-s.x)*320/s.w,0,320);
        int i=(int)k;
        double depth=Smooth(s,i);
        if(i<320)depth+=(Smooth(s,i+1)-depth)*(k-i);
        if(!s.ground){
            double edge=Math.Max(0,Math.Min(x-s.x,s.x+s.w-x));
            double a=Math.Min(1,edge/Math.Max(10,depth*1.5));
            depth*=Math.Sqrt(a*(2-a));
        }
        return s.y-Math.Max(.6,depth-Math.Min(.15*radius,.34*depth));
    }
}
