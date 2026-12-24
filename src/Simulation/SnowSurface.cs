using System;
using System.Collections.Generic;
using System.Windows;
using static SnowPhysics;

// A surface receives only the motion and weather inputs used in its mass balance.
internal interface ISurfaceMotion
{
    double Time { get; }
    double Gravity { get; }
    bool InVolume { get; }
    IReadOnlyList<Snowball> Balls { get; }
    void ReleaseSweep(Snowball ball);
    void Shed(double x, double y, double amount, double speed);
}

internal interface ISnowWeather
{
    bool Thawing { get; }
    double ThawRate { get; }
    double Heat { get; }
    double Settling { get; }
    bool Storming { get; }
    double Warmth(double x);
    double LowSun(double x, double y);
    double Band(double x, double y);
    void MeltOn(SnowSurface shelf, double x, double amount);
}

internal sealed class SnowSurface
{
    public double x,
        y,
        w;
    public bool preview,
        input;
    public List<Rect> pieces;

    public bool Open(double pos)
    {
        if (pos < x || pos > x + w)
            return false;
        if (pieces == null)
            return true;
        foreach (var part in pieces)
            if (pos >= part.Left && pos <= part.Right)
                return true;
        return false;
    }

    public double[] snow = new double[321],
        cap = new double[321];
    readonly double[] delay = new double[321],
        speed = new double[321];

    // Mass is expressed as compact-snow volume. A 2D column represents
    // 24 DIPs of effective depth at the chosen loose/packed density ratio.
    public double time;

    // Keep compressed snow under the column that received it. It can be
    // exposed by digging, melt there, or fall with that part of a ledge.
    readonly double[] packed = new double[321];
    double unstable;
    public double heightLimit = 64,
        maxBall = 43;

    double Peak(int i)
    {
        return Math.Min(Ceiling, (53 + 1.04 * (cap[i] - 12) + fringe[i]) * (heightLimit / 64));
    }

    double sampled = -1,
        driftSpeed;
    double[] shifted;

    public void MoveTo(
        double left,
        double top,
        double width,
        ISurfaceMotion scene,
        bool removed = false,
        bool dragging = false
    )
    {
        if (width <= 0)
            return;
        double elapsed = scene.Time - sampled;
        double dt = elapsed > 0 ? Limit(elapsed, .012, .085) : .064;
        sampled = scene.Time;
        if (!removed && x == left && w == width && y == top)
        {
            driftSpeed = 0;
            return;
        }
        // Windows are sampled surfaces. Only friction can impart sideways
        // momentum. A receding surface cannot exert a downward pull.
        double dy = top - y,
            dx = Math.Abs(width - w) < .6 ? left - x : 0;
        double gravity = scene.Gravity;
        double budget = .64 * gravity * dt;
        double target = Limit(dx / dt, -95, 95);
        double initial = driftSpeed;
        driftSpeed += Limit(target - driftSpeed, -budget, budget);
        double carry = Limit((initial + driftSpeed) * .5 * dt, Math.Min(0, dx), Math.Max(0, dx));
        if (Math.Abs(dx) <= .5 * budget * dt)
            carry = dx;
        bool lateral = dragging && Math.Abs(dx) > 2 * Math.Abs(dy);
        bool lost =
            removed
            || dy > Math.Max(lateral ? 4 : .8, .5 * gravity * dt * dt)
            || dy < -Math.Max(18, dt * 540);
        if (lost)
        {
            carry = 0;
            driftSpeed = 0;
        }
        foreach (var q in scene.Balls)
            if (q.bed == this)
            {
                if (lost || q.x < left || q.x > left + width || top < 2 * q.r)
                {
                    q.bed = q.support = null;
                    q.free = 0;
                    scene.ReleaseSweep(q);
                    continue;
                }
                if (dy < 0)
                {
                    q.y += dy;
                    if (q.body != null)
                        q.body.SetTransform(Vec(q.x, q.y), (float)q.angle);
                }
                double dv = Limit((dx / dt - q.v) * .22, -budget * .42, budget * .42);
                if (q.body != null)
                    q.body.ApplyLinearImpulse(
                        Vec(dv * q.body.Mass, 0),
                        q.body.Position + Vec(0, q.r)
                    );
                else
                    q.v += dv;
            }
        if (scene.InVolume || Total() <= 0)
        {
            x = left;
            w = width;
            y = top;
            return;
        }
        // Keep the snow profile in desktop coordinates. A resize cannot
        // stretch a mound. Unsupported mass becomes real falling pieces.
        if (shifted == null)
            shifted = new double[321];
        Array.Clear(shifted, 0, shifted.Length);
        double oldUnit = Unit,
            newUnit = width * 24 / 320,
            amount = 0,
            center = 0,
            level = 0;
        double first = 0;
        for (int i = 0; i <= 320; i++)
        {
            if (snow[i] <= 0 && packed[i] <= 0)
                continue;
            double at = x + i * w / 320 + carry;
            double volume = snow[i] * oldUnit + packed[i];
            double k = (at - left) * 320 / width;
            if (!lost && k >= 0 && k <= 320)
            {
                int bin = (int)k;
                double f = k - bin;
                shifted[bin] += volume * (1 - f) / newUnit;
                if (bin < 320)
                    shifted[bin + 1] += volume * f / newUnit;
                continue;
            }
            if (amount > 0 && at - first > Math.Max(8, w / 110))
            {
                scene.Shed(center / amount, level / amount, amount, driftSpeed);
                amount = center = level = 0;
            }
            if (amount == 0)
                first = at;
            amount += volume;
            center += at * volume;
            level += (y - snow[i] * .53) * volume;
        }
        if (amount > 0)
            scene.Shed(center / amount, level / amount, amount, driftSpeed);
        var swap = snow;
        snow = shifted;
        shifted = swap;
        x = left;
        w = width;
        y = top;
        for (int i = 0; i <= 320; i++)
        {
            double excess = Math.Max(0, snow[i] - Peak(i));
            packed[i] = excess * newUnit;
            snow[i] -= excess;
        }
        if (lost || Total() < .001)
            time = 0;
        unstable = .45;
    }

