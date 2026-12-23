using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using static DrawingTools;
using static SnowPhysics;

// Water and snow share a conserved volume budget. The bed is sampled on
// the snow grid. Face velocities are independent of the free-surface depth.
internal sealed partial class Meltwater
{
    readonly double w,
        h;
    readonly Tuning options;
    readonly SnowSurface floor;
    readonly List<SnowSurface> edges;
    readonly List<Snowball> balls;
    readonly Predicate<Snowball> Shown;
    readonly Func<SnowSurface> current;
    readonly Func<MotionFrame> readMotion;
    double gravityScale,
        flowSpeed;
    internal bool Enabled { get; private set; }

    internal Meltwater(
        double width,
        double height,
        Tuning options,
        SnowSurface floor,
        List<SnowSurface> edges,
        List<Snowball> balls,
        Predicate<Snowball> shown,
        Func<SnowSurface> current,
        Func<MotionFrame> motion
    )
    {
        w = width;
        h = height;
        this.options = options;
        this.floor = floor;
        this.edges = edges;
        this.balls = balls;
        Shown = shown;
        this.current = current;
        readMotion = motion;
        SetUpWater();
    }

    internal void Configure(double gravity, double speed, bool enabled)
    {
        flowSpeed = speed;
        gravityScale = gravity;
        if (Enabled && !enabled)
            ClearWater();
        Enabled = enabled;
    }

    internal void Shake(double jolt)
    {
        if (!Enabled || generated <= 0)
            return;
        for (int i = 1; i < NWater; i++)
            if (pond[i - 1] + pond[i] > 0)
                velocity[i] += jolt * 185;
        foreach (var d in drops)
        {
            d.vx += jolt * 125;
            d.vy -= Math.Abs(jolt) * 126;
        }
    }

    sealed class Bead
    {
        public double x,
            y,
            amount,
            age,
            wait;
    }

    sealed class WaterDrop
    {
        public double x,
            y,
            vx,
            vy,
            amount,
            r;
        public bool spray;
    }

    readonly Dictionary<long, Bead> beads = new Dictionary<long, Bead>();
    readonly List<long> dried = new List<long>();
    readonly List<WaterDrop> drops = new List<WaterDrop>();
    readonly Random liquidRandom = new Random(427);
    const int NWater = 321;
    readonly double[] pond = new double[NWater],
        soaked = new double[NWater],
        seep = new double[NWater];
    readonly double[] height = new double[NWater],
        capillary = new double[NWater],
        head = new double[NWater];
    readonly double[] velocity = new double[NWater + 1],
        transfer = new double[NWater + 1],
        slope = new double[NWater + 1];
    readonly double[] drain = new double[NWater + 1],
        waterDepth = new double[NWater],
        excludedDepth = new double[NWater];
    double dxWater,
        liquidUnit,
        generated,
        west,
        east;
    public double OutletHeight;

    struct StreamSlice
    {
        public double left,
            right,
            front,
            back,
            dt;
    }

    readonly List<StreamSlice> outlets = new List<StreamSlice>();
    int dripCount,
        caughtDrops,
        splashes;

    void SetUpWater()
    {
        dxWater = w / (NWater - 1);
        liquidUnit = dxWater * 48;
        // A very shallow crown drains the bare desktop to its nearer end.
        for (int i = 0; i <= NWater; i++)
            slope[i] = Math.Tanh((i - NWater * .5) / 2.6);
    }

    void ClearWater()
    {
        beads.Clear();
        dried.Clear();
        drops.Clear();
        outlets.Clear();
        foreach (
            var buffer in new[]
            {
                pond,
                soaked,
                seep,
                height,
                capillary,
                head,
                velocity,
                transfer,
                drain,
                waterDepth,
                excludedDepth,
            }
        )
            Array.Clear(buffer, 0, buffer.Length);
        generated = west = east = 0;
        dripCount = caughtDrops = splashes = 0;
    }

    void Pool(double x, double volume)
    {
        double t = Limit(x / dxWater, 0, NWater - 1);
        int a = (int)t,
            b = Math.Min(a + 1, NWater - 1);
        double part = volume * (t - a);
        pond[a] += volume - part;
        pond[b] += part;
    }

