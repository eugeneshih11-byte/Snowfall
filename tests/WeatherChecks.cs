using System;
using System.Windows;

internal static class WeatherChecks
{
    internal static void TestWeatherSwitches()
    {
        for (int mask = 0; mask < 8; mask++)
        {
            var t = new Tuning();
            t.Set("sun", mask & 1);
            t.Set("storm", (mask >> 1) & 1);
            t.Set("water", (mask >> 2) & 1);
            t.Set("calm", 1);
            t.Set("stormTime", 5);
            t.Set("day", 6);
            var field = new Drift(640, 324, t);
            int days = 0,
                storms = 0;
            bool wasSunny = false,
                wasWindy = false;
            for (int k = 0; k < 620; k++)
            {
                field.AdvanceWeather(.05, 150, 170);
                bool sunny = field.Sky.Heat > 0,
                    windy = field.Sky.Gust > 0;
                if (sunny && !wasSunny)
                    days++;
                if (windy && !wasWindy)
                    storms++;
                if (
                    sunny && windy
                    || !t.Is("sun") && field.DayProgress >= 0
                    || !t.Is("storm") && (windy || field.Snowfall.Squall.Count != 0)
                )
                    throw new Exception("cycle leak " + mask);
                wasSunny = sunny;
                wasWindy = windy;
            }
            if (t.Is("sun") != (days >= 2) || t.Is("storm") != (storms >= 2))
                throw new Exception("cycle count " + mask);
            field.StopWeather();
            field.StartSun();
            if ((field.DayProgress >= 0) != t.Is("sun"))
                throw new Exception("manual sun");
            field.StopWeather();
            field.TargetStorm();
            if ((field.Sky.FocusDelay > 0) != t.Is("storm"))
                throw new Exception("target storm");
            field.StormHere();
            field.AdvanceWeather(.25, 150, 170);
            if ((field.Sky.Gust > 0) != t.Is("storm"))
                throw new Exception("manual gust");
            field.Water.MeltOn(field.Surfaces.Floor, 217, 1234);
            if ((field.Water.InTransit() > 0) != t.Is("water"))
                throw new Exception("water enabled");
            var f = Volume3.Settings(t);
            if (
                f.noSun != 1 - t["sun"]
                || f.noWater != 1 - t["water"]
                || f.noStorm != 1 - t["storm"]
            )
                throw new Exception("3D weather propagation");
        }
        Console.WriteLine(
            "PASS all 8 weather combinations, automatic and manual, aimed storm and native flags"
        );
        var d = new Drift(860, 426);
        d.Sky.StartStorm(345, 204);
        d.AdvanceWeather(5, 345, 204);
        if (d.Sky.Gust <= 0 || d.Snowfall.Squall.Count == 0)
            throw new Exception("storm fixture");
        d.TargetStorm();
        d.Settings.Set("storm", 0);
        d.Configure();
        if (d.Sky.Gust != 0 || d.Snowfall.Squall.Count != 0 || d.Sky.FocusDelay >= 0)
            throw new Exception("cancel wind");
        d.StartSun();
        d.AdvanceWeather(3, 0, 0);
        d.Water.MeltOn(d.Surfaces.Floor, 307, 10000);
        d.Water.MeltOrb(
            new Snowball
            {
                x = 140,
                y = 82,
                r = 17,
            },
            4880
        );
        d.Water.Flow(.02);
        d.Surfaces.Floor.snow[180] = 13;
        var ball = new Snowball
        {
            x = d.Sky.SunX,
            y = d.Sky.SunY,
            r = 25,
        };
        d.Plane.Balls.Add(ball);
        d.Grab(ball, new Point(ball.x, ball.y));
        if (d.Water.InTransit() < 5000 || d.Water.DropCount == 0)
            throw new Exception("wet fixture");
        d.Settings.Set("water", 0);
        d.Configure();
        if (
            d.Water.InTransit() != 0
            || d.Water.Generated != 0
            || d.Surfaces.Floor.snow[180] != 13
            || d.Held != ball
        )
            throw new Exception("dry toggle");
        for (int i = 0; i < 8; i++)
            d.Step(.02, ball.x, ball.y);
        if (
            d.Surfaces.Floor.snow[180] >= 13
            || ball.r >= 25
            || d.Water.Generated != 0
            || d.Water.InTransit() != 0
        )
            throw new Exception("dry sun");
        d.Settings.Set("water", 1);
        d.Configure();
        if (d.Water.InTransit() != 0)
            throw new Exception("water resurrected");
        d.Step(.02, ball.x, ball.y);
        if (d.Water.Generated <= 0 || d.Water.InTransit() <= 0)
            throw new Exception("new water");
        double liquid = d.Water.InTransit();
        d.Settings.Set("sun", 0);
        d.Configure();
        if (d.Sky.Heat != 0 || d.Water.InTransit() != liquid || d.WeatherName != "一般飄雪")
            throw new Exception("keep existing water");
        d.AdvanceWeather(60, 0, 0);
        if (d.Sky.Heat != 0 || d.Sky.Gust != 0)
            throw new Exception("weather returned");
        d.Release();
        d.Settings.Set("storm", 1);
        d.Configure();
        d.AdvanceWeather(5.1, 0, 0);
        d.AdvanceWeather(.05, 0, 0);
        if (d.Sky.Gust <= 0)
            throw new Exception("restart loop");
        Console.WriteLine(
            "PASS live wind stop, dry melt of held ball and bank, wet restart, no stale water"
        );
        foreach (bool reverse in new[] { false, true })
        {
            var o = new Tuning();
            o.Set("rise", reverse ? 89 : 11);
            o.Set("set", reverse ? 17 : 83);
            o.Set("noon", 75);
            var start = SolarPath.At(o, 1000, 600, 13, 0);
            var noon = SolarPath.At(o, 1000, 600, 13, .5);
            var end = SolarPath.At(o, 1000, 600, 13, 1);
            if (
                start.position.Y != 613
                || end.position.Y != 613
                || noon.position.Y != 150
                || Math.Abs(start.position.X - o["rise"] * 10) > .0001
                || Math.Abs(end.position.X - o["set"] * 10) > .0001
                || start.heat != 0
                || end.heat != 0
                || noon.heat != 1
            )
                throw new Exception("sun endpoints");
            var previous = start;
            for (int n = 1; n <= 300; n++)
            {
                var current = SolarPath.At(o, 1000, 600, 13, n / 300.0);
                if (
                    reverse != (current.position.X < previous.position.X)
                    || (n <= 150) != (current.position.Y < previous.position.Y)
                    || current.heat < 0
                    || current.heat > 1
                    || current.visibility < 0
                    || current.visibility > 1
                )
                    throw new Exception("solar arc");
                previous = current;
            }
        }
        foreach (int rise in new[] { 8, 92 })
        {
            var desk = new Drift(1280, 672);
            desk.Settings.Set("rise", rise);
            desk.Settings.Set("set", 100 - rise);
            desk.Settings.Set("auto", 0);
            desk.Configure();
            for (int i = 0; i <= 320; i++)
                desk.Surfaces.Floor.snow[i] = 25;
            desk.StartSun();
            for (int i = 0; i < 22; i++)
                desk.Step(.02, -100, -100);
            int near = rise < 50 ? 25 : 295;
            if (
                desk.Surfaces.Floor.snow[near] > 22
                || desk.Surfaces.Floor.snow[320 - near] < 24.5
                || desk.Water.Generated <= 0
                || desk.Sky.SunY < desk.SceneHeight * .91
            )
                throw new Exception(
                    "early melt "
                        + desk.Surfaces.Floor.snow[near]
                        + " "
                        + desk.Surfaces.Floor.snow[320 - near]
                );
        }
        Console.WriteLine(
            "PASS local melt in first 440 ms on either sunrise side, distant snow retained"
        );
        Console.WriteLine(
            "PASS sunrise and sunset at either horizon, noon altitude and continuous ascent/descent"
        );
    }
}
