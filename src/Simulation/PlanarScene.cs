using System;
using System.Collections.Generic;
using static SnowPhysics;

// The planar solver owns the fixed-step accumulator. Never resample the
// pointer or weather between substeps of one desktop frame.
internal sealed class PlanarScene
{
    readonly double w,
        h;
    readonly ISnowballTransport link;
    readonly SurfaceSet surfaces;
    readonly WeatherCycle sky;
    readonly Meltwater water;
    internal readonly BodyWorld Bodies;
    internal readonly SnowGesture Gesture;
    internal readonly ContactRules Contacts;
    internal readonly SnowDebris Debris;
    internal readonly List<Snowball> Balls;
    internal double GravityScale { get; private set; } = 1;
    double resistance = 1;
    MotionFrame motion = MotionFrame.Level;
    double remainder;
    internal int StepsTaken { get; private set; }

    internal PlanarScene(
        double width,
        double height,
        Tuning options,
        ISnowballTransport link,
        SurfaceSet surfaces,
        List<Snowball> balls,
        WeatherCycle sky,
        Meltwater water,
        Random random
    )
    {
        w = width;
        h = height;
        this.link = link;
        this.surfaces = surfaces;
        Balls = balls;
        this.sky = sky;
        this.water = water;
        Bodies = new BodyWorld(w, h, surfaces);
        Gesture = new SnowGesture(w, h, options, Bodies, surfaces, Balls, link);
        Contacts = new ContactRules(h, link, surfaces.Floor, Bodies, Balls, Gesture);
        Debris = new SnowDebris(w, h, random, Bodies);
    }

    internal void Configure(Tuning options, MotionFrame frame)
    {
        GravityScale = options.Scale("gravity");
        resistance = options.Scale("friction");
        SetGravity(frame);
        Contacts.Configure(options);
    }

    internal void SetGravity(MotionFrame frame)
    {
        motion = frame;
        Bodies.World.Gravity = Vec(
            Gravity * GravityScale * motion.side,
            Gravity * GravityScale * motion.down
        );
    }

    internal void RemoveOn(SnowSurface shelf)
    {
        foreach (var q in Balls)
            if (q.bed == shelf)
                Detach(q);
        Balls.RemoveAll(q => q.bed == shelf);
    }

    void Detach(Snowball q)
    {
        if (q == Gesture.Held)
            Gesture.Release();
        Bodies.Detach(q);
    }

    void Burst(Snowball q, double speed, int wall = 0)
    {
        if (!Balls.Remove(q))
            return;
        Detach(q);
        Debris.Burst(q, speed, wall);
    }

    public bool Active
    {
        get
        {
            if (Gesture.Held != null || Debris.Pieces.Count > 0 || Gesture.Driven != null)
                return true;
            foreach (var q in Balls)
                if (q.bed == null || Math.Abs(q.v) > .1 || q.blend > 0 || q.loose > .08)
                    return true;
            return false;
        }
    }

    internal void Step(double dt, double mx, double my)
    {
        surfaces.Refill(dt, sky);
        Gesture.Sample(dt, mx, my);
        Evolve(dt);
        if (water.Enabled)
            water.Flow(dt);
    }

    internal void Evolve(double dt)
    {
        if (Balls.Count == 0 && Debris.Pieces.Count == 0)
        {
            remainder = 0;
            return;
        }
        remainder += dt;
        if (remainder + 1e-10 < FixedDt)
            return;
        Bodies.SyncTerrain();
        while (remainder + 1e-10 >= FixedDt)
        {
            remainder -= FixedDt;
            Simulate();
        }
    }

    void Simulate()
    {
        StepsTaken++;
        Contacts.BeginStep();
        PrepareBalls();
        Debris.Prepare(sky);
        Bodies.Step();
        Debris.Deposit(surfaces.Floor);
        FinishBalls();
        Contacts.Commit();
    }

    void PrepareBalls()
    {
        const double dt = FixedDt;
        for (int i = Balls.Count - 1; i >= 0; i--)
        {
            var q = Balls[i];
            q.press *= Math.Exp(-dt * 14);
            if (q.joining != null)
            {
                q.blend = Math.Max(0, q.blend - dt / .32);
                if (q.blend <= 0)
                    q.joining = null;
            }
            AgeAndMelt(q, dt);
            if (q.r < 1)
            {
                Balls.RemoveAt(i);
                Detach(q);
                continue;
            }
            CompactSnow(q, dt);
            Bodies.Fit(q);
            var b = q.body;
            Gesture.UpdatePull(q);
            if (q.bed != null && (q.x < q.bed.x || q.x > q.bed.x + q.bed.w))
                q.bed = null;
            bool active = surfaces.Shown(q);
            if (b.Enabled != active)
                b.Enabled = active;
            if (!active)
                continue;
            q.support = null;
            q.shock = 0;
            q.wallIn = 0;
            q.route = 0;
            if (water.Enabled)
                water.WaterForce(q);
            Gesture.Apply(q, resistance, GravityScale, motion);
        }
    }