    public readonly double[] render = new double[321],
        bottom = new double[321],
        fine = new double[321],
        fringe = new double[321];
    public bool ground;
    public double Ceiling
    {
        get { return y <= 10 ? 8 : Math.Max(4, Math.Min(heightLimit, y - 2)); }
    }
    double Unit
    {
        get { return w / 320.0 * 24; }
    }

    public double Total()
    {
        double total = 0;
        for (int i = 0; i <= 320; i++)
            total += snow[i] * Unit + packed[i];
        return total;
    }

    readonly double seed = ++serial * 2.399963;

    public SnowSurface(double width, double height)
    {
        w = width;
        y = height;
        for (int i = 0; i <= 320; i++)
        {
            double f = seed;
            double x = i * width / 320;
            double shelfWave = f + .055 * x + Math.Sin(.016 * x + f) * 1.35;
            double lip = .5 + .5 * Math.Cos(shelfWave);
            fringe[i] =
                .39 + 1.82 * lip * lip + .34 * Math.Cos(.25 * x + f) + .22 * Math.Sin(.08 * x);
            fine[i] =
                .29 * Math.Sin(.56 * i + f)
                + .14 * Math.Cos(1.36 * i)
                + .28 * Math.Sin(shelfWave * 1.87);
            cap[i] =
                16
                + 4.4 * Math.Sin(i * .038 + f)
                + 2.1 * Math.Cos(i * .079 + f * .59)
                + 1.4 * Math.Sin(i * .155 + 2 * f)
                + .6 * Math.Cos(.332 * i);
            double band =
                .5
                + .23 * Math.Sin(i * .19 + f)
                + .18 * Math.Sin(i * .43 + 3 * f)
                + .09 * Math.Cos(i * .82);
            delay[i] = .065 + band * band * 6.7;
            speed[i] = .85 + .1 * Math.Cos(i * .13 + f) + .05 * Math.Sin(i * .33);
        }
    }

    public double Base(int i)
    {
        if (y <= 10)
            return Limit((cap[i] - 11) * .54, 1.65, 7.4);
        double d =
            cap[i]
            + (
                ground ? 6
                : input ? 3
                : 0
            );
        return Math.Min(Ceiling, preview ? d * .90 : d);
    }

