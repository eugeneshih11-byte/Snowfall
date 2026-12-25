using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Volume3
{
    [StructLayout(LayoutKind.Sequential)]
    struct SwappedFace
    {
        public float y,
            x,
            r,
            vx,
            vy,
            z,
            vz;
        public int key;
    }

    static void CheckImportContract()
    {
        bool detected = false;
        try
        {
            VerifyLayout(typeof(SwappedFace), "Face");
        }
        catch (InvalidOperationException e)
        {
            detected = e.Message.StartsWith("SnowVolume.dll layout Face.");
        }
        if (!detected)
            throw new Exception("same-size field swap escaped ABI check");
        var valid = new Flight
        {
            r = 15,
            y = .5f,
            z = .5f,
            vx = 24,
        };
        int cases = 0;
        // Keep all values within the single-ball budget at this spacing.
        // Vary one field per case, using a fresh scene so capacity cannot hide drift.
        foreach (
            var field in typeof(Flight).GetFields(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            )
        )
        {
            foreach (
                float n in new float[]
                {
                    float.NaN,
                    float.PositiveInfinity,
                    float.NegativeInfinity,
                    -4201,
                    -4200,
                    -2300,
                    -2000,
                    -24,
                    -7,
                    -6,
                    0,
                    1,
                    1.02f,
                    7,
                    23.99f,
                    24,
                    98,
                    99,
                    130,
                    2000,
                    2300,
                    4200,
                    4000000,
                    4000001,
                }
            )
            {
                object copy = valid;
                field.SetValue(copy, n);
                var shot = (Flight)copy;
                IntPtr test = snow_create(260, 260, 36, 7);
                if (test == IntPtr.Zero)
                    throw new Exception("probe scene");
                try
                {
                    int result = snow_enter(test, ref shot);
                    if (result != (shot.Fits(260, 260) ? 1 : 0))
                        throw new Exception(
                            "native/managed arrival mismatch " + field.Name + " " + n
                        );
                    cases++;
                }
                finally
                {
                    snow_destroy(test);
                }
            }
        }
        Console.WriteLine(
            "PASS 95 ABI members, rejected same-size field swap and {0} flight boundary cases",
            cases
        );
    }

    internal static void Verify()
    {
        Check();
        CheckImportContract();
        var o = new Tuning();
        var quick = Settings(o);
        if (quick.fast != 1 || quick.spacing != 7 || quick.depth != 36 || quick.loops != 2)
            throw new Exception("smooth defaults");
        o.Set("smooth3", 0);
        var f = Settings(o);
        if (f.fast != 0 || f.spacing != 5 || f.depth != 54 || f.loops != 3)
            throw new Exception("quality restoration");
        var rails = new[]
        {
            new Ledge
            {
                x0 = 56,
                x1 = 362,
                y = 205,
                z1 = f.depth,
                baseX = 56,
                span = 306,
                key = 31,
            },
        };
        var flares = new Sphere[48];
        Stats info = new Stats();
        IntPtr cache = snow_create(416, 280, f.depth, f.spacing);
        if (cache == IntPtr.Zero)
            throw new Exception("volume creation");
        try
        {
            f.dt = .04f;
            for (int i = 0; i < 135; i++)
                if (snow_run(cache, ref f, rails, 1, flares, 48, out info) < 0)
                    throw new Exception("solver");
            var raster = new int[416 * 280];
            int over = 0,
                under = 0;
            if (snow_pixels(cache, raster, 416, 280) == 0)
                throw new Exception("render");
            for (int i = 0; i < raster.Length; i++)
                if (raster[i] != 0)
                {
                    if (i / 416 >= 180 && i / 416 <= 207)
                        over++;
                    else if (i / 416 >= 250)
                        under++;
                }
            if (
                info.live < 100
                || over < 100
                || under < 100
                || info.zmax - info.zmin < f.depth * .65
            )
                throw new Exception("spatial readback");
            Console.WriteLine(
                "PASS 3D native ABI, {0} grains, depth span {1:F1}, rendered ledge and ground {2}/{3}",
                info.live,
                info.zmax - info.zmin,
                over,
                under
            );
        }
        finally
        {
            snow_destroy(cache);
        }
        using (var worker = new Volume3(416, 280, 416, 280))
        {
            int k = 0;
            while (k++ < 800 && worker.Last.steps < 4)
            {
                worker.Update(f, rails);
                Thread.Sleep(4);
                if (worker.Error != null)
                    throw new Exception(worker.Error);
            }
            if (worker.Last.steps < 4)
                throw new Exception("background solver");
        }
        Console.WriteLine("PASS independent worker and WPF frame transfer");
    }
}

