using System;
using System.Collections.Generic;
using static SnowPhysics;

internal sealed class Fragment : Snowball
{
    public double volume;
}

// The fragments carry the entire released volume until they land on a bank.
internal sealed class SnowDebris
{
    internal const int PieceLimit = 4096;

    // At saturation one visible fragment can carry several parcels of snow.
    bool Coalesce(double amount)
    {
        if (Pieces.Count < PieceLimit)
            return false;
        Pieces[Pieces.Count - 1].volume += amount;
        return true;
    }

    readonly double w,
        h;
    readonly Random random;
    readonly BodyWorld bodies;

    internal SnowDebris(double width, double height, Random random, BodyWorld bodies)
    {
        w = width;
        h = height;
        this.random = random;
        this.bodies = bodies;
    }

    internal readonly List<Fragment> Pieces = new List<Fragment>();
    internal double Released { get; private set; }
    internal double Returned { get; private set; }
    internal int Breaks { get; private set; }

    internal void Prepare(WeatherCycle sky)
    {
        for (int i = 0; i < Pieces.Count; i++)
        {
            var f = Pieces[i];
            bodies.Fit(f);
            f.support = null;
            f.body.ApplyForce(Vec(sky.Breeze(f.x, f.y) * .3 * f.body.Mass, 0));
        }
    }

    internal void Deposit(SnowSurface floor)
    {
        for (int i = Pieces.Count - 1; i >= 0; i--)
        {
            var f = Pieces[i];
            BodyWorld.ReadBody(f);
            SnowSurface land = f.support;
            if (land == null && f.y < h)
                continue;
            if (land == null)
                land = floor;
            land.Deposit(f.x, f.volume, Math.Max(4, Radius(f.volume) * 1.65));
            Returned += f.volume;
            bodies.Detach(f);
            Pieces.RemoveAt(i);
        }
    }

    internal void Shed(double at, double level, double amount, double speed)
    {
        if (amount <= 0)
            return;
        Released += amount;
        if (Coalesce(amount))
            return;
        double r = Limit(Radius(amount) * .5, .65, 5.5);
        var fragment = new Fragment
        {
            volume = amount,
            r = r,
            x = Limit(at, r, w - r),
            y = Math.Min(h - r, level),
            v = speed + random.NextDouble() * 14 - 7,
            u = -random.NextDouble() * 15,
            angle = random.NextDouble() * 6.28,
            spin = random.NextDouble() * 6 - 3,
        };
        Pieces.Add(fragment);
    }

    internal void Burst(Snowball q, double speed, int wall = 0)
    {
        double material = q.Mass,
            radius = Radius(material);
        Released += material;
        Breaks++;
        if (Coalesce(material))
            return;
        int count = Math.Min(PieceLimit - Pieces.Count, (int)Limit(14 + radius * 1.95, 19, 105));
        double energy = Limit(speed * .54, 125, 600);
        double[] weight = new double[count];
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            double t = random.NextDouble();
            weight[i] = .035 + t * t * t * 1.8;
            sum += weight[i];
        }
        double left = material;
        for (int i = 0; i < count; i++)
        {
            double volume = i + 1 == count ? left : material * weight[i] / sum;
            left -= volume;
            double side = (i % 2 == 0 ? 1 : -1) * (.08 + random.NextDouble() * .91);
            double impulse = energy * (.5 + .62 * random.NextDouble()) / (1 + .16 * weight[i]);
            double r = Radius(volume) * .52;
            var piece = new Fragment
            {
                volume = volume,
                r = r,
                x = Limit(q.x + side * radius * .68, r, w - r),
                y = q.y - radius * (random.NextDouble() * .55 - .15) - r,
                v = side * impulse * 1.36 + q.v * .32,
                u = -Math.Sqrt(1 - side * side) * impulse * .99 - 15,
                angle = random.NextDouble() * 6.28,
                spin = side * (3 + random.NextDouble() * 11),
            };
            if (wall != 0)
            {
                piece.x = Limit(q.x - wall * radius * (.15 + .4 * weight[i]), r, w - r);
                piece.y = q.y + side * radius * .72;
                piece.v = -wall * (Math.Sqrt(1 - side * side) * impulse + 30);
                piece.u = side * impulse * 1.13 + q.u * .32;
            }
            Pieces.Add(piece);
        }
    }

    internal void ShakeBank(SnowSurface shelf, double jolt, double fling = 0)
    {
        const int limit = 245;
        if (shelf == null || shelf.w <= 0 || Pieces.Count >= limit)
            return;
        int width = (int)Limit(320 * 23 / shelf.w, 5, 48);
        double unit = shelf.w * 24 / 320;
        for (int a = 0; a <= 320 && Pieces.Count < limit; a += width)
        {
            double amount = 0,
                center = 0,
                top = 0;
            double share = Math.Min(.78, Math.Abs(jolt) * (.17 + .31 * random.NextDouble()));
            if (fling != 0)
                share = Math.Min(
                    .95,
                    (.17 + Math.Abs(fling) / 840) * (.63 + .52 * random.NextDouble())
                );
            for (int i = a; i <= 320 && i < a + width; i++)
            {
                double x = shelf.x + i * shelf.w / 320;
                if (shelf.snow[i] < .1 || !shelf.Open(x))
                    continue;
                double take = shelf.snow[i] * share;
                amount += take;
                center += x * take;
                top += (shelf.y - shelf.snow[i]) * take;
                shelf.snow[i] -= take;
            }
            if (amount <= 0)
                continue;
            Shed(
                center / amount,
                top / amount,
                amount * unit,
                jolt * (82 + random.NextDouble() * 137)
            );
            var piece = Pieces[Pieces.Count - 1];
            piece.u = -Math.Abs(jolt) * (112 + random.NextDouble() * 200);
            if (fling != 0)
            {
                piece.castFrom = shelf;
                piece.v = fling * (.68 + .55 * random.NextDouble());
                piece.u = -(45 + .31 * Math.Abs(fling)) * (.68 + .77 * random.NextDouble());
            }
        }
    }
}