    void Wake(double x, double impulse, double speed)
    {
        int c = (int)Math.Round(x / dxWater);
        for (int j = Math.Max(1, c - 2); j <= Math.Min(c + 3, NWater - 1); j++)
        {
            double delta = j - .5 - x / dxWater;
            velocity[j] +=
                ((delta < 0 ? -1 : 1) * impulse + speed) * Math.Max(0, 1 - Math.Abs(delta) / 3);
        }
    }

    // A ball settling into a puddle displaces liquid and loses momentum.
    // Below the surface it feels buoyancy proportional to the submerged cap.
    internal void WaterForce(Snowball q)
    {
        if (generated - west - east < .001 || q.y + q.r < h - floor.Ceiling - options["depth"] - 2)
            return;
        int i = (int)Limit(Math.Round(q.x / dxWater), 0, NWater - 1);
        double depth = pond[i] / liquidUnit + excludedDepth[i];
        if (depth < .15)
            return;
        double cap = Limit(q.y + q.r - h + height[i] + depth, 0, Math.Min(2 * q.r, depth));
        if (cap <= 0)
            return;
        double a = cap / q.r,
            fraction = .25 * a * a * (3 - a);
        double relative = q.v - .5 * (velocity[i] + velocity[i + 1]);
        double drag = Math.Min(16, 12 * fraction + 1.4 * cap / q.r);
        double lift = 1.62 * Gravity * gravityScale * fraction;
        q.body.ApplyForce(Vec(-drag * relative * q.body.Mass, -(lift + drag * q.u) * q.body.Mass));
        Wake(q.x, Math.Max(0, q.u) * a * FixedDt * 6, relative * FixedDt * drag * .25);
    }

    // The immersed portion of a spherical ball occupies part of each
    // water column. It raises the local level but contributes no new mass.
    void Displace()
    {
        Array.Clear(excludedDepth, 0, NWater);
        foreach (var q in balls)
        {
            if (!Shown(q) || q.y + q.r < h - floor.Ceiling - options["depth"] - 2)
                continue;
            int start = (int)Math.Max(0, Math.Ceiling((q.x - q.r) / dxWater));
            int end = (int)Math.Min(NWater - 1, Math.Floor((q.x + q.r) / dxWater));
            for (int i = start; i <= end; i++)
            {
                if (pond[i] <= 0)
                    continue;
                double dx = i * dxWater - q.x;
                double span = Math.Sqrt(Math.Max(0, q.r * q.r - dx * dx));
                double bed = h - height[i],
                    surface = bed - pond[i] / liquidUnit;
                double top = Math.Max(surface, q.y - span),
                    bottom = Math.Min(bed, q.y + span);
                if (bottom > top)
                    excludedDepth[i] += (bottom - top) * Math.Min(.75, span / 32);
            }
        }
    }

    internal void MeltOn(SnowSurface shelf, double x, double amount)
    {
        if (!Enabled || amount <= 0)
            return;
        generated += amount;
        bool hidden = shelf.input && shelf != current() || !shelf.Open(x);
        if (shelf == floor || hidden || x < 0 || x > w)
        {
            Pool(x, amount);
            return;
        }
        Collect(x, shelf.y + 1.5, amount, false);
    }

    internal void MeltOrb(Snowball q, double volume)
    {
        if (!Enabled)
            return;
        generated += volume;
        if (q.bed == floor || !Shown(q) || q.y + q.r >= h - 2)
        {
            Pool(q.x, volume);
            return;
        }
        Collect(q.x, Math.Max(0, q.y + Math.Max(1, q.r)), volume, true);
    }

