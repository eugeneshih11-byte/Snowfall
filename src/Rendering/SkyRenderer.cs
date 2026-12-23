using System;
using System.Windows;
using System.Windows.Media;
using static DrawingTools;
using static SnowPhysics;

internal sealed class SkyRenderer
{
    readonly double w,
        h;
    readonly SurfaceSet surfaces;
    readonly WeatherCycle sky;
    readonly Precipitation snowfall;

    internal SkyRenderer(
        double width,
        double height,
        SurfaceSet surfaces,
        WeatherCycle sky,
        Precipitation snowfall
    )
    {
        w = width;
        h = height;
        this.surfaces = surfaces;
        this.sky = sky;
        this.snowfall = snowfall;
    }

    internal int PowderCount => spindrift?.Length ?? 0;

    internal void Draw(DrawingContext g)
    {
        Sunlight(g);
        if (sky.Heat < 1)
        {
            if (sky.Heat > 0)
                g.PushOpacity(1 - sky.Heat);
            for (int i = 0; i < sky.Count; i++)
            {
                Flake f = snowfall.Flakes[i];
                g.DrawEllipse(
                    f.ink,
                    null,
                    new Point(f.x, f.y),
                    f.r * .84 * sky.FlakeSize,
                    f.r * sky.FlakeSize
                );
            }
            if (sky.Heat > 0)
                g.Pop();
            DrawWeather(g);
        }
    }

    void Sunlight(DrawingContext g)
    {
        if (sky.AllowSun && sky.SunAge < sky.DayLength)
            SolarLight.Get(sky.Solar.low).Paint(g, sky.Solar, SunRadius);
    }

    // Airborne powder, generated independently of the precipitation flux.
    // Neither its amount nor the random stream affects any snow deposit.
    struct Spindrift
    {
        public double x,
            y,
            vx,
            vy,
            seed,
            z,
            extent;
    }

    readonly Random air = new Random(55679);
    Spindrift[] spindrift;
    double pulse;
    static readonly Pen[] trails =
    {
        Stroke(Paint(39, 200, 221, 248), .78),
        Stroke(Paint(74, 218, 234, 255), .91),
        Stroke(Paint(121, 230, 244, 255), 1.12),
        Stroke(Paint(162, 238, 249, 255), 1.36),
        Stroke(Paint(139, 243, 248, 255), 1.98),
        Stroke(Paint(84, 231, 242, 255), 2.78),
    };

    static Brush Mist()
    {
        var b = new RadialGradientBrush(
            Color.FromArgb(30, 198, 219, 248),
            Color.FromArgb(0, 211, 233, 255)
        );
        b.Freeze();
        return b;
    }

    static readonly Brush mist = Mist();

    internal void Sweep(double dt)
    {
        if (sky.Gust < .001)
        {
            spindrift = null;
            return;
        }
        int count = (int)Limit(
            1350
                * h
                / 700.0
                * (sky.StormRadius / 160.0)
                * (sky.Count < 60 ? .57 : 1)
                * (sky.Strong ? 1.42 : 1)
                * sky.AirCount,
            65,
            4200
        );
        double span = Math.Max(sky.StormRadius * 2.18, 208);
        if (spindrift == null || spindrift.Length != count)
        {
            spindrift = new Spindrift[count];
            for (int i = 0; i < count; i++)
            {
                double z = air.NextDouble();
                spindrift[i] = new Spindrift
                {
                    x = span * (air.NextDouble() * 2 - 1),
                    y = air.NextDouble() * (h + 60) - 30,
                    z = z * z,
                    seed = air.NextDouble() * Math.PI * 2,
                    extent = .45 + air.NextDouble() * .86,
                };
            }
        }
        double t = sky.StormAge;
        pulse = .75 + .22 * Math.Sin(3.3 * t + sky.WindPhase) + .145 * Math.Sin(5.2 * t + 1.3);
        for (int i = 0; i < count; i++)
        {
            var p = spindrift[i];
            double layer = 205 + p.z * 538;
            double twist = t * 3.8 + p.y * .026 + p.seed * .37;
            double wave = Math.Sin(twist + p.x * .009);
            p.vx =
                sky.Lean
                * layer
                * (.46 + .63 * pulse + .24 * wave)
                * (sky.Strong ? 1.31 : 1)
                * sky.WindSpeed;
            p.vy =
                layer * (.33 + .27 * Math.Sin(p.x * .016 + twist) + .14 * Math.Cos(p.seed - t * 2));
            p.x += dt * p.vx;
            p.y += dt * p.vy;
            if (Math.Abs(p.x) > span)
                p.x -= 2 * span * Math.Sign(p.x);
            if (p.y > h + 30)
                p.y -= h + 60;
            if (p.y < -30)
                p.y += h + 60;
            spindrift[i] = p;
        }
    }