internal static class VolumeChecks
{
    // Advance an isolated desktop through the real frame queue. No pointer
    // events are sent to the operating system by this test.
    internal static void TestVolumeFrame(Drift desk, double x, double y)
    {
        desk.Step(.04, x, y);
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (!desk.VolumeView.Solver.Receive())
        {
            if (desk.VolumeView.Solver.Error != null || timeout.ElapsedMilliseconds > 4000)
                throw new Exception("3D desktop frame: " + desk.VolumeView.Solver.Error);
            Thread.Sleep(1);
        }
    }

    internal static void VerifyDesktop()
    {
        VerifyDesktop(false);
        VerifyDesktop(true);
    }

    static void VerifyDesktop(bool fast)
    {
        var config = new Tuning();
        config.Set("smooth3", fast ? 1 : 0);
        if (config.Is("volume"))
            throw new Exception("unexpected 3D default");
        config.Set("volume", 1);
        var desk = new Drift(640, 404, config) { Sky = { Automatic = false } };
        try
        {
            desk.Surfaces.Track(new Rect(90, 270, 460, 93));
            desk.Windows(
                new List<Pane>
                {
                    new Pane { id = (IntPtr)18, bounds = new Rect(75, 126, 485, 100) },
                }
            );
            for (int i = 0; i < 120; i++)
                TestVolumeFrame(desk, -100, -100);
            if (
                desk.VolumeView.Solver == null
                || desk.VolumeView.Solver.Reduced != fast
                || desk.VolumeView.Solver.Last.live < 150
                || desk.VolumeView.Solver.Last.zmax - desk.VolumeView.Solver.Last.zmin
                    < (fast ? 23 : 29)
            )
                throw new Exception("desktop particles");
            for (int i = 0; i < 25; i++)
                TestVolumeFrame(desk, 130 + 10 * i, 122);
            if (
                desk.VolumeView.Solver.Balls.Length != 1
                || desk.VolumeView.Solver.Balls[0].x < 320
                || desk.VolumeView.Solver.Balls[0].y > 126
            )
                throw new Exception("3D desktop swipe");
            var q = desk.VolumeView.Solver.Balls[0];
            var center = new Point(q.x, q.y);
            var hit = desk.Hit(center);
            if (hit == null || hit.spatial != q.key)
                throw new Exception("3D hit test");
            desk.Grab(hit, center);
            for (int i = 0; i < 14; i++)
            {
                var p = new Point(q.x - 9 * i, q.y);
                desk.Drag(p, .04);
                TestVolumeFrame(desk, p.X, p.Y);
            }
            var reversed = desk.VolumeView.Solver.Balls[0];
            desk.Release();
            TestVolumeFrame(desk, -100, -100);
            if (
                reversed.x > q.x - 80
                || reversed.vx >= -60
                || desk.VolumeView.Solver.Balls[0].x >= reversed.x
            )
                throw new Exception("3D desktop drag and release");
            Console.WriteLine(
                "PASS 3D desktop swipe, hit, reverse and coast, x={0:F1} -> {1:F1} -> {2:F1}",
                q.x,
                reversed.x,
                desk.VolumeView.Solver.Balls[0].x
            );
            var previous = desk.VolumeView.Solver;
            config.Set("volume", 0);
            desk.Configure();
            desk.Step(.04, 42, 40);
            if (desk.InVolume || !previous.WaitStopped(4000))
                throw new Exception("2D toggle");
            config.Set("volume", 1);
            desk.Configure();
            desk.Step(.04, 42, 40);
            if (!desk.InVolume || desk.VolumeView.Solver == previous)
                throw new Exception("3D toggle");
            previous = desk.VolumeView.Solver;
            config.Set("volume", 0);
            desk.Configure();
            if (!previous.WaitStopped(4000))
                throw new Exception("3D restart shutdown");
            Console.WriteLine(
                "PASS desktop input, window and floor feed, 3D/2D switch, restart and worker shutdown"
            );
        }
        finally
        {
            desk.CloseVolume();
        }
    }
}