    public void Refill(double dt, ISnowWeather weather = null)
    {
        if (weather != null && weather.Thawing)
        {
            time = 0;
            double amount = dt * weather.Heat * weather.ThawRate;
            for (int i = 0; i <= 320; i++)
            {
                if (snow[i] <= 0)
                    continue;
                double at = x + i * w / 320,
                    priorDepth = snow[i];
                double light = weather.Warmth(at);
                double edge = dt * weather.ThawRate * weather.LowSun(at, y - priorDepth) * 14;
                snow[i] = Math.Max(
                    0,
                    snow[i]
                        - (amount * (2.72 + 4.20 * light) + edge)
                            * (.93 + .08 * Math.Sin(i * .09 + seed))
                );
                weather.MeltOn(this, at, (priorDepth - snow[i]) * Unit);
            }
            double retention = Math.Exp(-amount * 1.8);
            for (int i = 0; i <= 320; i++)
            {
                if (packed[i] <= 0)
                    continue;
                double priorMass = packed[i];
                packed[i] *= retention;
                if (packed[i] < .001)
                    packed[i] = 0;
                weather.MeltOn(this, x + i * w / 320, priorMass - packed[i]);
            }
            return;
        }
        double prior = time;
        time += dt * (weather == null ? 1 : weather.Settling);
        double duration =
            preview ? 11
            : ground ? 35
            : 29;
        double warm = preview ? .28 : 1,
            ceiling = Ceiling;
        bool storm = weather != null && weather.Storming && y > 10;
        for (int i = 0; i <= 320; i++)
        {
            if (pieces != null && !Open(x + i * w / 320.0))
                continue;
            double lag = delay[i] * warm;
            if (time < lag)
                continue;
            double step = time - Math.Max(prior, lag),
                normal = Base(i);
            double elapsed = (time - lag) * speed[i] / duration;
            if (snow[i] < normal)
            {
                double add =
                    elapsed < 1
                        ? normal * speed[i] / duration * (1.65 - 1.3 * elapsed)
                        : .22 * speed[i];
                snow[i] = Math.Min(normal, snow[i] + step * add);
            }
            if (storm)
            {
                double wind = weather.Band(x + i * w / 320.0, y);
                double peak = Math.Min(ceiling - 4, normal + 35 * heightLimit / 64);
                if (snow[i] < peak)
                    snow[i] = Math.Min(peak, snow[i] + step * wind * (4.7 + 2.2 * speed[i]));
            }
        }
        // Relax over-steep banks into the neighbouring bins without
        // deleting excess mass. Alternate sweep direction to avoid drift.
        double slope = Math.Max(.14, w / 320 * .51),
            factor = Math.Min(.44, dt * 11);
        bool reverse = ((int)(time * 30) & 1) != 0;
        if (unstable > 0)
        {
            unstable -= dt;
            for (int step = 32; step >= 2; step /= 2)
            {
                double tolerance = step * slope;
                for (int j = 0; j <= 320 - step; j++)
                {
                    int i = reverse ? 320 - step - j : j;
                    double difference = snow[i] - snow[i + step];
                    if (Math.Abs(difference) <= tolerance)
                        continue;
                    double move =
                        (Math.Abs(difference) - tolerance) * factor * .63 * Math.Sign(difference);
                    snow[i] -= move;
                    snow[i + step] += move;
                }
            }
        }
        for (int j = 0; j < 320; j++)
        {
            int i = reverse ? 319 - j : j;
            double diff = snow[i] - snow[i + 1];
            if (Math.Abs(diff) <= slope)
                continue;
            double transfer = (Math.Abs(diff) - slope) * factor * Math.Sign(diff);
            snow[i] -= transfer;
            snow[i + 1] += transfer;
        }
        for (int i = 0; i <= 320; i++)
        {
            if (packed[i] <= 0)
                continue;
            double expose = Math.Min(packed[i], Math.Max(0, Peak(i) - snow[i]) * Unit);
            snow[i] += expose / Unit;
            packed[i] -= expose;
        }
    }

