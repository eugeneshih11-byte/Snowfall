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

internal static class DrawingTools {
    internal static Pen Stroke(Brush b,double width){
        var p=new Pen(b,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        p.Freeze();return p;
    }
    internal static Brush Paint(byte a,byte r,byte g,byte b){var p=new SolidColorBrush(Color.FromArgb(a,r,g,b));p.Freeze();return p;}
}
