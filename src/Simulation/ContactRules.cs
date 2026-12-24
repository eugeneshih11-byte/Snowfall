using System;
using System.Collections.Generic;
using static SnowPhysics;
using Common = nkast.Aether.Physics2D.Common;
using Contacts = nkast.Aether.Physics2D.Dynamics.Contacts;
using PhysicsVector = nkast.Aether.Physics2D.Common.Vector2;

// PreSolve may mark a body or enqueue a pair, but Aether is locked until
// Step returns. Commit the queued merges only after transfers and fractures.
internal sealed class ContactRules
{
    readonly double h;
    readonly ISnowballTransport link;
    readonly List<Snowball> balls;
    readonly SnowSurface floor;
    readonly BodyWorld bodies;
    readonly SnowGesture gesture;
    internal int ContactsSeen { get; private set; }
    internal int Fusions { get; private set; }
    internal double Strength { get; set; } = 1;
    internal double MaxRadius { get; private set; } = 43;
    bool allowMerge = true;

    internal ContactRules(
        double height,
        ISnowballTransport link,
        SnowSurface floor,
        BodyWorld bodies,
        List<Snowball> balls,
        SnowGesture gesture
    )
    {
        h = height;
        this.link = link;
        this.floor = floor;
        this.bodies = bodies;
        this.balls = balls;
        this.gesture = gesture;
        bodies.World.ContactManager.PreSolve += Contact;
    }

    internal void Configure(Tuning options)
    {
        Strength = options.Scale("strength");
        allowMerge = options.Is("merge");
        MaxRadius = options["maxRadius"];
    }

    internal void BeginStep() => joins.Clear();

    internal void Commit()
    {
        foreach (var pair in joins)
            Fuse(pair.a, pair.b);
    }

    readonly List<Pair> joins = new List<Pair>();

    struct Pair
    {
        public Snowball a,
            b;
    }

