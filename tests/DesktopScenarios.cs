using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static DrawingTools;
using static SnowPhysics;
using Dynamics = nkast.Aether.Physics2D.Dynamics;
using PhysicsVector = nkast.Aether.Physics2D.Common.Vector2;

internal static class DesktopScenarios
{
    internal static void Mature(this Drift field)
    {
        var surfaces = field.Surfaces;
        for (int i = 0; i < 500; i++)
        {
            foreach (var s in surfaces.Edges)
                s.Refill(.1);
            if (surfaces.Visible)
                surfaces.Rim.Refill(.1);
            surfaces.Floor.Refill(.1);
        }
    }

    static void Preview()
    {
        var d = new Drift(760, 220) { Sky = { Automatic = false } };
        d.Surfaces.Track(new Rect(37, 156, 686, 64));
        d.Mature();
        for (int i = 0; i < 88; i++)
            d.Step(.016, 680 - i * 4, 150);
        for (int i = 0; i < 38; i++)
            d.Step(.016, 220, 50);
        d.Plane.Balls.Add(
            new Snowball
            {
                x = 565,
                y = 136,
                r = 19,
                bed = d.Surfaces.Rim,
            }
        );
        d.Measure(new Size(760, 220));
        d.Arrange(new Rect(0, 0, 760, 220));
        var target = new RenderTargetBitmap(1140, 330, 144, 144, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var c = bg.RenderOpen())
        {
            c.DrawRectangle(Paint(255, 25, 25, 25), null, new Rect(0, 0, 760, 220));
            c.DrawRoundedRectangle(
                Paint(255, 50, 50, 50),
                null,
                new Rect(37, 156, 686, 75),
                18,
                18
            );
        }
        target.Render(bg);
        target.Render(d);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using (var stream = File.Create("snow6.png"))
            png.Save(stream);
    }

    static void TestSolarPickup()
    {
        const double tick = 1.0 / 60;
        double[] losses = new double[3];
        double[] offsets = { 0, 76, 360 };
        for (int n = 0; n < offsets.Length; n++)
        {
            var scene = new Drift(1280, 672) { Sky = { Automatic = false } };
            scene.StartSun();
            scene.AdvanceWeather(scene.Sky.DayLength * .5, 0, 0);
            scene.Enter(
                new Flight
                {
                    y = (float)((scene.Sky.SunY + offsets[n]) / scene.SceneHeight),
                    vx = 244,
                    r = 25,
                    z = .5f,
                }
            );
            var ball = scene.Plane.Balls[0];
            ball.x = scene.Sky.SunX;
            ball.y = scene.Sky.SunY + offsets[n];
            ball.body.SetTransform(Vec(ball.x, ball.y), 0);
            ball.body.LinearVelocity = PhysicsVector.Zero;
            scene.Grab(ball, new Point(ball.x, ball.y));
            for (int i = 0; i < 30; i++)
            {
                var target = new Point(scene.Sky.SunX, scene.Sky.SunY + offsets[n]);
                scene.Drag(target, tick);
                scene.Step(tick, target.X, target.Y);
            }
            losses[n] = 25 - ball.r;
            if (
                scene.Held != ball
                || !scene.Plane.Gesture.HasJoint
                || Math.Abs(ball.fitted - ball.r) > .23
            )
                throw new Exception("drag fixture during solar thaw");
            if (n == 0)
            {
                double start = ball.r;
                for (int i = 0; i < 30; i++)
                {
                    scene.Drag(new Point(scene.Sky.SunX, scene.Sky.SunY + 360), tick);
                    scene.Step(tick, scene.Sky.SunX, scene.Sky.SunY + 360);
                }
                if (scene.Held == null || ball.r < start - 5 || ball.r >= start)
                    throw new Exception("moving away");
            }
            scene.Release();
        }
        if (
            losses[0] < 13.8
            || losses[0] < 6 * losses[2]
            || losses[1] >= losses[0]
            || losses[1] <= losses[2]
            || Math.Abs(losses[2] - 2.02) > .01
        )
            throw new Exception("2D radiant falloff");
        Console.WriteLine(
            "PASS held radius lost in 0.5 s: contact {0:F2}, nearby {1:F2}, far below {2:F2}",
            losses[0],
            losses[1],
            losses[2]
        );
        foreach (int fps in new[] { 30, 60, 120 })
        {
            var scene = new Drift(1280, 672) { Sky = { Automatic = false } };
            scene.StartSun();
            scene.AdvanceWeather(scene.Sky.DayLength * .5, 0, 0);
            var ball = new Snowball
            {
                x = scene.Sky.SunX,
                y = scene.Sky.SunY,
                r = 25,
            };
            scene.Plane.Balls.Add(ball);
            scene.Grab(ball, new Point(ball.x + 9, ball.y + 5));
            double dt = 1.0 / fps,
                t = 0;
            while (scene.Held != null && t < 2)
            {
                scene.Drag(new Point(scene.Sky.SunX, scene.Sky.SunY), dt);
                scene.Step(dt, scene.Sky.SunX, scene.Sky.SunY);
                t += dt;
            }
            if (
                t < .83
                || t > .91
                || scene.Held != null
                || scene.Plane.Gesture.HasJoint
                || ball.body != null
                || scene.Plane.Balls.Count != 0
                || scene.Plane.Debris.Pieces.Count != 0
                || scene.Plane.Debris.Breaks != 0
            )
                throw new Exception("melted ball still attached");
            scene.Release();
            scene.StopWeather();
            var next = new Snowball
            {
                x = scene.Sky.SunX,
                y = 100,
                r = 25,
            };
            scene.Plane.Balls.Add(next);
            scene.Grab(next, new Point(next.x, next.y));
            for (int i = 0; i < fps; i++)
                scene.Step(dt, 30, 40);
            if (scene.Held != next || next.r != 25)
                throw new Exception("fresh grab without sun");
            scene.Release();
            Console.WriteLine(
                "PASS complete melt {0} fps in {1:F3} s, clean release and re-grab",
                fps,
                t
            );
        }
    }

