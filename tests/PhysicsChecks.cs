using System;
using System.Collections.Generic;
using System.Windows;
using static SnowPhysics;

internal static class PhysicsChecks
{
    static void TestMovingWindows()
    {
        foreach (bool remove in new[] { false, true })
        {
            var desk = new Drift(1100, 660) { Sky = { Automatic = false } };
            var high = new Pane { id = (IntPtr)881, bounds = new Rect(55, 110, 350, 90) };
            var low = new Pane { id = (IntPtr)882, bounds = new Rect(15, 315, 460, 100) };
            var both = new List<Pane> { high, low };
            desk.Windows(both);
            var bank = desk.Surfaces.WindowsByHandle[high.id];
            var lower = desk.Surfaces.WindowsByHandle[low.id];
            for (int i = 0; i <= 320; i++)
                bank.snow[i] = 7 + 3 * Math.Sin(i * .04);
            double start = bank.Total();
            var ball = new Snowball
            {
                r = 11,
                x = 231,
                y = bank.y - 21,
                bed = bank,
            };
            desk.Plane.Balls.Add(ball);
            double originalBallMass = ball.Mass;
            if (remove)
                both.RemoveAt(0);
            else
                high.bounds.Offset(560, 0);
            desk.Windows(both);
            double falling = 0;
            foreach (var f in desk.Plane.Debris.Pieces)
                falling += f.volume;
            if (
                bank.Total() > .0001
                || Math.Abs(falling - start) > .0001
                || ball.x != 231
                || ball.bed != null
            )
                throw new Exception("window carried detached material");
            desk.Plane.Evolve(.13);
            if (desk.Plane.Debris.Pieces.Count == 0 || ball.y < 95 || lower.Total() > 0)
                throw new Exception("floating bank");
            for (int tick = 0; tick < 180; tick++)
                desk.Plane.Evolve(1.0 / 60);
            double final = lower.Total() + desk.Surfaces.Floor.Total();
            foreach (var q in desk.Plane.Balls)
                final += q.Mass;
            foreach (var piece in desk.Plane.Debris.Pieces)
                final += piece.volume;
            if (
                desk.Plane.Debris.Pieces.Count != 0
                || Math.Abs(final - start - originalBallMass) > .001
                || lower.Total() < start * .93
            )
                throw new Exception(
                    "falling window snow "
                        + final
                        + " expected "
                        + (start + originalBallMass)
                        + " remaining "
                        + desk.Plane.Debris.Pieces.Count
                        + " lower "
                        + lower.Total()
                        + " balls "
                        + desk.Plane.Balls.Count
                );
        }
        var sample = new Drift(950, 510) { Sky = { Automatic = false } };
        sample.Surfaces.Track(new Rect(120, 182, 420, 100));
        var ridge = sample.Surfaces.Rim;
        ridge.snow[96] = 11;
        ridge.snow[270] = 9;
        double mass = ridge.Total(),
            x0 = ridge.x;
        sample.Surfaces.Track(new Rect(121, 182, 420, 100));
        if (Math.Abs(ridge.snow[96] - 11) > .01 || ridge.x != x0 + 1)
            throw new Exception("static friction");
        sample.Surfaces.Track(new Rect(280, 182, 420, 100));
        double balance = ridge.Total();
        foreach (var f in sample.Plane.Debris.Pieces)
            balance += f.volume;
        if (
            sample.Plane.Debris.Pieces.Count == 0
            || ridge.Total() <= 0
            || ridge.snow[270] > .001
            || Math.Abs(balance - mass) > .001
        )
            throw new Exception("slip on moving input");
        Console.WriteLine(
            "PASS 2D moving, resized and removed windows, lower catch, loose ball and input friction"
        );
    }