    void Whiteout(DrawingContext g)
    {
        if (spindrift == null || sky.Gust < .001)
            return;
        double span = Math.Max(sky.StormRadius * 2.18, 208),
            clock = sky.StormAge;
        g.PushOpacity(Math.Min(1, sky.Gust) * Math.Min(1, .62 + .43 * pulse));
        for (int i = 0; i < 6; i++)
        {
            double y = (h + 190) * ((clock * .069 + i * .1667) % 1) - 95;
            double center = sky.Axis(y) + sky.StormRadius * .51 * Math.Sin(clock * 2.5 + i * 2.3);
            g.PushTransform(new RotateTransform(sky.Lean * 19, center, y));
            g.DrawEllipse(
                mist,
                null,
                new Point(center, y),
                sky.StormRadius * 1.68,
                54 + 26 * Math.Cos(clock + i)
            );
            g.Pop();
        }
        for (int i = 0; i < spindrift.Length; i++)
        {
            var p = spindrift[i];
            double edge = Ease((span - Math.Abs(p.x)) / (span * .62));
            if (edge < .06)
                continue;
            double x = sky.Axis(p.y) + p.x;
            if (x < -20 || x > w + 20)
                continue;
            double streak =
                (.80 + .25 * Math.Cos(p.seed + clock * 3))
                * p.extent
                * (.0088 + .014 * p.z)
                * (.5 + .5 * pulse);
            int index = (int)Limit((.4 + 5.65 * p.z) * edge, 0, 5);
            double dx = streak * p.vx,
                dy = streak * p.vy;
            // A thin translucent tail gives the fast, nearby flakes a soft edge.
            if (index >= 3)
            {
                g.DrawLine(
                    trails[1],
                    new Point(x - dx * .37, p.y - dy * .37),
                    new Point(x - dx, p.y - dy)
                );
                g.DrawLine(
                    trails[index],
                    new Point(x, p.y),
                    new Point(x - dx * .37, p.y - dy * .37)
                );
            }
            else
                g.DrawLine(trails[index], new Point(x, p.y), new Point(x - dx, p.y - dy));
        }
        // A gust picks up loose powder just above each exposed edge.
        Lift(g, surfaces.Floor);
        if (surfaces.Visible)
            Lift(g, surfaces.Rim);
        foreach (var s in surfaces.Edges)
            if (s.y > 12)
                Lift(g, s);
        g.Pop();
    }

    void Lift(DrawingContext g, SnowSurface shelf)
    {
        double axis = sky.Axis(shelf.y);
        if (axis < shelf.x - 2 * sky.StormRadius || axis > shelf.x + shelf.w + 2 * sky.StormRadius)
            return;
        for (int i = 0; i < 68; i++)
        {
            double f = (sky.StormAge * (.9 + i % 5 * .24) + i * .61803) % 1;
            double seed = (i * .38197) % 1;
            double x =
                axis
                + sky.StormRadius * (seed * 2 - 1)
                + sky.Lean * (f - .5) * (100 + 17 * (i % 7));
            if (!shelf.Open(x))
                continue;
            int ix = (int)Limit((x - shelf.x) * 320 / shelf.w, 0, 320);
            if (shelf.snow[ix] < 1.5)
                continue;
            double loft = 5 + 3 * (i % 8);
            double y = Surface(shelf, x, 0) - 1 - loft * Math.Sin(f * 3.14159);
            g.DrawLine(
                trails[i % 3],
                new Point(x, y),
                new Point(x - sky.Lean * (1.8 + i % 6), y + 2.4 * Math.Cos(f * Math.PI))
            );
        }
    }

    void DrawWeather(DrawingContext g)
    {
        Whiteout(g);
        foreach (var f in snowfall.Squall)
        {
            double r = f.r * Ease(f.age * 3) * Ease((6 - f.age) * 2);
            double slant = (sky.Breeze(f.x, f.y) + Math.Sin(sky.Phase * 4 + f.t) * 24) / f.v;
            g.DrawEllipse(f.ink, null, new Point(f.x, f.y), r * .74, r);
            g.DrawEllipse(
                f.ink,
                null,
                new Point(f.x - slant * r * .9, f.y - r * .8),
                r * .44,
                r * .56
            );
        }
    }
}
