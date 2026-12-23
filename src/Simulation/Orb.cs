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
using static SnowPhysics;
using static DrawingTools;

    internal class Orb {
        public int spatial;
        public bool visitor;
        public int route;
        public Flight shot;
        public B.Body body; public B.Fixture fixture;public double fitted,shock;public Shelf support;
        public double x,y,r,v,u,age,angle,free,press,spin,loose;
        public double tangentX=1,tangentY,wallIn,load;
        public Orb joining;
        public double blend,joinX,joinY,oldR;
        public readonly double seed=++serial*2.39996;
        public Shelf bed,castFrom;
        public double Mass {get{return Volume(r)+loose;}}
    }
