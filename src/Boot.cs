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

[assembly: System.Reflection.AssemblyVersion("17.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("17.1.0.0")]
[assembly: System.Reflection.AssemblyProduct("Snowfall")]

// The Physics2D library is an embedded, unmodified NuGet binary.
class Boot {
    internal static void ResolveDependencies(){
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
            string name=new System.Reflection.AssemblyName(e.Name).Name;
            if(name!="Aether.Physics2D"&&name!="QRCoder")return null;
            using(var s=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name+".dll"))
            using(var r=new BinaryReader(s))return System.Reflection.Assembly.Load(r.ReadBytes((int)s.Length));
        };
    }
    [STAThread] static void Main(string[] args){
        ResolveDependencies();
        Snow.Main(args);
    }
}
