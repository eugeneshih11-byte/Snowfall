using System;
using System.IO;

[assembly: System.Reflection.AssemblyVersion("18.2.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("18.2.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion(Boot.DisplayVersion)]
[assembly: System.Reflection.AssemblyProduct("Snowfall")]

// The Physics2D library is an embedded, unmodified NuGet binary.
class Boot
{
    internal const string DisplayVersion = "18.2.0-rc10";

    internal static void ResolveDependencies()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string name = new System.Reflection.AssemblyName(e.Name).Name;
            if (name != "Aether.Physics2D" && name != "QRCoder")
                return null;
            using (
                var s = System
                    .Reflection.Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream(name + ".dll")
            )
            using (var r = new BinaryReader(s))
                return System.Reflection.Assembly.Load(r.ReadBytes((int)s.Length));
        };
    }

    [STAThread]
    static void Main(string[] args)
    {
        ResolveDependencies();
        DesktopOverlay.Main(args);
    }
}