    public static void Test()
    {
        HibernateChecks.Measure();
        Preview();
        Console.WriteLine("Solver {0}, 180 Hz", typeof(Dynamics.World).Assembly.GetName().FullName);
        var sim = new Drift(1280, 672) { Sky = { Automatic = false } };
        var front = new Pane { id = (IntPtr)1, bounds = new Rect(350, 110, 300, 350) };
        var back = new Pane { id = (IntPtr)2, bounds = new Rect(200, 195, 700, 80) };
        var low = new Pane { id = (IntPtr)3, bounds = new Rect(50, 290, 1050, 120) };
        sim.Windows(new List<Pane> { front, back, low });
        if (
            sim.Surfaces.WindowsByHandle[back.id].Open(450)
            || !sim.Surfaces.WindowsByHandle[back.id].Open(700)
        )
            throw new Exception("overlap");
        var drop = new Snowball
        {
            x = 646,
            y = 96,
            r = 13,
            v = 188,
            bed = sim.Surfaces.WindowsByHandle[front.id],
        };
        sim.Plane.Balls.Add(drop);
        sim.Plane.Evolve(1.7);
        if (drop.bed != sim.Surfaces.WindowsByHandle[back.id])
            throw new Exception("cascade 1 x=" + drop.x + " y=" + drop.y);
        drop.x = 895;
        drop.body.SetTransform(Vec(895, drop.y), (float)drop.angle);
        drop.body.LinearVelocity = Vec(130, 0);
        sim.Plane.Evolve(1.6);
        if (drop.bed != sim.Surfaces.WindowsByHandle[low.id])
            throw new Exception("cascade 2");
        if (sim.Plane.StepsTaken != 594 || sim.Plane.Contacts.ContactsSeen == 0)
            throw new Exception("solver participation");
        Console.WriteLine("PASS partial occlusion and two ledge drops");
        var collide = new Drift(900, 650);
        var one = new Snowball
        {
            x = 160,
            y = 300,
            r = 16,
            v = 120,
        };
        var two = new Snowball
        {
            x = 200,
            y = 300,
            r = 16,
            v = -120,
        };
        collide.Plane.Balls.Add(one);
        collide.Plane.Balls.Add(two);
        collide.Plane.Evolve(.06);
        if (one.v >= 0 || two.v <= 0 || collide.Plane.Balls.Count != 2)
            throw new Exception("bounce");
        var merge = new Drift(900, 650);
        var tiny = new Snowball
        {
            x = 160,
            y = 300,
            r = 13,
            v = 120,
        };
        var large = new Snowball
        {
            x = 201,
            y = 300,
            r = 25,
            v = -120,
        };
        double total = tiny.Mass + large.Mass;
        merge.Plane.Balls.Add(tiny);
        merge.Plane.Balls.Add(large);
        merge.Plane.Evolve(.05);
        if (
            merge.Plane.Balls.Count != 1
            || large.joining != tiny
            || large.blend < .65
            || Math.Abs(large.Mass - total) > .0001
        )
            throw new Exception("merge");
        merge.Plane.Evolve(.40);
        if (large.joining != null || tiny.body != null)
            throw new Exception("join release");
        Console.WriteLine("PASS momentum, unequal merge, volume, joint cleanup");
        foreach (double interval in new double[] { .016, .033, .065 })
        {
            var flight = new Drift(1280, 672);
            var projectile = new Snowball
            {
                x = 220,
                y = 470,
                r = 19,
                v = 400,
                u = -610,
            };
            flight.Plane.Balls.Add(projectile);
            double t = 0;
            while (t < .71)
            {
                flight.Step(interval, 80, 80);
                t += interval;
                if (
                    Math.Abs(projectile.x - 220 - 400 * t) > 6
                    || Math.Abs(projectile.y - (470 - 610 * t + 710 * t * t)) > 7
                )
                    throw new Exception("trajectory");
            }
            while (t < 1.45 && flight.Plane.Balls.Count > 0)
            {
                flight.Step(interval, 80, 80);
                t += interval;
            }
            if (flight.Plane.Debris.Pieces.Count == 0 || flight.Plane.Balls.Count != 0)
                throw new Exception("fast throw");
            Console.WriteLine("PASS arc and burst dt=" + interval);
        }
        var desk = new Drift(1280, 672) { Sky = { Automatic = false } };
        var popup = new Pane
        {
            id = (IntPtr)88,
            preview = true,
            bounds = new Rect(270, 490, 216, 175),
        };
        if (!Pane.Thumbnail("Xaml_WindowedPopupClass", true, popup.bounds, 672))
            throw new Exception("popup filter");
        desk.Windows(new List<Pane> { popup });
        desk.Surfaces.Track(new Rect(220, 542, 810, 112));
        var fresh = desk.Surfaces.WindowsByHandle[popup.id];
        double lastDepth = -1;
        for (int n = 0; n <= 1800; n++)
        {
            if (n == 0 || n == 30 || n == 120 || n == 300 || n == 600 || n == 1800)
            {
                double avg = 0,
                    composer = 0;
                int empty = 0;
                for (int i = 0; i <= 320; i++)
                {
                    avg += fresh.snow[i] / 321;
                    composer += desk.Surfaces.Rim.snow[i] / 321;
                    if (fresh.snow[i] == 0)
                        empty++;
                }
                Console.WriteLine(
                    "t={0:F1}s popup={1:F2} input={2:F2} bare={3}",
                    n / 60.0,
                    avg,
                    composer,
                    empty
                );
                if (
                    avg < lastDepth
                    || n == 0 && avg != 0
                    || n == 30 && (empty == 0 || empty == 321)
                    || n == 120 && (avg < 1 || avg > 7)
                    || n == 1800 && avg < 10
                )
                    throw new Exception("deposition");
                lastDepth = avg;
            }
            desk.Step(1.0 / 60, 0, 0);
        }
        if (desk.Surfaces.Rim.Open(385) || !desk.Surfaces.Rim.Open(670))
            throw new Exception("popup overlap");
        for (int i = 0; i < 24; i++)
            desk.Step(.016, 300 + i * 4, 485);
        if (
            desk.Plane.Balls.Count == 0
            || desk.Plane.Balls[0].bed != desk.Surfaces.WindowsByHandle[popup.id]
        )
            throw new Exception("thumbnail snow");
        desk.Windows(new List<Pane>());
        desk.Surfaces.Track(new Rect(220, 542, 810, 112));
        if (
            desk.Surfaces.Edges.Count > 0
            || desk.Plane.Balls[0].bed != null
            || !desk.Surfaces.Rim.Open(385)
        )
            throw new Exception("popup cleanup");
        Console.WriteLine("PASS shell thumbnail, input clipping, removal");
        var switching = new Drift(1280, 672);
        var area = new Rect(140, 500, 730, 140);
        switching.TrackSurface((IntPtr)78, area);
        switching.Mature();
        switching.TrackSurface((IntPtr)81, area);
        if (switching.Surfaces.Rim.snow[90] != 0)
            throw new Exception("instant transfer");
        switching.TrackSurface((IntPtr)78, area);
        if (switching.Surfaces.Rim.snow[90] < 9)
            throw new Exception("lost previous snow");
        var sky = new Drift(1280, 672);
        var high = new Snowball
        {
            x = 250,
            y = 230,
            u = -930,
            r = 20,
        };
        sky.Plane.Balls.Add(high);
        for (int i = 0; i < 34; i++)
            sky.Step(.015, 100, 600);
        if (high.y >= 0 || high.u >= 0)
            throw new Exception("ceiling reversal");
        for (int i = 0; i < 40; i++)
            sky.Step(.015, 100, 600);
        if (high.y < 0 || high.u <= 0)
            throw new Exception("reentry");
        Console.WriteLine("PASS independent browser snow and projectile above screen");
        var roof = new Drift(1280, 672);
        var fullPane = new Pane { id = (IntPtr)99, bounds = new Rect(0, 0, 1280, 672) };
        var obscured = new Pane { id = (IntPtr)98, bounds = new Rect(60, 215, 850, 220) };
        roof.Windows(new List<Pane> { fullPane, obscured });
        if (
            roof.Surfaces.Edges.Count != 0
            || roof.Surfaces.WindowsByHandle.ContainsKey(fullPane.id)
        )
            throw new Exception("full screen edge");
        fullPane.bounds = new Rect(0, 0, 1050, 400);
        fullPane.maximized = true;
        roof.Windows(new List<Pane> { fullPane });
        if (roof.Surfaces.Edges.Count != 0)
            throw new Exception("zoomed frame");
        fullPane.maximized = false;
        roof.Windows(new List<Pane> { fullPane });
        if (roof.Surfaces.Edges.Count != 1)
            throw new Exception("restored frame");
        Console.WriteLine(
            "PASS maximized and borderless top suppression, occlusion and restored window"
        );
        roof.Surfaces.Track(new Rect(160, 490, 980, 140));
        roof.Mature();
        for (int i = 0; i < 36; i++)
            roof.Step(.016, 450 + i * 4, 5);
        if (roof.Plane.Balls.Count != 1)
            throw new Exception("roof roll");
        var falling = roof.Plane.Balls[0];
        for (int i = 0; i < 20; i++)
            roof.Step(.016, 600, 100);
        if (falling.y < 40 || falling.bed != null)
            throw new Exception("ceiling");
        for (int i = 0; i < 90; i++)
            roof.Step(.016, 600, 100);
        if (roof.Plane.Debris.Breaks != 1 || roof.Plane.Debris.Returned <= 0)
            throw new Exception("roof burst");
        Console.WriteLine("PASS ceiling detachment and high drop fragmentation");

        // Boundary cases use a dry bed so that snowfall cannot hide any
        // transfer error. Velocity is checked on both sides of the threshold.
        foreach (double radius in new[] { 10.0, 20, 30, 43 })
        {
            foreach (double under in new[] { 0.0, 20.0, 50.0 })
            {
                double critical = CriticalSpeed(radius, under),
                    dropHeight = critical * critical / (2 * Gravity);
                Console.WriteLine(
                    "r={0} bed={1} threshold={2:F1} height={3:F1}",
                    radius,
                    under,
                    critical,
                    dropHeight
                );
                foreach (int sign in new[] { -1, 1 })
                {
                    var world = new Drift(900, 650) { Sky = { Automatic = false } };
                    for (int j = 0; j <= 320; j++)
                        world.Surfaces.Floor.snow[j] = under;
                    var q = new Snowball { x = 445, r = radius };
                    q.y = Surface(world.Surfaces.Floor, q.x, 0) - q.r - dropHeight - sign * 8;
                    double start = world.Surfaces.Floor.Total() + q.Mass;
                    world.Plane.Balls.Add(q);
                    world.Plane.Evolve(3.0);
                    if ((sign > 0) != (world.Plane.Debris.Breaks == 1))
                        throw new Exception("threshold: " + radius + "/" + under + "/" + sign);
                    if (sign < 0 && (q.bed != world.Surfaces.Floor || Math.Abs(q.u) > .1))
                        throw new Exception("rest");
                    double after =
                        world.Surfaces.Floor.Total() + (world.Plane.Balls.Count == 0 ? 0 : q.Mass);
                    if (world.Plane.Debris.Pieces.Count > 0 || Math.Abs(start - after) > 1e-5)
                        throw new Exception("material transfer");
                }
            }
        }
        var dry = new Drift(1000, 680) { Sky = { Automatic = false } };
        dry.Windows(
            new List<Pane>
            {
                new Pane { id = (IntPtr)74, bounds = new Rect(320, 374, 200, 100) },
            }
        );
        var deck = dry.Surfaces.WindowsByHandle[(IntPtr)74];
        var big = new Snowball
        {
            x = 500,
            y = 65,
            r = 32,
            v = 18,
            loose = 706,
        };
        double starting = big.Mass;
        dry.Plane.Balls.Add(big);
        for (int i = 0; i < 620; i++)
        {
            dry.Plane.Evolve(.005);
            double live = deck.Total() + dry.Surfaces.Floor.Total();
            foreach (var z in dry.Plane.Debris.Pieces)
                live += z.volume;
            foreach (var z in dry.Plane.Balls)
                live += z.Mass;
            if (Math.Abs(live - starting) > 1e-5)
                throw new Exception("in-flight loss");
        }
        Console.WriteLine(
            "PASS split: total {0:F3}, upper {1:F3}, lower {2:F3}, recovered {3:F3}",
            starting,
            deck.Total(),
            dry.Surfaces.Floor.Total(),
            dry.Plane.Debris.Returned
        );
        if (
            dry.Plane.Debris.Breaks != 1
            || dry.Plane.Debris.Pieces.Count != 0
            || deck.Total() < 10
            || dry.Surfaces.Floor.Total() < 10
        )
            throw new Exception("debris split");
        double balance = dry.Surfaces.Floor.Total();
        var collected = new Snowball { x = 295, r = 1.8 };
        balance += collected.Mass;
        for (int i = 0; i < 380; i++)
            dry.Surfaces.Floor.Gather(collected, 296 + i);
        if (
            collected.loose < 10
            || Math.Abs(balance - dry.Surfaces.Floor.Total() - collected.Mass) > .00001
        )
            throw new Exception("roll picked up too much");
        Console.WriteLine("PASS recollected {0:F2} from fragments", collected.loose);
        // A wall burst on a full bank must not lift a ball in a distant rut.
        var bank = new SnowSurface(1600, 840);
        for (int i = 0; i <= 320; i++)
            bank.snow[i] = 64;
        bank.snow[112] = 20;
        double beforeImpact = bank.Total();
        bank.Deposit(1450, Volume(46), 26);
        if (bank.snow[112] != 20 || Math.Abs(bank.Total() - beforeImpact - Volume(46)) > .0001)
            throw new Exception("nonlocal snow deposit");
        var control = new SnowSurface(1600, 840);
        Array.Copy(bank.snow, control.snow, 321);
        for (int i = 0; i < 40; i++)
        {
            bank.Refill(.01);
            control.Refill(.01);
        }
        if (Math.Abs(bank.snow[112] - control.snow[112]) > .0001)
            throw new Exception("packed snow teleported on refill");
        Console.WriteLine("PASS saturated wall burst stays local and preserves volume");
        var full = new SnowSurface(225, 648);
        for (int i = 0; i <= 320; i++)
            full.snow[i] = 64;
        double limitStart = full.Total();
        full.Deposit(73, 32222, 14);
        full.Refill(.1);
        if (Math.Abs(full.Total() - limitStart - 32222) > .0001)
            throw new Exception("overflow");
        var squallTest = new Drift(1280, 672) { Sky = { Automatic = false } };
        squallTest.Sky.StartStorm(330, 670);
        for (int i = 0; i < 470; i++)
            squallTest.Step(.025, 0, 0);
        double near = 0,
            far = 0,
            peak = 0;
        for (int i = 0; i <= 320; i++)
        {
            double val = squallTest.Surfaces.Floor.snow[i];
            if (i >= 68 && i < 98)
                near += val / 30;
            if (i >= 258 && i < 288)
                far += val / 30;
            peak = Math.Max(peak, val);
        }
        Console.WriteLine("PASS weather near={0:F2} far={1:F2} peak={2:F2}", near, far, peak);
        if (near < far * 1.8 || peak > 64.0001)
            throw new Exception("storm");
        var shot = new Drift(1280, 672) { Sky = { Automatic = false } };
        var lower = new Snowball
        {
            x = 500,
            y = 640,
            bed = shot.Surfaces.Floor,
            r = 30,
        };
        shot.Plane.Balls.Add(lower);
        shot.Plane.Balls.Add(
            new Snowball
            {
                x = 500,
                y = 598,
                r = 13,
                u = 970,
            }
        );
        shot.Plane.Evolve(.016);
        if (
            shot.Plane.Debris.Breaks != 1
            || shot.Plane.Balls.Count != 1
            || shot.Plane.Debris.Pieces.Count == 0
        )
            throw new Exception("air collision");
        Console.WriteLine("PASS high speed impact into another ball");

        double old = deck.Total();
        deck.MoveTo(306, deck.y, 115, dry);
        double changed = deck.Total();
        foreach (var fragment in dry.Plane.Debris.Pieces)
            changed += fragment.volume;
        deck.MoveTo(306, deck.y, 211, dry);
        double widened = deck.Total();
        foreach (var fragment in dry.Plane.Debris.Pieces)
            widened += fragment.volume;
        if (
            Math.Abs(old - changed) > .0001
            || Math.Abs(changed - widened) > .0001
            || deck.snow[318] != 0
        )
            throw new Exception("window scaling");
        Console.WriteLine("PASS resize preserves mass and keeps the new edge bare");

        foreach (int direction in new int[] { -1, 1 })
        {
            serial = 17;
            var d = new Drift(1280, 672) { Sky = { Automatic = false } };
            d.Surfaces.Track(new Rect(250, 610, 780, 60));
            d.Mature();
            for (int i = 0; i < 70; i++)
                d.Step(1.0 / 60, 640 + direction * (149 + i * 5), 605);
            if (d.Plane.Balls.Count != 1)
                throw new Exception("multiple seeds: " + d.Plane.Balls.Count);
            var q = d.Plane.Balls[0];
            Console.WriteLine(
                "drop sample: x={0:F1} y={1:F1} r={2:F1} vy={3:F1} on floor={4}",
                q.x,
                q.y,
                q.r,
                q.u,
                q.bed == d.Surfaces.Floor
            );
            if (q.r < 14 || q.y < 603 || q.bed == d.Surfaces.Rim)
                throw new Exception("near edge " + direction + " y=" + q.y);
            for (int i = 0; i < 90; i++)
                d.Step(1.0 / 60, 120, 150);
            if (q.bed != d.Surfaces.Floor || d.Hit(new Point(q.x, q.y)) != q)
                throw new Exception("pick");
            double x = q.x,
                y = q.y;
            d.Grab(q, new Point(x, y));
            for (int i = 0; i < 18; i++)
            {
                d.Drag(new Point(x, y - 2), .016);
                d.Plane.Evolve(.016);
            }
            d.Release();
            d.Plane.Evolve(.32);
            if (q.bed != d.Surfaces.Floor || d.Plane.Debris.Breaks != 0)
                throw new Exception("gentle");
            x = q.x;
            y = q.y;
            d.Grab(q, new Point(x, y));
            for (int i = 0; i < 9; i++)
            {
                d.Drag(new Point(x, y - (i + 1) * 15), .02);
                d.Plane.Evolve(.02);
            }
            d.Release();
            if (q.u > -420 || d.Plane.Gesture.HasJoint || q.y >= y - 70)
                throw new Exception("launch");
            d.Plane.Evolve(2.65);
            if (
                d.Plane.Debris.Breaks != 1
                || d.Plane.Balls.Count > 0
                || d.Plane.Debris.Pieces.Count > 0
                || Math.Abs(d.Plane.Debris.Released - d.Plane.Debris.Returned) > .001
            )
                throw new Exception("throw burst and recover");
            Console.WriteLine(
                "PASS roll across edge {0}, shallow fall, pickup, gentle release, throw and recover",
                direction
            );
        }
        var narrow = new Drift(1000, 680) { Sky = { Automatic = false } };
        narrow.Surfaces.Track(new Rect(130, 620, 790, 60));
        narrow.Plane.Balls.Add(
            new Snowball
            {
                x = 535,
                y = 648,
                r = 30,
                bed = narrow.Surfaces.Floor,
            }
        );
        narrow.Plane.Balls.Add(
            new Snowball
            {
                x = 506,
                y = 589,
                r = 29,
                bed = narrow.Surfaces.Rim,
            }
        );
        for (int k = 0; k < 280; k++)
        {
            narrow.Plane.Evolve(.017);
            if (
                narrow.Plane.Balls.Count != 2
                || narrow.Plane.Balls[0].y < 640
                || narrow.Plane.Balls[1].y > 601
                || Math.Abs(narrow.Plane.Balls[1].v) > 320
            )
                throw new Exception("gap launched");
        }
        Console.WriteLine("PASS tight gap without piercing or launch");
        var crowded = new Drift(1200, 680) { Sky = { Automatic = false } };
        double qty = 0;
        for (int i = 0; i < 18; i++)
        {
            var snowball = new Snowball
            {
                x = 72 + i * 61,
                r = 15 + i % 5,
                y = 111 + i % 7 * 12,
                v = i % 2 == 0 ? 38 : -38,
            };
            qty += snowball.Mass;
            crowded.Plane.Balls.Add(snowball);
        }
        int peakN = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 190; i++)
        {
            crowded.Plane.Evolve(1.0 / 60);
            peakN = Math.Max(peakN, crowded.Plane.Debris.Pieces.Count);
            foreach (var q in crowded.Plane.Debris.Pieces)
                if (double.IsNaN(q.x) || double.IsNaN(q.y))
                    throw new Exception("NaN");
        }
        Console.WriteLine(
            "stress {0} broken, {1} live {2} left, {3} on floor, expected {4}",
            crowded.Plane.Debris.Breaks,
            crowded.Plane.Balls.Count,
            crowded.Plane.Debris.Pieces.Count,
            crowded.Surfaces.Floor.Total(),
            qty
        );
        foreach (var survivor in crowded.Plane.Balls)
            Console.WriteLine(
                "live={0:F2},{1:F2} speed={2:F1}/{3:F1} r={4:F2}",
                survivor.x,
                survivor.y,
                survivor.u,
                survivor.v,
                survivor.r
            );
        if (
            crowded.Plane.Contacts.Fusions != 2
            || crowded.Plane.Debris.Breaks != 16
            || crowded.Plane.Balls.Count != 0
            || crowded.Plane.Debris.Pieces.Count != 0
            || Math.Abs(qty - crowded.Surfaces.Floor.Total()) > .01
        )
            throw new Exception("stress");
        Console.WriteLine(
            "PASS 18 simultaneous drops, 2 fusions, 16 breaks, {0} fragments at peak, steps took {1} ms",
            peakN,
            clock.ElapsedMilliseconds
        );
        serial = 5;
        var seasons = new Drift(1280, 672);
        seasons.TrackSurface((IntPtr)77, new Rect(145, 498, 818, 80));
        seasons.Mature();
        var hidden = seasons.Surfaces.Rim;
        seasons.TrackSurface((IntPtr)87, new Rect(145, 498, 818, 80));
        seasons.Sky.StartStorm(483, 490);
        int gusts = 0,
            days = 0;
        bool lastGust = false,
            lastSun = false;
        double snowAtEnd = 0,
            peakAir = 0;
        for (int i = 0; i < 2820; i++)
        {
            seasons.Step(1.0 / 60, -100, -100);
            if (seasons.Sky.Gust > 0 && !lastGust)
                gusts++;
            if (seasons.Sky.Heat > 0 && !lastSun)
                days++;
            lastGust = seasons.Sky.Gust > 0;
            lastSun = seasons.Sky.Heat > 0;
            if (lastGust && lastSun)
                throw new Exception("overlapping sun and storm");
            if (seasons.Renderer.PowderCount > 0)
                peakAir = Math.Max(peakAir, seasons.Renderer.PowderCount);
            if (i == 855)
                snowAtEnd = seasons.Surfaces.Floor.Total();
            if (
                i == 1000
                && (
                    seasons.Surfaces.Floor.Total() >= snowAtEnd
                    || seasons.Surfaces.Floor.Total() < 1000
                )
            )
                throw new Exception("abrupt thaw");
            if (
                i == 2010
                && (
                    hidden.Total() > .01
                    || seasons.Surfaces.Floor.Total() > .01
                    || seasons.Surfaces.Rim.Total() > .01
                )
            )
                throw new Exception("uncleared");
        }
        if (gusts != 2 || days != 1 || peakAir < 900 || seasons.Surfaces.Floor.Total() < 500)
            throw new Exception("cycle");
        seasons.StartSun();
        seasons.Step(.065, 10, 10);
        if (seasons.Sky.Heat <= 0 || seasons.Sky.Gust != 0 || seasons.Snowfall.Squall.Count != 0)
            throw new Exception("sun");
        seasons.StopWeather();
        seasons.Sky.Automatic = false;
        seasons.TargetStorm();
        for (int i = 0; i < 62; i++)
            seasons.Step(.05, 712, 280);
        if (seasons.Sky.StormX != 712 || seasons.Sky.StormY != 280 || seasons.Sky.Gust <= 0)
            throw new Exception("targeted storm");
        Console.WriteLine(
            "PASS storm, progressive sun, hidden snow thaw, regrowth, manual sun and aimed storm"
        );
        foreach (bool strong in new[] { false, true })
        {
            serial = 27;
            var windtest = new Drift(1280, 672) { Sky = { Automatic = false, Strong = strong } };
            windtest.Windows(
                new List<Pane>
                {
                    new Pane { id = (IntPtr)59, bounds = new Rect(101, 370, 310, 90) },
                }
            );
            windtest.Surfaces.Track(new Rect(240, 562, 760, 110));
            windtest.Sky.StartStorm(432, 560);
            for (int i = 1; i <= 840; i++)
            {
                windtest.Step(1.0 / 60, 80, 125);
                if (i % 120 == 0)
                {
                    Console.WriteLine(
                        "snow {0} {1} {2:R} {3:R} {4:R}",
                        strong,
                        i,
                        windtest.Surfaces.Floor.Total(),
                        windtest.Surfaces.Rim.Total(),
                        windtest.Surfaces.Edges[0].Total()
                    );
                }
            }
        }
        TestSolarPickup();
        WeatherChecks.TestWeatherSwitches();
        MotionChecks.VerifyMotion();
        MotionChecks.VerifyFling();
        PhysicsChecks.TestContact();
        WaterChecks.TestWaterPhysics();
        WaterChecks.TestWater();
        Volume3.Verify();
        VolumeChecks.VerifyDesktop();
        VolumeLab.Verify();
        ArrivalChecks.Verify();
        LinkChecks.VerifyLinks();
        PhoneChecks.VerifyPhones();
        var deskPreview = new WeatherDesk(new Tuning(), delegate { }, delegate(string name) { });
        deskPreview.VerifySwitch();
        deskPreview.VerifyWeatherControls();
        deskPreview.VerifyTiltControls();
        for (int page = 0; page < 6; page++)
            deskPreview.Snapshot(page, "panel" + page + ".png");
        deskPreview.VerifyLinkLayout();
        deskPreview.Close();
        WeatherDesk.VerifyEnglish();
        Console.WriteLine("PASS complete");
    }
}
