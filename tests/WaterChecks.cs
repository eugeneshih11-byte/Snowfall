using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using static SnowPhysics;

internal static class WaterChecks
{
    internal static void TestWater()
    {
        foreach (int fps in new[] { 24, 60, 120 })
        {
            var scene = new Drift(1280, 672)
            {
                Sky = { Automatic = false },
                OutletHeight = fps == 60 ? 48 : 0,
            };
            scene.Surfaces.Track(new Rect(106, 304, 942, 112));
            scene.Windows(
                new List<Pane>
                {
                    new Pane { id = (IntPtr)29, bounds = new Rect(86, 465, 980, 84) },
                }
            );
            scene.Mature();
            scene.StartSun();
            var q = new Snowball
            {
                x = 472,
                y = 105,
                r = 24,
                loose = 492,
            };
            scene.Plane.Balls.Add(q);
            scene.Grab(q, new Point(q.x, q.y));
            double initial =
                q.Mass
                + scene.Surfaces.Floor.Total()
                + scene.Surfaces.Edges[0].Total()
                + scene.Surfaces.Rim.Total();
            double peak = 0;
            for (int k = 0; k < fps * 20; k++)
            {
                scene.Step(1.0 / fps, -80, -80);
                double remain =
                    scene.Surfaces.Floor.Total()
                    + scene.Surfaces.Edges[0].Total()
                    + scene.Surfaces.Rim.Total();
                if (scene.Plane.Balls.Contains(q))
                    remain += q.Mass;
                double moving = scene.Water.InTransit();
                peak = Math.Max(peak, moving);
                if (
                    Math.Abs(initial - remain - scene.Water.Generated) > .001
                    || Math.Abs(
                        scene.Water.Generated - moving - scene.Water.West - scene.Water.East
                    ) > .001
                )
                    throw new Exception(
                        "water budget " + k + " " + (initial - remain - scene.Water.Generated)
                    );
            }
            if (
                scene.Water.CaughtDrops < 5
                || scene.Water.DripCount < 50
                || peak < 15000
                || scene.Water.West < initial * .15
                || scene.Water.East < initial * .15
                || Math.Abs(scene.Water.West + scene.Water.East - initial) > .01
                || scene.Water.InTransit() > .01
            )
                throw new Exception(
                    "outlet or pool "
                        + scene.Water.West
                        + " "
                        + scene.Water.East
                        + " "
                        + scene.Water.InTransit()
                );
            Console.WriteLine(
                "PASS runoff {0} fps, {1} drops, {2} landed on lower windows, total {3:F2} left {4:F2} right {5:F2}",
                fps,
                scene.Water.DripCount,
                scene.Water.CaughtDrops,
                initial,
                scene.Water.West,
                scene.Water.East
            );
        }
        var off = new Drift(1200, 680) { Sky = { Automatic = false } };
        off.Settings.Set("settle", 0);
        off.Settings.Set("flakes", 240);
        off.Configure();
        off.Sky.StartStorm(225, 300);
        for (int n = 0; n < 500; n++)
            off.Step(.02, 100, 10);
        if (off.Surfaces.Floor.Total() != 0)
            throw new Exception("disabled accumulation");
        off.Settings.Set("gravity", 165);
        off.Settings.Set("flow", 650);
        off.Settings.Set("auto", 0);
        off.Configure();
        off.StartSun();
        if (
            Math.Abs(off.Plane.Bodies.World.Gravity.Y * Scale - Gravity * 1.65) > .01
            || off.Water.FlowSpeed != 650
            || off.Sky.Automatic
        )
            throw new Exception("live change");
        var center = new Drift(1000, 500);
        center.Water.MeltOn(center.Surfaces.Floor, 500, 5000);
        center.Water.Flow(.02);
        if (center.Water.East != 0 || center.Water.West != 0 || center.Water.InTransit() < 4999)
            throw new Exception("premature exit");
        for (int n = 0; n < 300; n++)
            center.Water.Flow(.02);
        if (
            Math.Abs(center.Water.East - 2500) > .0001
            || Math.Abs(center.Water.West - 2500) > .0001
        )
            throw new Exception("asymmetric");
        Console.WriteLine(
            "PASS accumulation switch, live gravity, independent flow and two outlets"
        );
        string temp = Path.Combine(Environment.CurrentDirectory, "settings-test11.ini");
        try
        {
            var t = new Tuning();
            foreach (var entry in Tuning.Options)
                t.Set(entry.key, entry.max);
            if (!t.Save(temp))
                throw new Exception("settings create");
            var round = Tuning.Read(temp);
            foreach (var entry in Tuning.Options)
                if (round[entry.key] != entry.max)
                    throw new Exception(entry.key);
            round.Reset(2);
            if (round["height"] != 120 || round["flow"] != 260 || !round.Save(temp))
                throw new Exception("page reset");
            File.AppendAllText(temp, "flow=-9999\nheight=9999\nunknown=20\ncalm=oops\n");
            round = Tuning.Read(temp);
            if (round["flow"] != 70 || round["height"] != 120 || round["calm"] != 90)
                throw new Exception("range validation");
            if (!round.Is("volume"))
                throw new Exception("3D setting lost");
            round.Set("volume", 0);
            if (!round.Save(temp) || Tuning.Read(temp).Is("volume"))
                throw new Exception("2D setting lost");
            Console.WriteLine(
                "PASS {0} settings saved, loaded, reset per page and range checked",
                Tuning.Options.Length
            );
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    internal static void TestWaterPhysics()
    {
        var sponge = new Drift(960, 515) { Sky = { Automatic = false } };
        for (int j = 0; j <= 320; j++)
            sponge.Surfaces.Floor.snow[j] = 24;
        for (int j = 112; j <= 208; j++)
            sponge.Water.MeltOn(sponge.Surfaces.Floor, j * 3, 92);
        for (int k = 0; k < 16; k++)
            sponge.Water.Flow(.016);
        double heldWater = 0;
        for (int i = 0; i <= 320; i++)
            heldWater += sponge.Water.Soaked[i];
        if (
            heldWater < sponge.Water.Generated * .72
            || Math.Abs(
                sponge.Water.Generated
                    - sponge.Water.InTransit()
                    - sponge.Water.West
                    - sponge.Water.East
            ) > .0001
        )
            throw new Exception("porosity " + heldWater);
        Console.WriteLine(
            "PASS pore absorption {0:F1}% after 0.256 s",
            100 * heldWater / sponge.Water.Generated
        );
        foreach (int dir in new[] { -1, 1 })
        {
            var basin = new Drift(960, 515) { Sky = { Automatic = false }, OutletHeight = 45 };
            for (int j = 106; j <= 124; j++)
                basin.Surfaces.Floor.snow[j] = basin.Surfaces.Floor.snow[320 - j] = 38;
            for (int j = 128; j <= 192; j++)
                basin.Water.MeltOn(basin.Surfaces.Floor, j * 3, basin.Water.LiquidUnit * 10);
            for (int k = 0; k < 80; k++)
                basin.Water.Flow(.018);
            double contained = 0;
            for (int j = 115; j <= 205; j++)
                contained += basin.Water.Pond[j];
            if (contained < basin.Water.Generated * .91)
                throw new Exception("leaking dam " + contained / basin.Water.Generated);
            for (int j = 136; j <= 184; j++)
                if (
                    Math.Abs(basin.Water.Head[j] - basin.Water.Head[160]) > 1.2
                    || basin.Water.Head[j] < 7
                )
                    throw new Exception("water climbing banks");
            for (int j = 106; j <= 124; j++)
                basin.Surfaces.Floor.snow[dir < 0 ? j : 320 - j] = 2.25;
            for (int k = 0; k < 320; k++)
                basin.Water.Flow(.018);
            double near = dir > 0 ? basin.Water.East : basin.Water.West,
                far = dir > 0 ? basin.Water.West : basin.Water.East;
            if (near < basin.Water.Generated * .20 || far > near * .10)
                throw new Exception("overtop " + dir + " " + near + " " + far);
            for (int j = 0; j <= 320; j++)
                basin.Surfaces.Floor.snow[j] = 0;
            for (int k = 0; k < 490; k++)
                basin.Water.Flow(.018);
            double remaining = basin.Water.InTransit();
            if (
                Math.Abs(basin.Water.Generated - basin.Water.East - basin.Water.West) > .0001
                || remaining > .0001
            )
                throw new Exception("barrier cleared " + remaining);
            Console.WriteLine(
                "PASS blocked {0:F1}%, lower sill {1} spilled {2:F0}, far side {3:F0}, drained after thaw",
                100 * contained / basin.Water.Generated,
                dir,
                near,
                far
            );
        }
        var pool = new Drift(960, 515) { Sky = { Automatic = false } };
        for (int j = 0; j < Meltwater.CellCount; j++)
            pool.Water.MeltOn(pool.Surfaces.Floor, j * 3, pool.Water.LiquidUnit * 9);
        var q = new Snowball
        {
            x = 480,
            y = 506,
            r = 8,
            u = 300,
        };
        pool.Plane.Balls.Add(q);
        pool.Plane.Bodies.Fit(q);
        pool.Water.UpdateDisplacement();
        if (
            pool.Water.ExcludedDepth[160] < .8
            || Math.Abs(pool.Water.Generated - pool.Water.InTransit()) > .001
        )
            throw new Exception("immersed volume");
        pool.Plane.Evolve(FixedDt);
        if (q.u >= 300 || pool.Water.Velocity[160] >= 0 || pool.Water.Velocity[161] <= 0)
            throw new Exception("water displacement");
        pool.Water.InjectDrop();
        pool.Water.Flow(.02);
        if (
            pool.Water.Splashes < 2
            || pool.Water.DropCount != 2
            || Math.Abs(
                pool.Water.Generated - pool.Water.InTransit() - pool.Water.East - pool.Water.West
            ) > .0001
        )
            throw new Exception("impact");
        Console.WriteLine(
            "PASS immersion drag, displaced liquid, impact ripple, real spray budget"
        );
        foreach (int speed in new[] { 70, 650 })
        {
            var test = new Drift(1230, 680) { Sky = { Automatic = false }, OutletHeight = 60 };
            test.Water.Configure(2.3, speed, true);
            for (int j = 0; j < Meltwater.CellCount; j++)
                test.Surfaces.Floor.snow[j] = Math.Max(0, 20 * Math.Cos(j * .14));
            for (int k = 0; k < 90; k++)
            {
                test.Water.MeltOn(test.Surfaces.Floor, k * 53 % 1230, 7150);
                test.Water.Flow(k % 2 == 0 ? .08 : .007);
                double remain = test.Water.InTransit();
                if (
                    double.IsNaN(remain)
                    || Math.Abs(remain + test.Water.West + test.Water.East - test.Water.Generated)
                        > .0001
                )
                    throw new Exception("large step");
                for (int j = 0; j < Meltwater.CellCount; j++)
                    if (
                        test.Water.Pond[j] < -1e-8
                        || test.Water.Soaked[j] < -1e-8
                        || test.Water.Seep[j] < -1e-8
                    )
                        throw new Exception("negative volume");
            }
        }
        Console.WriteLine(
            "PASS runoff at 70/650, high gravity, variable steps and no negative volumes"
        );
    }
}

internal sealed partial class Meltwater
{
    internal const int CellCount = NWater;
    internal int DropCount => drops.Count;

    internal void UpdateDisplacement() => Displace();

    internal void InjectDrop()
    {
        drops.Add(
            new WaterDrop
            {
                x = 480,
                y = 499,
                amount = 1600,
                r = 2.2,
                vy = 690,
            }
        );
        generated += 1600;
    }

    internal double Generated => generated;
    internal double West => west;
    internal double East => east;
    internal double[] Pond => pond;
    internal double[] Soaked => soaked;
    internal double[] Seep => seep;
    internal double[] Velocity => velocity;
    internal double LiquidUnit => liquidUnit;
    internal double[] Head => head;
    internal int DripCount => dripCount;
    internal int Splashes => splashes;
    internal int CaughtDrops => caughtDrops;
    internal double[] ExcludedDepth => excludedDepth;
    internal double FlowSpeed => flowSpeed;

    internal double InTransit()
    {
        double total = 0;
        foreach (var b in beads.Values)
            total += b.amount;
        foreach (var d in drops)
            total += d.amount;
        foreach (var s in outlets)
            total += s.left + s.right;
        for (int i = 0; i < NWater; i++)
            total += pond[i] + soaked[i] + seep[i];
        return total;
    }
}
