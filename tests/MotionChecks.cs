using System;
using System.Collections.Generic;
using System.Windows;
using static SnowPhysics;

internal static class MotionChecks
{
    internal static void VerifyMotion()
    {
        var filter = new MotionFilter();
        for (int i = 0; i <= 60; i++)
            filter.Sample(.009 * Math.Sin(i), 0, -1, i * .016, 1);
        if (filter.Take() != 0 || filter.Side != 0)
            throw new Exception("sensor jitter");
        for (int i = 1; i <= 65; i++)
            filter.Sample(.45 * i / 65, 0, -1 + i * .0016, .96 + i * .016, 1);
        if (filter.Side < .28 || filter.Take() != 0)
            throw new Exception("slow tilt registered as shake");
        filter.Centre();
        filter.Sample(.45, 0, -.9, 2.02, 1);
        if (filter.Side > .03)
            throw new Exception("calibration");
        filter.Sample(-.76, .3, -1, 2.48, 1);
        if (filter.Take() >= -.45 || filter.Take() != 0)
            throw new Exception("sensor pulse");
        filter.Sample(1.65, 0, -1, 2.52, 1);
        if (filter.Take() != 0)
            throw new Exception("pulse debounce");
        filter.Sample(.4, 0, .11, 2.89, 1);
        if (filter.Take() == 0)
            throw new Exception("Z impulse");
        filter.Sample(0, 0, -1, 4.05, 1);
        if (filter.Side != 0 || filter.Take() != 0)
            throw new Exception("stale data");
        Console.WriteLine(
            "PASS simulated sensor traces, tilt, XYZ shake detection, calibration, debounce and stale reset"
        );
        foreach (int sign in new[] { -1, 1 })
        {
            var input = new MotionInput(false);
            input.Tilt(40);
            input.Shake();
            if (input.ReadFrame().side != 0 || input.ReadFrame().jolt != 0)
                throw new Exception("disabled shake");
            var d = new Drift(860, 426);
            d.Settings.Set("auto", 0);
            d.Settings.Set("settle", 0);
            d.Settings.Set("motion", 1);
            d.Configure();
            var q = new Snowball
            {
                x = 430,
                y = 410,
                r = 16,
                bed = d.Surfaces.Floor,
            };
            d.Plane.Balls.Add(q);
            input.Enable(true, 1);
            input.Tilt(sign * 29);
            for (int i = 0; i < 38; i++)
            {
                d.Motion(input.ReadFrame());
                d.Step(1.0 / 60, -999, -999);
            }
            if (sign * (q.x - 430) < 30 || sign * q.spin <= 0)
                throw new Exception("2D tilt " + q.x + " " + q.spin);
            input.Centre();
            input.Shake();
            d.Motion(input.ReadFrame());
            d.Step(.016, -999, -999);
            if (q.u > -145 || input.ReadFrame().jolt != 0)
                throw new Exception("2D jolt");
            input.Enable(false, 1);
            d.Settings.Set("motion", 0);
            d.Configure();
            if (
                d.Plane.Bodies.World.Gravity.X != 0
                || Math.Abs(d.Plane.Bodies.World.Gravity.Y * Scale - Gravity) > .001
            )
                throw new Exception("2D level reset");
        }
        var snow = new Drift(890, 452);
        snow.Settings.Set("motion", 1);
        snow.Settings.Set("auto", 0);
        snow.Settings.Set("settle", 0);
        snow.Configure();
        snow.Windows(
            new List<Pane>
            {
                new Pane { id = (IntPtr)90, bounds = new Rect(88, 174, 531, 105) },
            }
        );
        for (int i = 0; i <= 320; i++)
        {
            snow.Surfaces.Edges[0].snow[i] = 12;
            snow.Surfaces.Floor.snow[i] = 8;
        }
        double initial = snow.Surfaces.Floor.Total() + snow.Surfaces.Edges[0].Total();
        snow.Motion(new MotionFrame { down = 1, jolt = 1 });
        if (snow.Plane.Debris.Pieces.Count < 10)
            throw new Exception("no lofted snow");
        int count = snow.Plane.Debris.Pieces.Count;
        for (int i = 0; i < 160; i++)
        {
            snow.Motion(MotionFrame.Level);
            snow.Step(.016, -999, -999);
            double now = snow.Surfaces.Floor.Total() + snow.Surfaces.Edges[0].Total();
            foreach (var piece in snow.Plane.Debris.Pieces)
                now += piece.volume;
            if (Math.Abs(now - initial) > .005)
                throw new Exception("shake lost mass " + (now - initial));
        }
        if (snow.Plane.Debris.Pieces.Count != 0)
            throw new Exception("mid-air debris");
        Console.WriteLine(
            "PASS 2D tilt both ways, spin and single pulse, {0} fragments landed with snow conserved",
            count
        );
    }