partial class VolumeLab
{
    void Photograph(string file)
    {
        root.Measure(new Size(980, 610));
        root.Arrange(new Rect(0, 0, 980, 610));
        root.UpdateLayout();
        var image = new RenderTargetBitmap(980, 610, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var stream = File.Create(file))
            png.Save(stream);
    }

    internal static void Verify()
    {
        var lab = new VolumeLab(new Tuning());
        try
        {
            for (int i = 0; i < 800 && lab.sim.Last.steps < 3; i++)
            {
                lab.Update();
                Thread.Sleep(8);
            }
            if (lab.sim.Error != null || lab.sim.Last.live < 3000)
                throw new Exception("3D inspection window");
            lab.paused = true;
            lab.SuspendDesktop(true);
            if (
                lab.tick.IsEnabled
                || lab.sim.Update(Volume3.Settings(new Tuning()), new Volume3.Ledge[0])
            )
                throw new Exception("desktop pause must suspend the lab");
            if (
                !SpinWait.SpinUntil(() => lab.CanReclaim, 4000)
                || lab.sim.Image != null
                || lab.stage.Source != null
                || lab.sim.Error != null
            )
                throw new Exception("sleeping lab retained pixel buffers");
            var live = lab.sim.Last.live;
            lab.SuspendDesktop(false);
            lab.Update();
            if (
                !SpinWait.SpinUntil(() => lab.sim.Receive(), 4000)
                || lab.sim.Last.live != live
                || lab.stage.Source != lab.sim.Image
                || lab.sim.Image == null
            )
                throw new Exception("lab lost material or image after resume");
            if (!lab.paused)
                throw new Exception("lab pause state was lost");
            Console.WriteLine(
                "PASS suspended lab timer, rejected suspended solver work and retained local pause"
            );
            lab.manual = true;
            lab.pitch = .7;
            lab.yaw = .39;
            lab.dirty = true;
            lab.Update();
            lab.Photograph("lab13.png");
            Console.WriteLine("PASS 3D inspection window, counts and WPF render");
            lab.switchScene();
            for (int i = 0; i < 800; i++)
            {
                lab.Update();
                Thread.Sleep(6);
                if (lab.sim.Last.water == 0 && lab.sim.Last.steps >= 20)
                    break;
            }
            if (lab.sim.Last.water != 0 || lab.sim.Last.snow < 500 || lab.sim.Balls.Length != 1)
                throw new Exception("practice scene");
            var ball = lab.sim.Balls[0];
            lab.hand = PracticePoint(
                new Point(
                    504 + (ball.x - 186) * .92 * 1008 / 372,
                    283.5 + (ball.y - 198 * .74) * Math.Cos(PracticePitch) * .92 * 1008 / 372
                ),
                1008,
                567
            );
            lab.PickPractice();
            if (lab.practiceGrab != ball.key)
                throw new Exception("practice projection");
            lab.practiceGrab = 0;
            lab.Photograph("practice.png");
            lab.switchScene();
            if (lab.practice || lab.instruction != 1)
                throw new Exception("tank restart");
            Console.WriteLine("PASS 3D practice scene, projected pickup and return to tank");
        }
        finally
        {
            lab.Close();
        }
        if (!lab.sim.WaitStopped(4000))
            throw new Exception("3D lab worker shutdown");
        Console.WriteLine("PASS 3D lab worker shutdown");
    }
}
