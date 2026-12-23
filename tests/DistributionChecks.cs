using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Run in a fresh process. Use the shipped assembly and its resolver, so the
// linked scenario sources cannot mask missing resources or a broken binary.
internal static class DistributionChecks
{
    const BindingFlags Members =
        BindingFlags.NonPublic
        | BindingFlags.Public
        | BindingFlags.Static
        | BindingFlags.Instance
        | BindingFlags.DeclaredOnly;

    internal static int Run(string path)
    {
        try
        {
            var app = Assembly.LoadFrom(Path.GetFullPath(path));
            var version = app.GetName().Version;
            if (
                app.GetName().Name != "Snowfall"
                || app.EntryPoint?.DeclaringType?.Name != "Boot"
                || version != typeof(DistributionChecks).Assembly.GetName().Version
            )
                throw new InvalidDataException("Unexpected app entry point or version");
            var forbidden = new[]
            {
                "Test",
                "TestVolumeFrame",
                "Replay",
                "ReplayDesktop",
                "ReplayVolume",
                "VerifyPhones",
                "VerifyMotionFailure",
                "VerifyLinks",
                "VerifyPeerProcess",
                "CheckPeer",
                "StartLoopback",
                "TestStreamOnly",
                "Snapshot",
                "VerifyTiltControls",
                "VerifyDesktop",
                "VerifySwitch",
                "VerifyLinkLayout",
                "Verify",
            };
            foreach (
                var resource in new[]
                {
                    "Aether.Physics2D.dll",
                    "QRCoder.dll",
                    "Snowfall.Phone.html",
                }
            )
            {
                using (var stream = app.GetManifestResourceStream(resource))
                {
                    if (stream == null || stream.Length == 0)
                        throw new InvalidDataException(resource);
                }
            }
            app.GetType("Boot", true).GetMethod("ResolveDependencies", Members).Invoke(null, null);
            foreach (var type in app.GetTypes())
            {
                if (
                    type.Name == nameof(TestProgram)
                    || type.Name == nameof(DistributionChecks)
                    || type.GetMethods(Members).Any(method => forbidden.Contains(method.Name))
                )
                    throw new InvalidDataException("Test code shipped in " + type.Name);
            }
            var sceneType = app.GetType("Drift", true);
            var scene = (FrameworkElement)
                Activator.CreateInstance(sceneType, new object[] { 640d, 320d, null, null });
            var step = sceneType.GetMethod("Step", Members);
            for (int i = 0; i < 30; i++)
                step.Invoke(scene, new object[] { .025d, -1d, -1d });
            scene.Measure(new Size(640, 320));
            scene.Arrange(new Rect(0, 0, 640, 320));
            var frame = new RenderTargetBitmap(640, 320, 96, 96, PixelFormats.Pbgra32);
            frame.Render(scene);
            int[] pixels = new int[640 * 320];
            frame.CopyPixels(pixels, 640 * 4, 0);
            if (!pixels.Any(pixel => pixel != 0))
                throw new InvalidDataException("Empty frame");
            Console.WriteLine(
                "PASS packaged Windows binary {0}, embedded resources, production-only methods and off-screen frame",
                version
            );
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
