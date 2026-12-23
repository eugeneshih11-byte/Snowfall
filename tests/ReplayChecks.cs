using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using static SnowPhysics;

internal static class ReplayChecks
{
    // Pin the order of all samples and write raw IEEE values. Compare traces
    // from the same runtime / processor, without rounding away small changes.
    internal static void Replay(string directory)
    {
        Directory.CreateDirectory(directory);
        int previous = serial;
        try
        {
            foreach (int hz in new[] { 24, 60, 120 })
            {
                serial = 41;
                using (
                    var trace = new BinaryWriter(
                        File.Create(Path.Combine(directory, "desktop-" + hz + ".bin"))
                    )
                )
                    ReplayDesktop(trace, hz);
            }
            foreach (bool fast in new[] { false, true })
            {
                serial = 57;
                using (
                    var trace = new BinaryWriter(
                        File.Create(
                            Path.Combine(directory, fast ? "volume-fast.bin" : "volume-quality.bin")
                        )
                    )
                )
                    ReplayVolume(trace, fast);
            }
        }
        finally
        {
            serial = previous;
        }
    }

    static void RecordBall(BinaryWriter trace, Snowball q)
    {
        trace.Write(q.x);
        trace.Write(q.y);
        trace.Write(q.r);
        trace.Write(q.v);
        trace.Write(q.u);
        trace.Write(q.spin);
        trace.Write(q.angle);
        trace.Write(q.loose);
        trace.Write(q.Mass);
        trace.Write(q.bed?.y ?? -1);
    }

    static void ReplayDesktop(BinaryWriter trace, int hz)
    {
        var tuning = new Tuning();
        tuning.Set("motion", 1);
        tuning.Set("auto", 0);
        var desk = new Drift(960, 540, tuning);
        var pane = new Pane { id = (IntPtr)17, bounds = new Rect(62, 181, 743, 90) };
        var panes = new List<Pane> { pane };
        desk.Windows(panes);
        desk.TrackSurface((IntPtr)25, new Rect(115, 378, 680, 100));
        desk.Mature();
        bool picked = false;
        for (int i = 0; i < 6 * hz; i++)
        {
            double t = (double)i / hz;
            double x = t < .6 ? 120 + t * 565 : 459 - (t - .6) * 382;
            double y = 176;
            if (i == hz)
            {
                if (desk.Plane.Balls.Count == 0)
                    throw new Exception("no ball after first stroke");
                var ball = desk.Plane.Balls[0];
                desk.Grab(ball, new Point(ball.x - ball.r * .25, ball.y));
                picked = true;
            }
            if (t >= 1)
            {
                x = 306 + 630 * (t - 1);
                y = 151 - 295 * (t - 1);
                if (t < 1.35)
                    desk.Drag(new Point(x, y), 1.0 / hz);
                else
                {
                    desk.Release();
                    x = y = -90;
                }
            }
            if (i == 2 * hz)
                desk.Sky.StartStorm(430, 365);
            if (i == hz * 5 / 2)
                desk.Motion(
                    new MotionFrame
                    {
                        side = .14,
                        down = .97,
                        jolt = -.33,
                    }
                );
            if (i == 3 * hz)
            {
                pane.bounds = new Rect(112, 190, 579, 100);
                desk.Windows(panes);
                desk.Enter(
                    new Flight
                    {
                        vx = 770,
                        vy = -230,
                        y = .52f,
                        r = 17,
                        spin = 8,
                        z = .5f,
                    }
                );
            }
            if (i == 4 * hz)
                desk.StartSun();
            if (i == hz * 9 / 2)
                desk.Windows(new List<Pane>());
            if (i == 5 * hz)
                desk.Surfaces.Track(Rect.Empty);
            desk.Step(1.0 / hz, x, y);
            trace.Write(i);
            trace.Write(desk.Plane.Balls.Count);
            foreach (var ball in desk.Plane.Balls)
                RecordBall(trace, ball);
            trace.Write(desk.Plane.Debris.Pieces.Count);
            foreach (var fragment in desk.Plane.Debris.Pieces)
            {
                RecordBall(trace, fragment);
                trace.Write(fragment.volume);
            }
            trace.Write(desk.Sky.SunX);
            trace.Write(desk.Sky.SunY);
            trace.Write(desk.Sky.Gust);
            trace.Write(desk.Snowfall.Squall.Count);
            trace.Write(desk.Water.Generated);
            trace.Write(desk.Water.InTransit());
            trace.Write(desk.Water.West);
            trace.Write(desk.Water.East);
            foreach (var value in desk.Surfaces.Floor.snow)
                trace.Write(value);
            foreach (var value in desk.Surfaces.Rim.snow)
                trace.Write(value);
            foreach (var edge in desk.Surfaces.Edges)
            foreach (var value in edge.snow)
                trace.Write(value);
        }
        if (!picked || desk.Plane.Debris.Breaks == 0 || desk.Water.Generated <= 0)
            throw new Exception("incomplete 2D replay");
        Console.WriteLine(
            "PASS replay {0} Hz, {1} frames, {2} breaks",
            hz,
            6 * hz,
            desk.Plane.Debris.Breaks
        );
    }

    static void ReplayVolume(BinaryWriter trace, bool fast)
    {
        var settings = new Tuning();
        settings.Set("volume", 1);
        settings.Set("smooth3", fast ? 1 : 0);
        var desk = new Drift(640, 404, settings) { Sky = { Automatic = false } };
        try
        {
            desk.Surfaces.Track(new Rect(90, 270, 460, 93));
            desk.Windows(
                new List<Pane>
                {
                    new Pane { id = (IntPtr)18, bounds = new Rect(75, 126, 485, 100) },
                }
            );
            Point origin = new Point();
            for (int i = 0; i < 180; i++)
            {
                var point = new Point(-100, -100);
                if (i >= 120 && i < 145)
                    point = new Point(130 + 10 * (i - 120), 122);
                if (i == 145)
                {
                    if (desk.VolumeView.Solver.Balls.Length == 0)
                        throw new Exception("no 3D ball after first stroke");
                    var first = desk.VolumeView.Solver.Balls[0];
                    origin = new Point(first.x, first.y);
                    desk.Grab(desk.Hit(origin), origin);
                }
                if (i >= 145 && i < 159)
                {
                    point = new Point(origin.X - 9 * (i - 145), origin.Y);
                    desk.Drag(point, .04);
                }
                if (i == 159)
                    desk.Release();
                if (i == 164)
                    desk.StartSun();
                VolumeChecks.TestVolumeFrame(desk, point.X, point.Y);
                var frame = desk.VolumeView.Solver.Last;
                trace.Write(frame.steps);
                trace.Write(frame.packed);
                trace.Write(frame.water);
                trace.Write(frame.snow);
                trace.Write(frame.broken);
                trace.Write(frame.balls);
                foreach (var q in desk.VolumeView.Solver.Balls)
                {
                    trace.Write(q.x);
                    trace.Write(q.y);
                    trace.Write(q.z);
                    trace.Write(q.r);
                    trace.Write(q.vx);
                    trace.Write(q.vy);
                    trace.Write(q.vz);
                    trace.Write(q.key);
                }
            }
            Console.WriteLine("PASS replay 3D fast={0}, 180 frames", fast);
        }
        finally
        {
            desk.CloseVolume();
        }
    }
}