    void Collect(double x, double y, double amount, bool orb)
    {
        x = Limit(x, 0, w);
        if (y >= h - 2)
        {
            Pool(x, amount);
            return;
        }
        long key = (((long)(y / 7)) << 32) + (long)(x / (orb ? 14 : 33)) + (orb ? 1000000L : 0);
        Bead bead;
        if (!beads.TryGetValue(key, out bead))
        {
            bead = new Bead
            {
                wait = (orb ? .032 : .11) + liquidRandom.NextDouble() * (orb ? .045 : .27),
            };
            beads.Add(key, bead);
        }
        double share = amount / (bead.amount + amount);
        bead.x += (x - bead.x) * share;
        bead.y += (y - bead.y) * share;
        bead.amount += amount;
    }

    void DropOn(SnowSurface s, WaterDrop d, double from, ref SnowSurface hit, ref double nearest)
    {
        if (s.y <= from || !s.Open(d.x) || s.y > d.y + d.r + s.Ceiling + 2)
            return;
        double top = Surface(s, d.x, 0);
        if (d.y + d.r >= top && top < nearest)
        {
            hit = s;
            nearest = top;
        }
    }

    void Impact(WaterDrop d, int index, double line)
    {
        double amount = d.amount;
        double wet = pond[index] / liquidUnit;
        double strength = Math.Min(1, amount / (liquidUnit * 2.2));
        if (!d.spray && d.vy > 270 && wet > .6 && amount > 145 && drops.Count < 420)
        {
            // Two ballistic secondary drops borrow a fraction of this drop.
            // They collide normally and cannot create more spray.
            double shed = amount * Math.Min(.16, .00016 * (d.vy - 230));
            amount -= shed;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                double r = Limit(Math.Pow(shed / 188, .3333) * options.Scale("drops"), .48, 1.7);
                double v = Math.Min(214, d.vy * (.13 + .14 * liquidRandom.NextDouble()));
                drops.Add(
                    new WaterDrop
                    {
                        x = d.x,
                        y = line - r - .6,
                        vx = sign * (v * .57 + 11),
                        vy = -v,
                        r = r,
                        amount = shed * .5,
                        spray = true,
                    }
                );
                splashes++;
            }
        }
        Pool(d.x, amount);
        Wake(d.x, strength * Math.Min(108, d.vy * .16), strength * d.vx * .2);
    }

    internal void Flow(double dt)
    {
        if (
            dt <= 0
            || generated == 0
            || generated - west - east < 1e-7
                && beads.Count == 0
                && drops.Count == 0
                && outlets.Count == 0
        )
            return;
        var motion = readMotion();
        var rim = current();
        double size = options.Scale("drops");
        dried.Clear();
        foreach (var entry in beads)
        {
            var b = entry.Value;
            b.age += dt;
            if (b.age < b.wait && b.amount < 2350 * size * size)
                continue;
            if (b.amount < .000001)
            {
                Pool(b.x, b.amount);
                dried.Add(entry.Key);
                continue;
            }
            if (drops.Count >= 430)
                continue;
            double r = Limit(Math.Pow(b.amount / 94, .3333) * size, .62, 4.6);
            drops.Add(
                new WaterDrop
                {
                    x = b.x,
                    y = b.y,
                    vx = (liquidRandom.NextDouble() - .5) * 22,
                    vy = 20 + 9 * r,
                    r = r,
                    amount = b.amount,
                }
            );
            dripCount++;
            dried.Add(entry.Key);
        }
        foreach (long key in dried)
            beads.Remove(key);
        for (int j = 0; j < NWater; j++)
        {
            double z = height[j] = Smooth(floor, j);
            capillary[j] = z * dxWater * 2.8;
        }
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            var d = drops[i];
            double from = d.y;
            d.vy = Math.Min(920, d.vy + dt * Gravity * gravityScale * motion.down * .87);
            d.vx += dt * Gravity * gravityScale * motion.side * .87;
            d.y += dt * d.vy;
            d.x = Limit(d.x + dt * d.vx, 0, w);
            int index = (int)Math.Round(d.x / dxWater);
            double nearest =
                h - height[index] - Math.Min(options["depth"], pond[index] / liquidUnit);
            SnowSurface hit = null;
            if (rim != null)
                DropOn(rim, d, from, ref hit, ref nearest);
            foreach (var s in edges)
                DropOn(s, d, from, ref hit, ref nearest);
            if (hit != null)
            {
                Collect(d.x, hit.y + 1.5, d.amount, false);
                caughtDrops++;
                drops.RemoveAt(i);
            }
            else if (d.y + d.r >= nearest && d.vy >= 0)
            {
                Impact(d, index, nearest);
                drops.RemoveAt(i);
            }
        }
        // Pore water is stored in the snow, released as it melts, or
        // slowly percolates to the substrate underneath an intact bank.
        double absorb = 1 - Math.Exp(-dt * 11),
            percolate = 1 - Math.Exp(-dt * .38);
        for (int i = 0; i < NWater; i++)
        {
            double space = capillary[i] - soaked[i];
            double take = space > 0 ? Math.Min(space, pond[i] * absorb) : space;
            soaked[i] += take;
            pond[i] -= take;
            double leach = soaked[i] * percolate;
            soaked[i] -= leach;
            seep[i] += leach;
            if (height[i] < .035)
            {
                pond[i] += seep[i];
                seep[i] = 0;
            }
        }
        Displace();
        // Finite-volume shallow-water update. Gravity responds to the
        // difference in total water level, not to the water depth alone.
        // Two adjacent faces cannot spend more than their donor contains.
        double limit = flowSpeed * 1.34,
            gravity = Gravity * gravityScale * motion.down;
        int steps = Math.Max(
            1,
            (int)
                Math.Ceiling(
                    dt * Math.Max(180, (limit + Math.Sqrt(48 * gravity)) / (dxWater * .45))
                )
        );
        double t = dt / steps,
            ratio = t / dxWater,
            lOut = 0,
            rOut = 0;
        double relax = 1 - Math.Exp(-t * 4.6),
            slow = ratio * flowSpeed * .32;
        // A buried outlet cannot pull water up a bank. Track the crest on
        // the complete path to each end. In enclosed basins only hydrostatic
        // pressure, gravity and inertia can move surface water over a sill.
        double barrierL = height[0],
            barrierR = height[NWater - 1];
        for (int j = 1; j <= NWater / 2; j++)
        {
            int r = NWater - j;
            barrierL = Math.Max(barrierL, height[j]);
            barrierR = Math.Max(barrierR, height[r - 1]);
            drain[j] = flowSpeed * slope[j] / (1 + barrierL * barrierL * 8);
            drain[r] = flowSpeed * slope[r] / (1 + barrierR * barrierR * 8);
        }
        for (int k = 0; k < steps; k++)
        {
            for (int i = 0; i < NWater; i++)
                head[i] =
                    height[i]
                    + pond[i] / liquidUnit
                    + Math.Min(excludedDepth[i], pond[i] / liquidUnit);
            for (int j = 1; j < NWater; j++)
            {
                int a = j - 1,
                    b = j;
                // Deep water retains wave momentum longer than a thin film.
                double depth = Math.Min(pond[a], pond[b]) / liquidUnit;
                double friction = relax / (1 + .32 * Math.Min(6, depth));
                double v = velocity[j] + (drain[j] - velocity[j]) * friction;
                v += gravity * ratio * (head[a] - head[b]);
                v += Gravity * gravityScale * motion.side * t;
                int source = v > 0 ? a : b,
                    target = v > 0 ? b : a;
                double available = Math.Min(
                    pond[source],
                    (head[source] - height[target]) * liquidUnit
                );
                if (available <= 0)
                {
                    transfer[j] = 0;
                    velocity[j] = 0;
                }
                else
                {
                    velocity[j] = v = Limit(v, -limit, limit);
                    transfer[j] = available * v * ratio;
                }
            }
            transfer[0] = -ratio * flowSpeed * pond[0];
            transfer[NWater] = ratio * flowSpeed * pond[NWater - 1];
            lOut -= transfer[0];
            rOut += transfer[NWater];
            for (int j = 0; j < NWater; j++)
                pond[j] += transfer[j] - transfer[j + 1];
            // Below the snowpack, saturated water can drain along the desk.
            double center = seep[160] * slow * .5;
            seep[160] -= 2 * center;
            lOut += slow * seep[0];
            rOut += slow * seep[320];
            for (int j = 0; j < 159; j++)
            {
                seep[j] += (seep[j + 1] - seep[j]) * slow;
                seep[320 - j] += (seep[319 - j] - seep[320 - j]) * slow;
            }
            seep[159] += center - slow * seep[159];
            seep[161] += center - slow * seep[161];
        }
        if (OutletHeight <= 0)
        {
            west += lOut;
            east += rOut;
            return;
        }
        for (int i = outlets.Count - 1; i >= 0; i--)
        {
            var s = outlets[i];
            s.front += dt;
            s.back += dt;
            if (SpillDistance(s.back) >= OutletHeight)
            {
                west += s.left;
                east += s.right;
                outlets.RemoveAt(i);
            }
            else
                outlets[i] = s;
        }
        if (lOut + rOut > 1e-9)
            outlets.Add(
                new StreamSlice
                {
                    left = lOut,
                    right = rOut,
                    front = dt,
                    back = 0,
                    dt = dt,
                }
            );
        else
        {
            west += lOut;
            east += rOut;
        }
    }

    double SpillDistance(double time)
    {
        return 105 * time + Gravity * gravityScale * .5 * time * time;
    }

    internal void DrawOutlets(DrawingContext g)
    {
        if (outlets.Count == 0 || options["alpha"] == 0)
            return;
        g.PushOpacity(options.Scale("alpha"));
        foreach (var s in outlets)
        {
            double y0 = h + SpillDistance(s.back),
                y1 = h + Math.Min(OutletHeight, SpillDistance(s.front));
            for (int side = 0; side < 2; side++)
            {
                double flux = (side == 0 ? s.left : s.right) / s.dt;
                double width = Limit(Math.Sqrt(flux / 2100), 0, 6.5);
                if (width < .12)
                    continue;
                double x = side == 0 ? 0 : w - width;
                g.DrawRectangle(
                    liquidInk,
                    null,
                    new Rect(x, y0, width, Math.Max(.1, y1 - y0 + .28))
                );
                double line = side == 0 ? width - .5 : w - width + .5;
                if (width > 1)
                    g.DrawLine(liquidRim, new Point(line, y0), new Point(line, y1));
            }
        }
        g.Pop();
    }

    static Brush MakeWater()
    {
        var b = new LinearGradientBrush();
        b.StartPoint = new Point(.5, 0);
        b.EndPoint = new Point(.5, 1);
        b.GradientStops.Add(new GradientStop(Color.FromArgb(214, 193, 230, 240), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(176, 106, 179, 210), .29));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(154, 55, 118, 163), 1));
        b.Freeze();
        return b;
    }

    internal static readonly Brush liquidInk = MakeWater();
    static readonly Pen liquidRim = Stroke(Paint(194, 217, 246, 255), .86);
    static readonly Brush spark = Paint(230, 231, 246, 255);
    static readonly Pen spray = Stroke(Paint(109, 159, 204, 226), 1.02);
    static readonly Pen[] glints =
    {
        Stroke(Paint(45, 243, 248, 244), 1.12),
        Stroke(Paint(86, 243, 248, 244), 1.12),
        Stroke(Paint(138, 243, 248, 244), 1.12),
        Stroke(Paint(185, 243, 248, 244), 1.12),
    };

    internal void WetSnow(DrawingContext g, Geometry snow)
    {
        if (options["alpha"] == 0 || generated - west - east < .01)
            return;
        var tint = new LinearGradientBrush
        {
            StartPoint = new Point(0, .5),
            EndPoint = new Point(1, .5),
        };
        for (int i = 0; i < NWater; i += 8)
        {
            double saturation = soaked[i] / (capillary[i] + .1);
            double local = Limit(saturation + pond[i] / (liquidUnit * 3), 0, 1);
            tint.GradientStops.Add(
                new GradientStop(
                    Color.FromArgb((byte)(options.Scale("alpha") * local * 99), 86, 133, 166),
                    i / 320.0
                )
            );
        }
        tint.Freeze();
        g.DrawGeometry(tint, null, snow);
    }

    internal void DrawWater(DrawingContext g)
    {
        if (
            options["alpha"] == 0
            || generated - west - east < .00001 && drops.Count == 0 && beads.Count == 0
        )
            return;
        g.PushOpacity(options.Scale("alpha"));
        foreach (var bead in beads.Values)
        {
            double r = Limit(Math.Sqrt(bead.amount / 245) * options.Scale("drops"), 0, 3.2);
            if (r > .35)
                g.DrawEllipse(liquidInk, null, new Point(bead.x, bead.y), r, r * 1.3);
        }
        foreach (var d in drops)
        {
            double stretch = d.r * (1.08 + Math.Min(.82, Math.Abs(d.vy) / 940));
            double tail = Math.Min(9, Math.Abs(d.vy) * .011);
            if (!d.spray)
                g.DrawLine(
                    spray,
                    new Point(d.x - d.vx * .01, d.y - stretch - tail),
                    new Point(d.x, d.y)
                );
            g.DrawEllipse(liquidInk, null, new Point(d.x, d.y), d.r, stretch);
            g.DrawEllipse(
                spark,
                null,
                new Point(d.x - .25 * d.r, d.y - stretch * .31),
                d.r * .32,
                d.r * .57
            );
        }
        g.Pop();
    }

    internal void DrawPools(DrawingContext g, SolarPath solar, bool daylight)
    {
        if (options["alpha"] == 0 || generated - west - east < .00001)
            return;
        g.PushOpacity(options.Scale("alpha"));
        // Only wet cells contribute a visible surface. The actual snow
        // geometry is rendered afterwards, masking the submerged banks.
        double maxDepth = options["depth"];
        for (int j = 0; j < NWater; j++)
        {
            double depth = pond[j] / liquidUnit;
            waterDepth[j] = Math.Min(maxDepth, depth + Math.Min(depth, excludedDepth[j]));
        }
        int start = 0;
        while (start < NWater)
        {
            if (waterDepth[start] < .10)
            {
                start++;
                continue;
            }
            int end = start;
            while (end + 1 < NWater && waterDepth[end + 1] >= .10)
                end++;
            var pool = new StreamGeometry();
            using (var c = pool.Open())
            {
                double x = start * dxWater,
                    y = h - height[start];
                c.BeginFigure(new Point(x - dxWater * .5, y), true, true);
                for (int j = start; j <= end; j++)
                {
                    double depth = waterDepth[j];
                    c.LineTo(
                        new Point(j * dxWater, h - height[j] - depth),
                        j > start && depth > .6,
                        true
                    );
                }
                c.LineTo(new Point((end + .5) * dxWater, h - height[end]), false, false);
                for (int j = end; j >= start; j--)
                    c.LineTo(new Point(j * dxWater, h - height[j] + .8), false, false);
            }
            pool.Freeze();
            g.DrawGeometry(liquidInk, liquidRim, pool);
            // Reflections follow real ripples and the sun's horizontal position.
            for (int j = start + 1; j < end; j++)
            {
                double x = j * dxWater,
                    y = h - height[j] - waterDepth[j];
                double focus = daylight
                    ? solar.visibility
                        * Limit(1 - Math.Abs(x - solar.position.X) / (42 + 34 * solar.low), 0, 1)
                    : 0;
                double slopeY = height[j + 1] + waterDepth[j + 1] - height[j] - waterDepth[j];
                if (waterDepth[j] < 1 || Math.Abs(slopeY) > 1.5)
                    continue;
                double rough = Limit(Math.Abs(velocity[j] - velocity[j + 1]) * .016, 0, 1);
                if (focus + rough < .2)
                    continue;
                var glint =
                    focus > .58
                        ? SolarLight.Get(solar.low).reflection
                        : glints[(int)Math.Min(3, 3.99 * (.8 * focus + rough))];
                g.DrawLine(
                    glint,
                    new Point(x, y + .2),
                    new Point(x + dxWater * .9, y + .2 - slopeY * .9)
                );
            }
            start = end + 1;
        }
        g.Pop();
    }
}