    internal static void TestContact()
    {
        TestMovingWindows();
        int self = System.Diagnostics.Process.GetCurrentProcess().Id;
        IntPtr desk = (IntPtr)819;
        if (
            !Pane.IncludeProcess(self, desk, desk)
            || Pane.IncludeProcess(self, (IntPtr)117, desk)
            || Pane.IncludeProcess(self, (IntPtr)117, IntPtr.Zero)
            || !Pane.IncludeProcess(self + 1, (IntPtr)117, desk)
        )
            throw new Exception("settings HWND whitelist");
        var top = new Drift(1280, 672) { Sky = { Automatic = false } };
        var settings = new Pane { id = desk, bounds = new Rect(182, 32, 916, 622) };
        top.Windows(new List<Pane> { settings });
        var ledge = top.Surfaces.WindowsByHandle[desk];
        double midway = 0;
        for (int i = 0; i < 1800; i++)
        {
            top.Step(1.0 / 60, -200, -200);
            if (i == 360)
                midway = ledge.Total();
        }
        if (midway <= 0 || ledge.Total() <= midway)
            throw new Exception("desk progress");
        double old = ledge.Total();
        settings.bounds.Offset(-90, 128);
        top.Windows(new List<Pane> { settings });
        double falling = 0;
        foreach (var f in top.Plane.Debris.Pieces)
            falling += f.volume;
        if (
            top.Surfaces.WindowsByHandle[desk] != ledge
            || ledge.y != 160.5
            || ledge.Total() > .001
            || Math.Abs(old - falling) > .001
        )
            throw new Exception("panel move");
        top.Plane.Evolve(.8);
        if (ledge.Total() < old * .6)
            throw new Exception("panel catch");
        for (int i = 0; i < 48; i++)
            top.Step(1.0 / 60, 230 + i * 4, 155);
        if (
            top.Plane.Balls.Count != 1
            || top.Plane.Balls[0].bed != ledge
            || top.Plane.Balls[0].r < 8
        )
            throw new Exception("panel interaction");
        settings.bounds.Offset(0, -128);
        top.Windows(new List<Pane> { settings });
        top.Plane.Evolve(.28);
        if (top.Plane.Balls[0].bed != null || top.Plane.Balls[0].y < 34)
            throw new Exception("top jam");
        Console.WriteLine(
            "PASS panel HWND, progressive cover, moving ledge catch, rolling and low clearance release"
        );
        foreach (int sign in new[] { -1, 1 })
        foreach (int scenario in new[] { 0, 1, 2, 3, 4, 5 })
        {
            var field = new Drift(1000, 680) { Sky = { Automatic = false } };
            if (scenario == 4)
                field.Plane.Contacts.Strength = 2.2;
            if (scenario == 5)
                field.Plane.Contacts.Strength = .45;
            double v =
                scenario == 0 ? 110
                : scenario == 1 ? 80
                : scenario == 4 ? 790
                : scenario == 5 ? 355
                : 990;
            double start = scenario == 3 ? 64 : 23;
            var q = new Snowball
            {
                x = sign < 0 ? start : 1000 - start,
                y = 270,
                r = 20,
                v = sign * v,
                u = scenario == 1 ? 810 : 0,
            };
            double total = q.Mass;
            field.Plane.Balls.Add(q);
            if (scenario == 3)
            {
                field.Grab(q, new Point(q.x, q.y));
                field.Drag(new Point(q.x + sign * 800, q.y), .016);
            }
            field.Plane.Evolve(.092);
            bool smash = scenario == 2 || scenario == 3 || scenario == 5;
            if (field.Plane.Contacts.ContactsSeen == 0 || (field.Plane.Debris.Breaks > 0) != smash)
                throw new Exception(
                    "wall "
                        + sign
                        + " case "
                        + scenario
                        + " v "
                        + q.v
                        + " hit "
                        + field.Plane.Contacts.ContactsSeen
                        + " broke "
                        + field.Plane.Debris.Breaks
                );
            if (smash)
            {
                if (
                    field.Held != null
                    || field.Plane.Gesture.HasJoint
                    || field.Plane.Debris.Pieces.Count == 0
                    || field.Plane.Balls.Count > 0
                )
                    throw new Exception("wall joint release");
                foreach (var f in field.Plane.Debris.Pieces)
                    if (f.v * sign > 1)
                        throw new Exception("outward shrapnel");
                field.Plane.Evolve(3);
                if (
                    Math.Abs(field.Surfaces.Floor.Total() - total) > .001
                    || field.Plane.Debris.Pieces.Count > 0
                )
                    throw new Exception("wall budget");
            }
        }
        Console.WriteLine(
            "PASS 12 wall cases, gentle, glancing, hard, held and variable strength, mass returned"
        );
        foreach (int side in new[] { -1, 1 })
        {
            var d = new Drift(800, 440) { Sky = { Automatic = false } };
            double x = side < 0 ? 104 : 696;
            var q = new Snowball
            {
                x = x,
                y = 174,
                r = 24,
            };
            d.Plane.Balls.Add(q);
            d.Grab(q, new Point(x, 174));
            for (int i = 0; i < 150; i++)
            {
                d.Drag(new Point(x + side * Math.Min(104, i), 174), 1.0 / 60);
                d.Plane.Evolve(1.0 / 60);
            }
            if (d.Plane.Debris.Breaks != 0 || d.Held != q || d.Plane.Contacts.ContactsSeen < 5)
                throw new Exception("continuous hand pressure");
            d.Release();
            d.Plane.Evolve(.1);
            if (d.Plane.Debris.Breaks > 0 || Math.Abs(q.v) > 20)
                throw new Exception("wall launch");
        }
        Console.WriteLine("PASS slow drag into each wall and steady pressure without shattering");
        for (int n = 0; n < 4; n++)
        {
            serial = 15;
            var d = new Drift(1280, 672) { Sky = { Automatic = false } };
            d.Surfaces.Track(new Rect(210, 482, 900, 110));
            d.Mature();
            double dt = 1.0 / (n == 1 ? 30 : 60),
                travel = 0,
                slip = 0;
            double speed = n == 3 ? 780 : 300;
            Snowball q = null;
            for (int i = 0; i * dt <= Math.Min(1.55, 515 / speed); i++)
            {
                double t = i * dt,
                    x = 340 + speed * t;
                if (n == 2 && t > .8)
                    x = 580 - (t - .8) * 280;
                double before = q == null ? 0 : q.x,
                    a = q == null ? 0 : q.angle,
                    r = q == null ? 0 : q.r;
                d.Step(dt, x, 476);
                if (q == null)
                {
                    if (d.Plane.Balls.Count > 0)
                        q = d.Plane.Balls[0];
                    continue;
                }
                double distance = q.x - before,
                    turn = (q.angle - a) * .5 * (q.r + r);
                if (t > .07 && q.bed == d.Surfaces.Rim)
                {
                    travel += Math.Abs(distance);
                    slip += Math.Abs(distance - turn);
                }
            }
            if (travel < 280 || slip > travel * .055 || d.Plane.Balls.Count != 1)
                throw new Exception("roll or stick " + n);
            Console.WriteLine(
                "PASS rolling {0}, travel {1:F1}, relative slip {2:F2}%",
                n,
                travel,
                100 * slip / travel
            );
        }
    }
}