    void AgeAndMelt(Snowball q, double dt)
    {
        double originalMass = q.Mass;
        if (q != Gesture.Held)
        {
            q.age += dt;
            if (q.age > 90)
                q.r -= dt * 1.2;
        }
        if (sky.Heat > 0)
        {
            double direct = DirectHeat(q, sky.Solar);
            q.r -=
                dt
                * sky.ThawRate
                * (
                    sky.Heat * (1.94 + 2.1 * sky.Warmth(q.x) + 24 * sky.HeatScale * direct)
                    + 8 * sky.LowSun(q.x, q.y)
                );
            q.loose *= Math.Exp(-dt * sky.Heat * sky.ThawRate * (2 + 8 * sky.HeatScale * direct));
        }
        double liquid = originalMass - (q.r < 1 ? 0 : q.Mass);
        if (liquid > 0)
            water.MeltOrb(q, liquid);
    }

    void CompactSnow(Snowball q, double dt)
    {
        if (!(q.loose > .001))
            return;
        double old = q.r;
        double settled = q.loose * (1 - Math.Exp(-dt / .12));
        q.r = Radius(Volume(q.r) + settled);
        q.loose -= settled;
        if (q.body != null && q != Gesture.Held)
        {
            // Accreted snow is initially stationary. The growing
            // radius also reduces the spin needed for pure rolling.
            double ratio = old / q.r,
                slow = ratio * ratio * ratio;
            q.body.LinearVelocity = Vec(q.v * slow, q.u);
            q.body.AngularVelocity = (float)(q.spin * slow * ratio);
        }
    }

    void FinishBalls()
    {
        for (int i = Balls.Count - 1; i >= 0; i--)
        {
            var q = Balls[i];
            if (!q.body.Enabled)
                continue;
            double before = q.x;
            BodyWorld.ReadBody(q);
            // Capture the pre-impact velocity in PreSolve. Only detach a body
            // after Aether has unlocked and the active link accepted the shot.
            if (q.route != 0 && link != null && link.Depart(q.shot, q.route))
            {
                Gesture.Retarget(q, null);
                Balls.RemoveAt(i);
                Detach(q);
                continue;
            }
            if (q == Gesture.Held && q.wallIn != 0 && Gesture.CatchEdge(q.wallIn))
                continue;
            if (q.wallIn != 0 && RollingContact.WallFracture(q, Contacts.Strength))
            {
                Burst(q, Math.Abs(q.wallIn), Math.Sign(q.wallIn));
                continue;
            }
            if (q == Gesture.Held)
                continue;
            if (q.shock > 0)
            {
                Burst(q, q.shock);
                continue;
            }
            RollingContact.Finish(q, before, q == Gesture.Driven, Contacts.MaxRadius);
        }
    }

    internal bool Enter(Flight shot)
    {
        if (Balls.Count >= Flight.BallLimit || !shot.Fits(w, h))
            return false;
        double x =
            shot.inset > 0
                ? (shot.vx > 0 ? w - shot.r - shot.inset : shot.r + shot.inset)
                : (shot.vx > 0 ? shot.r + 1 : w - shot.r - 1);
        var q = new Snowball
        {
            x = x,
            y = Math.Min(h - shot.r, shot.y * h),
            v = shot.vx,
            u = shot.vy,
            r = shot.r,
            loose = shot.loose,
            angle = shot.angle,
            spin = shot.spin,
            visitor = true,
        };
        Balls.Add(q);
        Bodies.Fit(q);
        return true;
    }

    internal void Shake(double jolt)
    {
        double k = Math.Abs(jolt);
        foreach (var q in Balls)
        {
            if (q == Gesture.Held || !surfaces.Shown(q))
                continue;
            Bodies.Fit(q);
            q.body.Awake = true;
            q.body.ApplyLinearImpulse(Vec(q.body.Mass * 155 * jolt, -q.body.Mass * 228 * k));
            q.bed = q.support = null;
            q.free = 0;
        }
        Gesture.ResetStroke();
        Debris.ShakeBank(surfaces.Floor, jolt);
        if (surfaces.Visible)
            Debris.ShakeBank(surfaces.Rim, jolt);
        foreach (var shelf in surfaces.Edges)
            Debris.ShakeBank(shelf, jolt);
        water.Shake(jolt);
    }

    internal void FlingWindow(SnowSurface shelf, double speed)
    {
        foreach (var q in Balls)
            if (q != Gesture.Held && q.bed == shelf && shelf.Open(q.x))
            {
                Bodies.Fit(q);
                Gesture.Retarget(q, null);
                q.bed = q.support = null;
                q.free = 0;
                q.castFrom = shelf;
                double dv = speed * .88,
                    up = 52 + Math.Abs(speed) * .30;
                var body = q.body;
                body.ApplyLinearImpulse(
                    Vec(body.Mass * dv, -body.Mass * up),
                    body.Position + Vec(0, q.r * .14)
                );
            }
        Debris.ShakeBank(shelf, Math.Sign(speed), speed);
    }
}
