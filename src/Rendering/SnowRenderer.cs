using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static DrawingTools;
using static SnowPhysics;

internal sealed class Flake
{
    public double x,
        y,
        r,
        v,
        t,
        age;
    public Brush ink;
}

// All procedural snow textures and polygon shading live on the UI thread.
internal sealed class SnowRenderer
{
    readonly double w;
    readonly Flake[] flakes;
    readonly List<Snowball> balls;
    readonly Predicate<Snowball> Shown;
    readonly Meltwater water;
    SolarPath solar;
    bool daylight;
    double settleRate;
    double SunX => solar.position.X;
    double SunY => solar.position.Y;
    double sun => daylight ? solar.heat : 0;

    internal SnowRenderer(
        double width,
        Flake[] flakes,
        List<Snowball> balls,
        Predicate<Snowball> shown,
        Meltwater water
    )
    {
        w = width;
        this.flakes = flakes;
        this.balls = balls;
        Shown = shown;
        this.water = water;
    }

    internal void BeginFrame(SolarPath path, bool daylight, double settling)
    {
        solar = path;
        this.daylight = daylight;
        settleRate = settling;
    }

    static Brush Glow()
    {
        var gradient = new RadialGradientBrush();
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(174, 255, 230, 142), 0));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(85, 255, 185, 59), .24));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(24, 255, 163, 53), .51));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 161, 54), 1));
        gradient.Freeze();
        return gradient;
    }

    static readonly Brush glow = Glow();

    static Brush Grain()
    {
        var rng = new Random(43);
        byte[] pixels = new byte[128 * 128 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int v = 232 + rng.Next(-8, 9) + rng.Next(-4, 5);
            if (rng.Next(23) == 0)
                v -= 12;
            pixels[i] = (byte)(v + 2);
            pixels[i + 1] = (byte)v;
            pixels[i + 2] = (byte)v;
            pixels[i + 3] = 255;
        }
        var bitmap = BitmapSource.Create(128, 128, 96, 96, PixelFormats.Bgra32, null, pixels, 512);
        bitmap.Freeze();
        var texture = new ImageBrush(bitmap)
        {
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 98, 98),
            TileMode = TileMode.Tile,
        };
        texture.Freeze();
        return texture;
    }

    readonly Brush powder = Grain();

    // Soft packing marks travel with the snow. Diffuse illumination and
    // contact shadows stay in the scene as the material turns underneath.
    static Brush PackedSnow()
    {
        const int n = 144;
        var rng = new Random(94);
        var pixels = new byte[n * n * 4];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            double x = 2.0 * i / n - 1,
                y = 2.0 * j / n - 1;
            double bend =
                y
                + .14 * Math.Sin(4 * x + .6)
                + .032 * Math.Sin(17 * x + 4 * y)
                + .016 * Math.Cos(36 * x);
            double fold = bend + .27 - .2 * x * x + .09 * x;
            double mottling =
                6.4 * Math.Sin(8 * y + x * 4)
                + 4 * Math.Cos(x * 12 - 9 * y)
                + 3 * Math.Sin(21 * x + y * 19)
                + 3 * Math.Cos(25 * bend);
            double tone =
                235
                + mottling
                - 21 * Math.Exp(-fold * fold * 78)
                + 12 * Math.Exp(-(fold - .12) * (fold - .12) * 123)
                + rng.Next(-11, 12)
                + rng.Next(-8, 9);
            int k = (i + n * j) * 4;
            pixels[k] = (byte)Limit(tone + 6, 0, 255);
            pixels[k + 1] = (byte)Limit(tone + 1, 0, 255);
            pixels[k + 2] = (byte)Limit(tone - 2, 0, 255);
            pixels[k + 3] = 255;
        }
        var bitmap = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, pixels, n * 4);
        bitmap.Freeze();
        var b = new ImageBrush(bitmap);
        b.Freeze();
        return b;
    }

    static Brush SnowLight()
    {
        var b = new RadialGradientBrush
        {
            GradientOrigin = new Point(.28, .18),
            Center = new Point(.37, .29),
            RadiusX = .69,
            RadiusY = .71,
        };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(169, 255, 255, 254), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(47, 254, 254, 253), .5));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(56, 115, 133, 155), .88));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(90, 106, 124, 149), 1));
        b.Freeze();
        return b;
    }

    static readonly Brush packedSnow = PackedSnow(),
        light = SnowLight();
    static readonly Brush contactShade = new RadialGradientBrush(
        Color.FromArgb(95, 51, 72, 97),
        Color.FromArgb(0, 86, 117, 141)
    );

    internal void Lump(DrawingContext g, Snowball q)
    {
        double k = q.blend * q.blend * (3 - 2 * q.blend);
        double r = q.r - (q.r - q.oldR) * k,
            rest = q.bed == null ? 0 : q.load;
        if (q.joining != null)
        {
            var small = q.joining;
            g.PushTransform(new TranslateTransform(q.x + k * q.joinX, q.y + k * q.joinY + q.r - r));
            g.PushTransform(new ScaleTransform(Math.Sqrt(k), Math.Sqrt(k)));
            g.PushTransform(new TranslateTransform(-small.x, -small.y));
            Lump(g, small);
            g.Pop();
            g.Pop();
            g.Pop();
        }
        double squash = q.press + .021 * rest;
        double ry = r * (1 - squash),
            rx = r * (1 + squash * .72);
        double y = q.y + (q.r - r) * rest + r * (squash + .039 * rest),
            seed = q.seed;
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            for (int i = 0; i < 56; i++)
            {
                double a = i * Math.PI / 28,
                    t = a - q.angle + seed;
                double rough =
                    1
                    + .028 * Math.Sin(3 * t)
                    + .017 * Math.Sin(5 * t + seed)
                    + .011 * Math.Cos(8 * t - 1)
                    + .005 * Math.Sin(13 * t + 2 * seed);
                double dy = Math.Sin(a) * rough;
                if (dy > .75)
                    dy -= rest * .022 * Math.Pow((dy - .75) * 4, 2);
                var p = new Point(rx * Math.Cos(a) * rough, ry * dy);
                if (i == 0)
                    c.BeginFigure(p, true, true);
                else
                    c.LineTo(p, true, false);
            }
        }
        shape.Freeze();
        g.PushTransform(new TranslateTransform(q.x, y));
        g.PushClip(shape);
        g.PushTransform(new RotateTransform(q.angle * 180 / Math.PI + seed * 39));
        g.DrawRectangle(packedSnow, null, new Rect(-r * 1.23, -r * 1.23, r * 2.46, r * 2.46));
        g.Pop();
        g.Pop();
        g.DrawGeometry(light, null, shape);
        if (sun > .02)
        {
            var lightDir = new Vector(SunX - q.x, SunY - y);
            if (lightDir.LengthSquared > 1)
                lightDir.Normalize();
            g.PushClip(shape);
            g.PushOpacity(solar.visibility);
            g.DrawEllipse(
                SolarLight.Get(solar.low).snow,
                null,
                new Point(lightDir.X * r, lightDir.Y * r),
                r * 1.85,
                r * 1.85
            );
            g.Pop();
            g.Pop();
            double heat = sun * DirectHeat(q, solar);
            if (heat > .01)
            {
                // A warm patch follows the sun-facing side of the snow.
                g.PushClip(shape);
                g.PushOpacity(heat * .88);
                var hot = new Point(SunX - q.x, SunY - y);
                double span = r + SunRadius + 26;
                g.DrawEllipse(glow, null, hot, span, span);
                g.Pop();
                g.Pop();
            }
        }
        g.Pop();
    }

    void Flurry(DrawingContext g, SnowSurface s)
    {
        if (s.y < 20 || s.time > 16 || daylight || settleRate <= 0)
            return;
        int n = (int)Math.Min(52, s.w / (s.preview ? 10 : 18));
        for (int k = 0; k < n; k++)
        {
            double offset = (k * .61803398875) % 1;
            double speed = .63 + (k * 1.41421 % 1) * .7;
            double t = s.time * speed + offset,
                cycle = Math.Floor(t);
            if (cycle < 1)
                continue;
            t -= cycle;
            double px = s.x + s.w * ((k * .73879 + cycle * .38197) % 1) + 5 * Math.Sin(k + t * 3.7);
            if (!s.Open(px))
                continue;
            int i = (int)Limit((px - s.x) * 320 / s.w, 0, 320);
            double r = (.7 + .59 * (k % 3)) * (1 - Math.Min(1, s.time / 16)) * Math.Min(1, t * 4);
            if (r < .12)
                continue;
            g.DrawEllipse(
                flakes[(k * 13) % flakes.Length].ink,
                null,
                new Point(px, s.y - Smooth(s, i) - (1 - t) * (23 + 12 * (k % 3))),
                r * .72,
                r
            );
        }
    }

    static readonly Brush bankLight = BankLighting();

    static Brush BankLighting()
    {
        var brush = new LinearGradientBrush();
        brush.StartPoint = new Point(.5, 0);
        brush.EndPoint = new Point(.5, 1);
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(135, 255, 255, 255), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(48, 254, 253, 251), .42));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(23, 198, 207, 220), .76));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(57, 134, 145, 162), 1));
        brush.Freeze();
        return brush;
    }

    static readonly Pen crest = new Pen(Paint(110, 255, 255, 255), .65);

    internal void ShelfArt(DrawingContext g, SnowSurface s)
    {
        var snow = new StreamGeometry();
        double[] surface = s.render;
        for (int i = 0; i <= 320; i++)
            surface[i] = Smooth(s, i);
        bool roof = s.y <= 10;
        double high = 0;
        using (var c = snow.Open())
        {
            for (int i = 0; i <= 320; i++)
            {
                double edge = Math.Min(i, 320 - i) * s.w / 320;
                double a = s.ground ? 1 : Math.Min(1, edge / Math.Max(10, surface[i] * 1.5));
                double taper = Math.Sqrt(a * (2 - a));
                double grain = Math.Min(1, surface[i] / 6) * s.fine[i];
                double depth = Limit(taper * (surface[i] + grain), 0, s.Ceiling);
                high = Math.Max(high, depth);
                double u = s.x + i * s.w / 320;
                double top = roof ? 0 : s.y - depth;
                double sag = depth / (depth + 5) * s.fringe[i];
                s.bottom[i] = roof
                    ? Math.Max(0, depth + sag * .56 - .8)
                    : s.y + (s.ground ? 0 : sag);
                if (i == 0)
                    c.BeginFigure(new Point(u, top), true, true);
                else
                    c.LineTo(new Point(u, top), depth > 1.3 && !roof, true);
            }
            for (int i = 320; i >= 0; i--)
                c.LineTo(new Point(s.x + i * s.w / 320, s.bottom[i]), false, true);
        }
        snow.Freeze();
        if (high > .03)
        {
            g.DrawGeometry(powder, null, snow);
            g.DrawGeometry(bankLight, high > 2 ? crest : null, snow);
            if (s.ground)
                water.WetSnow(g, snow);
            SunOnBank(g, s, snow);
            foreach (var q in balls)
                if (q.bed == s && q.load > .08 && Shown(q))
                {
                    g.PushClip(snow);
                    g.PushOpacity(q.load);
                    g.DrawEllipse(
                        contactShade,
                        null,
                        new Point(q.x, Surface(s, q.x, 0)),
                        q.r * .85,
                        q.r * .21
                    );
                    g.Pop();
                    g.Pop();
                }
        }
        Flurry(g, s);
    }

    void SunOnBank(DrawingContext g, SnowSurface shelf, Geometry bank)
    {
        if (!daylight || solar.visibility <= 0)
            return;
        double radius = Math.Max(142, w * (.23 + .09 * solar.low));
        if (shelf.x > SunX + radius || shelf.x + shelf.w < SunX - radius)
            return;
        // Clip the light to real snow. The bank occludes the lower edge of
        // the rising sun and has a soft moving highlight underneath it.
        g.PushClip(bank);
        g.PushOpacity(solar.visibility);
        g.DrawEllipse(SolarLight.Get(solar.low).snow, null, new Point(SunX, shelf.y), radius, 145);
        g.Pop();
        g.Pop();
    }

    internal void DrawFragments(DrawingContext g, IEnumerable<Snowball> fragments)
    {
        foreach (var f in fragments)
        {
            double x = f.x,
                y = f.y,
                r = f.r;
            double dx = r * .42 * Math.Cos(f.angle),
                dy = r * .42 * Math.Sin(f.angle);
            g.DrawEllipse(powder, null, new Point(x - dx * .45, y - dy * .45), r * .83, r * .84);
            g.DrawEllipse(powder, null, new Point(x + dx, y + dy), r * .71, r * .68);
        }
    }
}