    public void Settle(double at, double size)
    {
        double center = (at - x) * 320 / w;
        int band = Math.Max(2, (int)Math.Ceiling((2 + size * 2) * 320 / w));
        for (int i = Math.Max(0, (int)center - band); i <= Math.Min(320, (int)center + band); i++)
        {
            double weight = 1 - Math.Abs(i - center) / band;
            if (weight > 0 && snow[i] < Base(i))
                snow[i] = Math.Min(Base(i), snow[i] + size * .62 * weight);
        }
    }

    public void Deposit(double at, double volume, double width)
    {
        if (volume <= 0)
            return;
        double available = volume / Unit;
        int center = (int)Limit(Math.Round((at - x) * 320 / w), 0, 320);
        int span = (int)Limit(Math.Ceiling(width * 320 / w), 1, 320);
        double norm = 0;
        int first = Math.Max(0, center - span),
            last = Math.Min(320, center + span);
        // Loose snow can slide down a local bank by at most one bank height.
        // Stop at a gap in the supporting surface, even if snow lies beyond it.
        int reach = Math.Max(span, (int)Math.Ceiling(Ceiling * 320 / w));
        int left = center,
            right = center;
        while (left > 0 && center - left < reach && Open(x + (left - 1) * w / 320))
            left--;
        while (right < 320 && right - center < reach && Open(x + (right + 1) * w / 320))
            right++;
        first = Math.Max(first, left);
        last = Math.Min(last, right);
        for (int i = first; i <= last; i++)
            norm += span + 1 - Math.Abs(i - center);
        double unit = available / norm;
        for (int i = first; i <= last; i++)
        {
            double take = Math.Min(
                Math.Max(0, Peak(i) - snow[i]),
                unit * (span + 1 - Math.Abs(i - center))
            );
            snow[i] += take;
            available -= take;
        }
        // Pack any remaining volume under the landing point.
        for (int j = 0; available > 1e-9 && j <= reach; j++)
        {
            for (int k = 0; k < (j == 0 ? 1 : 2); k++)
            {
                int i = center + (k == 0 ? j : -j);
                if (i < left || i > right)
                    continue;
                double take = Math.Min(Math.Max(0, Peak(i) - snow[i]), available);
                snow[i] += take;
                available -= take;
            }
        }
        if (available > 1e-9)
            packed[center] += available * Unit;
        if (available < volume / Unit)
            unstable = .72;
    }

    public double Seed(double position)
    {
        int i = (int)Limit(Math.Round((position - x) * 320 / w), 0, 320);
        double amount = Math.Min(Volume(2.2), Math.Max(0, snow[i] - .15) * Unit);
        if (amount < Volume(1.05))
            return 0;
        snow[i] -= amount / Unit;
        return Radius(amount);
    }

    public void Gather(Snowball b, double target)
    {
        double d = w / 320;
        int direction = target >= b.x ? 1 : -1;
        // Integrate a smooth contact footprint over the distance rolled.
        // Powder peels off behind the contact instead of digging out the
        // entire support on the first substep to enter a column.
        double span = Math.Max(d * 1.6, 3.5 + .46 * b.r);
        double trail = direction * span * .96;
        double lo = Math.Min(b.x, target) - trail,
            hi = Math.Max(b.x, target) - trail;
        int first = (int)Math.Max(0, Math.Ceiling((lo - span - x) / d));
        int last = (int)Math.Min(320, Math.Floor((hi + span - x) / d));
        double adhesion = .47 + .58 * Ease((b.r - 2) / 12);
        double packed = 0,
            room = Math.Max(0, Volume(maxBall) - b.Mass);
        for (int i = first; i <= last; i++)
        {
            double at = x + i * d;
            if (!Open(at))
                continue;
            double swept = Ease(.5 + (hi - at) / (2 * span)) - Ease(.5 + (lo - at) / (2 * span));
            double skin = Math.Min(1.8 + .81 * b.r, Math.Max(0, snow[i] - .8));
            double take = Math.Min(skin * Unit * (1 - Math.Exp(-adhesion * swept)), room);
            snow[i] -= take / Unit;
            room -= take;
            packed += take;
        }
        b.loose += packed;
        b.x = target;
    }
}