    internal static void VerifyFling()
    {
        Func<double, double, double> sweep = delegate(double length, double dt)
        {
            double hit = 0;
            var f = new WindowFlick();
            int i = 0;
            foreach (double k in new double[] { 0, .5, 1, .5, 0 })
            {
                hit += f.Sample((IntPtr)7, new Rect(100 + length * k, 115, 580, 200), dt * i++);
            }
            return hit;
        };
        if (
            sweep(8, .02) != 0
            || sweep(36, .14) != 0
            || sweep(45, .06) < 100
            || sweep(97, .04) <= sweep(45, .06)
            || sweep(-95, .05) >= 0
        )
            throw new Exception("window shake threshold");
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var d = new Drift(1200, 630);
            d.Settings.Set("settle", 0);
            d.Settings.Set("auto", 0);
            d.Configure();
            var pane = new Pane { id = (IntPtr)51, bounds = new Rect(220, 170, 760, 82) };
            var list = new List<Pane>
            {
                pane,
                new Pane { id = (IntPtr)57, bounds = new Rect(10, 375, 1170, 88) },
            };
            d.Windows(list, pane.id, 1);
            SnowSurface upper = d.Surfaces.WindowsByHandle[pane.id],
                lower = d.Surfaces.WindowsByHandle[(IntPtr)57];
            for (int i = 90; i < 230; i++)
            {
                upper.snow[i] = 10;
                lower.snow[i] = 4;
            }
            var q = new Snowball
            {
                x = 540,
                y = 145,
                r = 15,
                bed = upper,
            };
            var h = new Snowball
            {
                x = 650,
                y = 145,
                r = 15,
                bed = upper,
            };
            var other = new Snowball
            {
                x = 365,
                y = 355,
                r = 16,
                bed = lower,
            };
            d.Plane.Balls.Add(q);
            d.Plane.Balls.Add(h);
            d.Grab(h, new Point(h.x, h.y));
            // Preserve the contact reported at the start of the window drag.
            h.bed = upper;
            d.Plane.Balls.Add(other);
            double before = upper.Total() + lower.Total(),
                saved = lower.Total();
            int n = 0;
            foreach (double x in new double[] { 25, 50, 32 })
            {
                pane.bounds = new Rect(220 + sign * x, 170, 760, 82);
                d.Windows(list, pane.id, 1 + .045 * (++n));
            }
            if (
                d.Plane.Debris.Pieces.Count < 5
                || q.bed != null
                || q.castFrom != upper
                || q.body.LinearVelocity.X * sign * Scale < 145
                || other.bed != lower
                || h.bed != upper
                || lower.Total() != saved
            )
                throw new Exception("fling scope");
            double after = upper.Total() + lower.Total();
            foreach (var p in d.Plane.Debris.Pieces)
                after += p.volume;
            if (Math.Abs(before - after) > .005)
                throw new Exception("fling mass");
            d.Release();
            d.Plane.Bodies.Detach(h);
            d.Plane.Balls.Remove(h);
            d.Plane.Balls.Remove(other);
            d.Plane.Contacts.Strength = 5;
            bool landed = false;
            for (int j = 0; j < 100; j++)
            {
                d.Step(.012, -999, -999);
                if (q.bed == upper)
                    throw new Exception("fling stuck");
                if (q.bed == lower)
                {
                    landed = true;
                    break;
                }
            }
            if (!landed)
                throw new Exception("fling missed lower ledge " + q.x + "," + q.y);
        }
        Console.WriteLine(
            "PASS window shake: two directions, speed, jitter, held ball, local mass and lower ledge"
        );
    }
}
