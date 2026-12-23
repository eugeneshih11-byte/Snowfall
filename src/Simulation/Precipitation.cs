using System;
using System.Collections.Generic;
using static DrawingTools;
using static SnowPhysics;

// The weather clock can trail the desktop clock while a volume frame is pending.
internal sealed class Precipitation
{
    readonly double w,
        h;
    readonly Random random,
        wind;
    readonly SurfaceSet surfaces;
    readonly Tuning options;
    internal readonly Flake[] Flakes = new Flake[240];
    internal readonly List<Flake> Squall = new List<Flake>();
    double emit;

    internal Precipitation(
        double width,
        double height,
        Tuning options,
        SurfaceSet surfaces,
        Random random,
        Random wind
    )
    {
        w = width;
        h = height;
        this.options = options;
        this.surfaces = surfaces;
        this.random = random;
        this.wind = wind;
        var more = new Random(7614);
        for (int i = 0; i < Flakes.Length; i++)
        {
            var generator = i < 84 ? random : more;
            double s = generator.NextDouble();
            Flakes[i] = new Flake
            {
                x = generator.NextDouble() * w,
                y = generator.NextDouble() * h,
                r = .65 + 1.22 * s,
                v = 17 + s * 36,
                t = generator.NextDouble() * 6.28,
                ink = Paint((byte)(55 + 130 * s), 244, 249, 255),
            };
        }
    }

    internal void ClearStorm()
    {
        emit = 0;
        Squall.Clear();
    }

    internal void AdvanceStorm(WeatherCycle sky, double dt, bool volumetric)
    {
        emit += sky.Gust * dt * (sky.Count < 60 ? 25 : 54);
        while (emit >= 1)
        {
            emit--;
            if (Squall.Count >= 310)
                break;
            double y = wind.NextDouble() * (h + 72) - 72;
            double x =
                sky.Axis(y) + (wind.NextDouble() + wind.NextDouble() - 1) * sky.StormRadius * 1.18;
            double a = wind.NextDouble();
            Squall.Add(
                new Flake
                {
                    x = x,
                    y = y,
                    r = .62 + 1.75 * a,
                    v = 82 + a * 91,
                    t = wind.NextDouble() * 6.28,
                    ink = Flakes[wind.Next(84)].ink,
                }
            );
        }
        for (int i = Squall.Count - 1; i >= 0; i--)
        {
            var f = Squall[i];
            double old = f.y;
            f.age += dt;
            f.x += dt * (sky.Breeze(f.x, f.y) + Math.Sin(sky.Phase * 4 + f.t) * 24);
            f.y += dt * (f.v + 11 * Math.Cos(sky.Phase * 3 + f.t));
            SnowSurface land = null;
            foreach (var s in surfaces.Edges)
                land = Catch(s, f, old, land);
            if (surfaces.Visible)
                land = Catch(surfaces.Rim, f, old, land);
            land = Catch(surfaces.Floor, f, old, land);
            if (!volumetric && land != null && sky.Settling > 0)
                land.Settle(f.x, f.r * sky.Settling);
            if (land != null || f.y >= h || f.x < -8 || f.x > w + 8 || f.age > 6)
                Squall.RemoveAt(i);
        }
    }

    internal void Advance(WeatherCycle sky, double dt, MotionFrame motion, bool volumetric)
    {
        for (int i = 0; i < sky.Count; i++)
            Fall(Flakes[i], dt, sky, motion, volumetric);
    }

    SnowSurface Catch(SnowSurface s, Flake f, double old, SnowSurface best)
    {
        if (s.y <= 12 || s.y < old || s.y > f.y + options["height"] + 2 || !s.Open(f.x))
            return best;
        double line = s.y - Smooth(s, (int)Limit((f.x - s.x) * 320 / s.w, 0, 320));
        if (old <= line && f.y >= line && (best == null || s.y < best.y))
            return s;
        return best;
    }

    void Fall(Flake f, double dt, WeatherCycle sky, MotionFrame motion, bool volumetric)
    {
        double old = f.y;
        f.y += dt * f.v * sky.FallSpeed;
        f.x +=
            dt
            * (
                sky.Breeze(f.x, f.y) * .58
                + 6 * Math.Sin(sky.Phase * .52)
                + 11 * Math.Sin(sky.Phase * 1.4 + f.t)
                + motion.side * f.v * 1.35
            );
        if (f.x < 0)
            f.x += w;
        if (f.x > w)
            f.x -= w;
        SnowSurface contact = null;
        if (f.r > 1.06)
        {
            foreach (var s in surfaces.Edges)
                contact = Catch(s, f, old, contact);
            if (surfaces.Visible)
                contact = Catch(surfaces.Rim, f, old, contact);
        }
        contact = Catch(surfaces.Floor, f, old, contact);
        if (contact != null || f.y >= h)
        {
            if (!volumetric && sky.SunAge >= sky.DayLength && sky.Settling > 0)
                (contact ?? surfaces.Floor).Settle(f.x, f.r * sky.Settling);
            f.x = random.NextDouble() * w;
            f.y = -3;
        }
    }
}