    void Contact(Contacts.Contact c, ref nkast.Aether.Physics2D.Collision.Manifold old)
    {
        if (!c.IsTouching || !c.Enabled)
            return;
        var first = c.FixtureA.Body;
        var second = c.FixtureB.Body;
        Snowball a = first.Tag as Snowball,
            b = second.Tag as Snowball;
        if (a == null && b == null)
            return;
        PhysicsVector normal;
        Common.FixedArray2<PhysicsVector> points;
        c.GetWorldManifold(out normal, out points);
        var relative = first.LinearVelocity - second.LinearVelocity;
        double approach = Math.Max(0, (relative.X * normal.X + relative.Y * normal.Y) * Scale);
        ContactsSeen++;
        if (a != null && b != null)
        {
            // CCD may revisit an orb during this step after a destructive
            // contact. It is already loose powder, so it cannot redirect a
            // neighbouring projectile while waiting for the world to unlock.
            if (a is Fragment || b is Fragment || a.shock > 0 || b.shock > 0)
            {
                c.Enabled = false;
                return;
            }
            c.Restitution = approach > 120 ? .135f : 0f;
            c.Friction = .66f;
            if (a == gesture.Held || b == gesture.Held)
                return;
            if (approach >= Strength * CriticalSpeed(Radius(a.Mass), 0) && a.bed == null)
                a.shock = Math.Max(a.shock, approach);
            if (approach >= Strength * CriticalSpeed(Radius(b.Mass), 0) && b.bed == null)
                b.shock = Math.Max(b.shock, approach);
            if (
                allowMerge
                && a.shock == 0
                && b.shock == 0
                && Math.Max(a.r, b.r) >= 1.25 * Math.Min(a.r, b.r)
                && a.Mass + b.Mass <= Volume(Math.Max(MaxRadius * 1.35, 58))
                && approach < 440
            )
                joins.Add(new Pair { a = a, b = b });
            if (approach > 50)
                a.press = b.press = Math.Min(.12, approach * .00026);
            return;
        }
        Snowball q = a ?? b;
        var s = (a == null ? first : second).Tag as SnowSurface;
        if (s == null)
        {
            // The untagged edges are the two screen walls. Record the
            // incoming normal speed before Aether resolves the impulse.
            if (!(q is Fragment) && approach > Math.Abs(q.wallIn))
            {
                q.wallIn = Math.Sign(q.body.LinearVelocity.X) * approach;
                int route = link == null ? 0 : link.Exits.For(q.wallIn);
                if (q != gesture.Held && route != 0 && Math.Sign(route) * q.wallIn >= 24)
                {
                    var v = q.body.LinearVelocity;
                    q.route = route;
                    q.shot = new Flight
                    {
                        r = (float)q.r,
                        y = (float)(q.body.Position.Y * Scale / h),
                        vx = (float)Limit(v.X * (float)Scale, -2300, 2300),
                        vy = v.Y * (float)Scale,
                        spin = q.body.AngularVelocity,
                        angle = (float)Math.IEEERemainder(q.body.Rotation, 2 * Math.PI),
                        loose = (float)q.loose,
                        z = .5f,
                    };
                }
            }
            c.Restitution = .07f;
            c.Friction = .24f;
            return;
        }
        double ny = a == null ? normal.Y : -normal.Y;
        double x = points[0].X * Scale;
        // Let throws travel up through platforms. A shelf must never catch a
        // ball already rolling below it, even inside a narrow gap.
        if (
            s != floor
            && (
                s == q.castFrom
                || !s.Open(x)
                || !s.Open(q.x)
                || ny > -.10
                || q.body.LinearVelocity.Y < -.32f && q.bed != s
                || !(q is Fragment) && Surface(s, q.x, 0) < q.r * 2
                || q.bed != s && q.y > Surface(s, q.x, 0) + 1
                || q == gesture.Held && q.y > s.y
            )
        )
        {
            c.Enabled = false;
            return;
        }
        if (ny > -.10)
        {
            if (s != floor)
                c.Enabled = false;
            return;
        }
        if (q is Fragment && q.body.LinearVelocity.Y < 0)
        {
            c.Enabled = false;
            return;
        }
        q.support = s;
        if (q is Fragment)
            return;
        q.tangentX = -ny;
        q.tangentY = a == null ? normal.X : -normal.X;
        if (q == gesture.Held)
            return;
        double depth = Smooth(s, (int)Limit((x - s.x) * 320 / s.w, 0, 320));
        if (approach >= Strength * CriticalSpeed(Radius(q.Mass), depth))
            q.shock = Math.Max(q.shock, approach);
        if (approach > 75)
            q.press = Math.Max(q.press, Math.Min(.17, approach * .00024));
        c.Restitution = 0;
        c.Friction = (float)Limit(.82 + depth * .005, .8, 1.12);
    }

    void Fuse(Snowball a, Snowball b)
    {
        if (
            a.body == null
            || b.body == null
            || a.shock > 0
            || b.shock > 0
            || a == gesture.Held
            || b == gesture.Held
        )
            return;
        double ma = a.Mass,
            mb = b.Mass,
            m = ma + mb;
        if (
            !allowMerge
            || m > Volume(Math.Max(MaxRadius * 1.35, 58))
            || Math.Max(a.r, b.r) < 1.25 * Math.Min(a.r, b.r)
        )
            return;
        Snowball big = ma >= mb ? a : b,
            small = ma >= mb ? b : a;
        Fusions++;
        big.joining = small;
        small.joining = null;
        big.joinX = small.x - big.x;
        big.joinY = small.y - big.y;
        big.oldR = big.r;
        big.blend = 1;
        big.v = (a.v * ma + b.v * mb) / m;
        big.u = (a.u * ma + b.u * mb) / m;
        big.spin = (a.spin * ma + b.spin * mb) / m;
        big.loose += small.loose;
        big.r = Radius(m - big.loose);
        big.age = 0;
        big.press = .07;
        if (big.bed == null)
            big.bed = small.bed;
        gesture.Retarget(small, big);
        balls.Remove(small);
        bodies.Detach(small);
        bodies.Fit(big);
        big.body.LinearVelocity = Vec(big.v, big.u);
        big.body.AngularVelocity = (float)big.spin;
    }
}
