using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

static class HibernateChecks
{
    static void Report(string phase)
    {
        using (var proc = System.Diagnostics.Process.GetCurrentProcess())
            Console.WriteLine(
                "{0} private={1:F1} MiB working={2:F1} MiB managed={3:F1} MiB",
                phase,
                proc.PrivateMemorySize64 / 1048576.0,
                proc.WorkingSet64 / 1048576.0,
                GC.GetTotalMemory(false) / 1048576.0
            );
    }

    static void Frame(Volume3 solver, Volume3.Frame input)
    {
        if (
            !solver.Update(input, new Volume3.Ledge[0])
            && !System.Threading.SpinWait.SpinUntil(() => solver.Receive(), 6000)
        )
            throw new Exception(solver.Error ?? "missing frame");
    }

    internal static void Measure()
    {
        Verify();
        using (var solver = new Volume3(1920, 1080, 1920, 1080))
        {
            var input = Volume3.Settings(new Tuning());
            input.dt = .04f;
            if (
                !solver.Enter(
                    new Flight
                    {
                        r = 15,
                        y = .5f,
                        z = .5f,
                        vx = 240,
                    }
                )
            )
                throw new Exception("test ball");
            for (int i = 0; i < 3; i++)
            {
                Frame(solver, input);
                if (solver.Balls.Length != 1)
                    throw new Exception("missing test ball");
                var before = solver.Balls[0];
                var state = solver.Last;
                Report("active");
                solver.Suspend(true);
                if (!System.Threading.SpinWait.SpinUntil(() => solver.BuffersReleased, 4000))
                    throw new Exception("buffers");
                DesktopOverlay.ReclaimIdleFrames();
                GC.WaitForPendingFinalizers();
                Report("sleep");
                solver.Suspend(false);
                var frozen = input;
                frozen.dt = 0;
                Frame(solver, frozen);
                if (
                    solver.Last.live != state.live
                    || solver.Last.steps != state.steps
                    || solver.Balls.Length != 1
                    || !solver.Balls[0].Equals(before)
                )
                    throw new Exception("changed 3D body or particle count");
            }
            Console.WriteLine(
                "PASS three 1080p sleep cycles, identical 3D body and particle counts"
            );
        }
    }

    internal static void Verify()
    {
        if (
            !DesktopOverlay.MayExitStandby(false, false, double.PositiveInfinity)
            || DesktopOverlay.MayExitStandby(true, false, double.PositiveInfinity)
            || DesktopOverlay.MayExitStandby(false, true, double.PositiveInfinity)
            || DesktopOverlay.MayExitStandby(false, false, 1)
        )
            throw new Exception("standby must preserve both listeners and unsaved changes");
        var d = new Drift(1920, 1080);
        var pace = new DesktopPacing();
        if (
            pace.Interacting(1, new Point(700, 100), false, d)
            || !pace.Interacting(2, new Point(700, 1070), false, d)
            || !pace.Interacting(2.2, new Point(700, 100), false, d)
            || pace.Interacting(3, new Point(710, 100), false, d)
            || !pace.Interacting(4, new Point(710, 100), true, d)
            || pace.Scattering(5, 0)
            || !pace.Scattering(5.1, 1)
            || !pace.Scattering(5.8, 1)
            || pace.Scattering(6, 1)
            || !pace.Scattering(6.1, 4)
            || pace.Scattering(6.2, 0)
            || DesktopPacing.Budget(25) >= DesktopPacing.Budget(5)
            || DesktopPacing.InteractiveBudget(29) != .01f
            || DesktopPacing.InteractiveBudget(5) != .03f
            || DesktopPacing.Rest(2) != 0
            || DesktopPacing.Rest(20) != 20
            || DesktopPacing.Rest(90) > 55
            || DesktopPacing.Spacing(640) != 7
            || DesktopPacing.Spacing(1536) != 11
            || DesktopPacing.Spacing(3840) != 12
            || DesktopPacing.Scale(1920, 1080) >= .56
        )
            throw new Exception("desktop pacing");
        Console.WriteLine(
            "PASS standby exit, listener protection, quiet pacing and interaction priority"
        );
        d.Mature();
        var ball = new Snowball
        {
            x = 410,
            y = 120,
            r = 25,
        };
        d.Plane.Balls.Add(ball);
        double amount = d.Surfaces.Floor.Total();
        for (int i = 0; i < 3; i++)
        {
            d.Measure(new Size(1920, 1080));
            d.Arrange(new Rect(0, 0, 1920, 1080));
            d.UpdateLayout();
            if (VisualTreeHelper.GetDrawing(d) == null)
                throw new Exception("missing awake drawing");
            d.Hibernate(true);
            var drawing = VisualTreeHelper.GetDrawing(d);
            if (drawing != null && drawing.Children.Count > 0)
                throw new Exception("retained sleeping frame");
            DesktopOverlay.ReclaimIdleFrames();
            d.Hibernate(false);
            if (
                d.Plane.Balls.Count != 1
                || d.Plane.Balls[0].x != 410
                || d.Surfaces.Floor.Total() != amount
            )
                throw new Exception("lost scene");
        }
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".lnk");
        try
        {
            var mods = ModifierKeys.Control | ModifierKeys.Alt;
            if (
                PauseShortcut.Combination(Key.A, ModifierKeys.None) != null
                || PauseShortcut.Combination(Key.F4, mods) != null
            )
                throw new Exception("shortcut validation");
            PauseShortcut.Save(path, PauseShortcut.Combination(Key.S, mods | ModifierKeys.Shift));
            PauseShortcut.Save(path, PauseShortcut.Combination(Key.D8, mods));
            if (PauseShortcut.Read(path) != "Ctrl + Alt + 8")
                throw new Exception("shortcut roundtrip");
        }
        finally
        {
            File.Delete(path);
        }
        Console.WriteLine(
            "PASS three sleep/wake cycles, retained snow, ball and custom shortcut roundtrip"
        );
    }
}
