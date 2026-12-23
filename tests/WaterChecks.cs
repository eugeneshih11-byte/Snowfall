using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using static SnowPhysics;

partial class Drift
{
    static void TestWater()
    {
        foreach (int fps in new[] { 24, 60, 120 })
        {
            var scene = new Drift(1280, 672)
            {
                Automatic = false,
                OutletHeight = fps == 60 ? 48 : 0,
            };
            scene.Track(new Rect(106, 304, 942, 112));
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
            scene.balls.Add(q);
            scene.Grab(q, new Point(q.x, q.y));
            double initial =
                q.Mass + scene.floor.Total() + scene.edges[0].Total() + scene.rim.Total();
            double peak = 0;
            for (int k = 0; k < fps * 20; k++)
            {
                scene.Step(1.0 / fps, -80, -80);
                double remain = scene.floor.Total() + scene.edges[0].Total() + scene.rim.Total();
                if (scene.balls.Contains(q))
                    remain += q.Mass;
                double moving = scene.water.InTransit();
                peak = Math.Max(peak, moving);
                if (
                    Math.Abs(initial - remain - scene.water.Generated) > .001
                    || Math.Abs(
                        scene.water.Generated - moving - scene.water.West - scene.water.East
                    ) > .001
                )
                    throw new Exception(
                        "water budget " + k + " " + (initial - remain - scene.water.Generated)
                    );
            }
            if (
                scene.water.CaughtDrops < 5
                || scene.water.DripCount < 50
                || peak < 15000
                || scene.water.West < initial * .15
                || scene.water.East < initial * .15
                || Math.Abs(scene.water.West + scene.water.East - initial) > .01
                || scene.water.InTransit() > .01
            )
                throw new Exception(
                    "outlet or pool "
                        + scene.water.West
                        + " "
                        + scene.water.East
                        + " "
                        + scene.water.InTransit()
                );
            Console.WriteLine(
                "PASS runoff {0} fps, {1} drops, {2} landed on lower windows, total {3:F2} left {4:F2} right {5:F2}",
                fps,
                scene.water.DripCount,
                scene.water.CaughtDrops,
                initial,
                scene.water.West,
                scene.water.East
            );
        }
        var off = new Drift(1200, 680) { Automatic = false };
        off.options.Set("settle", 0);
        off.options.Set("flakes", 240);
        off.Configure();
        off.StartStorm(225, 300);
        for (int n = 0; n < 500; n++)
            off.Step(.02, 100, 10);
        if (off.floor.Total() != 0)
            throw new Exception("disabled accumulation");
        off.options.Set("gravity", 165);
        off.options.Set("flow", 650);
        off.options.Set("auto", 0);
        off.Configure();
        off.StartSun();
        if (
            Math.Abs(off.world.Gravity.Y * Scale - Gravity * 1.65) > .01
            || off.water.FlowSpeed != 650
            || off.Automatic
        )
            throw new Exception("live change");
        var center = new Drift(1000, 500);
        center.water.MeltOn(center.floor, 500, 5000);
        center.water.Flow(.02);
        if (center.water.East != 0 || center.water.West != 0 || center.water.InTransit() < 4999)
            throw new Exception("premature exit");
        for (int n = 0; n < 300; n++)
            center.water.Flow(.02);
        if (
            Math.Abs(center.water.East - 2500) > .0001
            || Math.Abs(center.water.West - 2500) > .0001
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

    static void TestWaterPhysics()
    {
        var sponge = new Drift(960, 515) { Automatic = false };
        for (int j = 0; j <= 320; j++)
            sponge.floor.snow[j] = 24;
        for (int j = 112; j <= 208; j++)
            sponge.water.MeltOn(sponge.floor, j * 3, 92);
        for (int k = 0; k < 16; k++)
            sponge.water.Flow(.016);
        double heldWater = 0;
        for (int i = 0; i <= 320; i++)
            heldWater += sponge.water.Soaked[i];
        if (
            heldWater < sponge.water.Generated * .72
            || Math.Abs(
                sponge.water.Generated
                    - sponge.water.InTransit()
                    - sponge.water.West
                    - sponge.water.East
            ) > .0001
        )
            throw new Exception("porosity " + heldWater);
        Console.WriteLine(
            "PASS pore absorption {0:F1}% after 0.256 s",
            100 * heldWater / sponge.water.Generated
        );
        foreach (int dir in new[] { -1, 1 })
        {
            var basin = new Drift(960, 515) { Automatic = false, OutletHeight = 45 };
            for (int j = 106; j <= 124; j++)
                basin.floor.snow[j] = basin.floor.snow[320 - j] = 38;
            for (int j = 128; j <= 192; j++)
                basin.water.MeltOn(basin.floor, j * 3, basin.water.LiquidUnit * 10);
            for (int k = 0; k < 80; k++)
                basin.water.Flow(.018);
            double contained = 0;
            for (int j = 115; j <= 205; j++)
                contained += basin.water.Pond[j];
            if (contained < basin.water.Generated * .91)
                throw new Exception("leaking dam " + contained / basin.water.Generated);
            for (int j = 136; j <= 184; j++)
                if (
                    Math.Abs(basin.water.Head[j] - basin.water.Head[160]) > 1.2
                    || basin.water.Head[j] < 7
                )
                    throw new Exception("water climbing banks");
            for (int j = 106; j <= 124; j++)
                basin.floor.snow[dir < 0 ? j : 320 - j] = 2.25;
            for (int k = 0; k < 320; k++)
                basin.water.Flow(.018);
            double near = dir > 0 ? basin.water.East : basin.water.West,
                far = dir > 0 ? basin.water.West : basin.water.East;
            if (near < basin.water.Generated * .20 || far > near * .10)
                throw new Exception("overtop " + dir + " " + near + " " + far);
            for (int j = 0; j <= 320; j++)
                basin.floor.snow[j] = 0;
            for (int k = 0; k < 490; k++)
                basin.water.Flow(.018);
            double remaining = basin.water.InTransit();
            if (
                Math.Abs(basin.water.Generated - basin.water.East - basin.water.West) > .0001
                || remaining > .0001
            )
                throw new Exception("barrier cleared " + remaining);
            Console.WriteLine(
                "PASS blocked {0:F1}%, lower sill {1} spilled {2:F0}, far side {3:F0}, drained after thaw",
                100 * contained / basin.water.Generated,
                dir,
                near,
                far
            );
        }
        var pool = new Drift(960, 515) { Automatic = false };
        for (int j = 0; j < Meltwater.CellCount; j++)
            pool.water.MeltOn(pool.floor, j * 3, pool.water.LiquidUnit * 9);
        var q = new Snowball
        {
            x = 480,
            y = 506,
            r = 8,
            u = 300,
        };
        pool.balls.Add(q);
        pool.Fit(q);
        pool.water.UpdateDisplacement();
        if (
            pool.water.ExcludedDepth[160] < .8
            || Math.Abs(pool.water.Generated - pool.water.InTransit()) > .001
        )
            throw new Exception("immersed volume");
        pool.Evolve(FixedDt);
        if (q.u >= 300 || pool.water.Velocity[160] >= 0 || pool.water.Velocity[161] <= 0)
            throw new Exception("water displacement");
        pool.water.InjectDrop();
        pool.water.Flow(.02);
        if (
            pool.water.Splashes < 2
            || pool.water.DropCount != 2
            || Math.Abs(
                pool.water.Generated - pool.water.InTransit() - pool.water.East - pool.water.West
            ) > .0001
        )
            throw new Exception("impact");
        Console.WriteLine(
            "PASS immersion drag, displaced liquid, impact ripple, real spray budget"
        );
        foreach (int speed in new[] { 70, 650 })
        {
            var test = new Drift(1230, 680)
            {
                Automatic = false,
                OutletHeight = 60,
                gravityScale = 2.3,
            };
            test.water.Configure(2.3, speed, true);
            for (int j = 0; j < Meltwater.CellCount; j++)
                test.floor.snow[j] = Math.Max(0, 20 * Math.Cos(j * .14));
            for (int k = 0; k < 90; k++)
            {
                test.water.MeltOn(test.floor, k * 53 % 1230, 7150);
                test.water.Flow(k % 2 == 0 ? .08 : .007);
                double remain = test.water.InTransit();
                if (
                    double.IsNaN(remain)
                    || Math.Abs(remain + test.water.West + test.water.East - test.water.Generated)
                        > .0001
                )
                    throw new Exception("large step");
                for (int j = 0; j < Meltwater.CellCount; j++)
                    if (
                        test.water.Pond[j] < -1e-8
                        || test.water.Soaked[j] < -1e-8
                        || test.water.Seep[j] < -1e-8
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
