using System;
using System.Collections.Generic;
using System.Windows;
using static SnowPhysics;
using Joints = nkast.Aether.Physics2D.Dynamics.Joints;

internal interface ISnowballPointer
{
    Snowball Held { get; }
    Snowball Hit(Point p);
    void Grab(Snowball q, Point p);
    void Drag(Point p, double dt);
    void Release();
}

// Pointer sampling happens once per desktop frame. A drag or rolling stroke
// is then applied to each fixed step until the next sample.
internal sealed class SnowGesture : ISnowballPointer
{
    readonly double w,
        h;
    readonly Tuning options;
    readonly BodyWorld bodies;
    readonly SurfaceSet surfaces;
    readonly List<Snowball> balls;
    public Snowball Held { get; private set; }
    readonly ISnowballTransport link;
    int edgeRoute;
    double edgeSpeed,
        edgeAge;

    // A large ball touches the boundary before the pointer reaches it.
    // Keep the first impact briefly, without accumulating spring pressure.
    internal bool CatchEdge(double speed)
    {
        int route = link == null ? 0 : link.Exits.For(speed);
        if (route == 0)
            return false;
        if (edgeRoute != route && Math.Abs(speed) >= 24)
        {
            edgeSpeed = speed;
            edgeRoute = route;
            edgeAge = 0;
        }
        return true;
    }

    bool AtEdge(Snowball q) => edgeRoute < 0 ? q.x <= q.r + 3 : q.x >= w - q.r - 3;

    internal bool HasJoint => pull != null;
    internal Snowball Driven => driven;
    double last = -1000,
        ly = -1000;

    internal SnowGesture(
        double width,
        double height,
        Tuning options,
        BodyWorld bodies,
        SurfaceSet surfaces,
        List<Snowball> balls,
        ISnowballTransport link
    )
    {
        w = width;
        h = height;
        this.options = options;
        this.bodies = bodies;
        this.surfaces = surfaces;
        this.balls = balls;
        this.link = link;
    }

    internal void ReleaseSweep(Snowball q)
    {
        if (q == swept)
            swept = null;
    }

    internal void Retarget(Snowball previous, Snowball next)
    {
        if (driven == previous)
            driven = next;
        if (swept == previous)
            swept = next;
    }

    internal void ResetStroke()
    {
        swept = null;
        strokeTime = 0;
        recent = 0;
    }

    internal void UpdatePull(Snowball q)
    {
        if (q == Held && pull != null)
        {
            pull.MaxForce = q.body.Mass * 1040;
            edgeAge += FixedDt;
            if (edgeRoute != 0 && (!AtEdge(q) || link.Exits.For(edgeSpeed) != edgeRoute))
                edgeRoute = 0;
        }
    }

    internal void Apply(Snowball q, double resistance, double gravityScale, MotionFrame motion)
    {
        RollingContact.Apply(
            q,
            q == Held,
            q == driven && q.bed == sweptBed,
            drive,
            handX,
            handDirection,
            resistance,
            gravityScale,
            motion
        );
    }

    double ox,
        oy,
        cool;
    Snowball driven,
        swept;
    SnowSurface sweptBed;
    double recent;
    double drive,
        handX;
    int handDirection;
    SnowSurface lastStroke;
    double strokeTime;

    double Rest(SnowSurface s, Snowball q)
    {
        return Math.Max(q.r, Surface(s, q.x, q.r) - q.r);
    }

    public Snowball Hit(Point p)
    {
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            var q = balls[i];
            if (
                (q.bed != null || q.visitor)
                && surfaces.Shown(q)
                && new Vector(p.X - q.x, p.Y - q.y).Length <= q.r + 1
            )
                return q;
        }
        return null;
    }

    Joints.FixedMouseJoint pull;

    public void Grab(Snowball q, Point p)
    {
        if (Held != null)
            Release();

        bodies.Fit(q);
        // Store the grab point relative to the ball as it shrinks.
        edgeRoute = 0;
        Held = q;
        ox = (q.x - p.X) / q.r;
        oy = (q.y - p.Y) / q.r;
        q.bed = q.castFrom = null;
        q.age = 0;
        pull = new Joints.FixedMouseJoint(q.body, q.body.Position);
        pull.Frequency = 10f;
        pull.DampingRatio = .89f;
        pull.MaxForce = q.body.Mass * 1040;
        bodies.World.Add(pull);
        q.body.Awake = true;
    }

    public void Drag(Point p, double dt)
    {
        if (Held == null || pull == null)
            return;
        double r = Held.r;
        if (edgeRoute != 0 && (edgeRoute < 0 ? p.X + ox * r > r + 3 : p.X + ox * r < w - r - 3))
            edgeRoute = 0;
        // Let the cursor reach the wall. The solver must arrest the ball,
        // otherwise the dragging spring brakes one radius before impact.
        pull.WorldAnchorB = Vec(Limit(p.X + ox * r, 0, w), Limit(p.Y + oy * r, r, h - r));
    }

    public void Release()
    {
        if (Held == null)
            return;

        if (pull != null)
        {
            bodies.World.Remove(pull);
            pull = null;
        }
        var q = Held;
        BodyWorld.ReadBody(q);
        if (edgeRoute != 0 && edgeAge <= .10 && AtEdge(q) && link.Exits.For(edgeSpeed) == edgeRoute)
        {
            q.v = edgeSpeed;
            q.body.LinearVelocity = Vec(q.v, q.u);
        }
        edgeRoute = 0;
        double v = Math.Sqrt(q.u * q.u + q.v * q.v);
        double power = options.Scale("throw");
        if ((v > 0 && Math.Abs(power - 1) > .001) || v > 1575)
        {
            double k = Math.Min(power, 1575 / Math.Max(.0001, v));
            q.body.LinearVelocity = Vec(q.v * k, q.u * k);
        }
        Held = null;
        cool = .28;
    }

    bool InSnow(SnowSurface s, double x, double y)
    {
        if (!s.Open(x) || y > s.y + 2)
            return false;
        double surface = Surface(s, x, 0);
        return y >= Math.Min(s.y - 16, surface - 5);
    }

    void Roll(SnowSurface s, double mx, double my, double dt)
    {
        double dx = mx - last;
        if (
            !InSnow(s, last, ly)
            || !InSnow(s, Limit(mx, s.x, s.x + s.w), my)
            || Math.Abs(dx) < .45
            || Math.Abs(dx) > 230
        )
            return;
        bool ongoing = lastStroke == s && strokeTime > 0;
        lastStroke = s;
        strokeTime = .105;
        Snowball q = null;
        double best = double.MaxValue;
        if (
            recent > 0
            && sweptBed == s
            && swept != null
            && swept.body != null
            && swept.bed == s
            && s.Open(swept.x)
            && Math.Abs(swept.x - last) < swept.r + 76
        )
            q = swept;
        if (q == null)
            foreach (var z in balls)
                if (z.bed == s && Math.Abs(z.x - last) < z.r + 13 && Math.Abs(z.x - last) < best)
                {
                    best = Math.Abs(z.x - last);
                    q = z;
                }
        if (q == null)
        {
            if (ongoing)
                return;
            if (
                Math.Abs(dx) > 115
                || balls.Count >= Flight.BallLimit
                || s.snow[(int)Limit((last - s.x) * 320 / s.w, 0, 320)] < 1.15
            )
                return;
            double seed = s.Seed(last);
            if (seed < 1)
                return;
            balls.Add(
                q = new Snowball
                {
                    x = last,
                    r = seed,
                    bed = s,
                }
            );
            q.y = s.y <= 10 ? q.r : Rest(s, q);
        }
        double velocity = Limit(dx / dt, -980, 980);
        if (!ongoing || q != swept)
            drive = velocity;
        else
            drive += (velocity - drive) * (1 - Math.Exp(-dt / .026));
        handDirection = Math.Sign(dx);
        handX = mx;
        swept = driven = q;
        sweptBed = s;
        recent = .14;
        q.age = 0;
    }

    internal void Sample(double dt, double mx, double my)
    {
        cool -= dt;
        recent -= dt;
        strokeTime -= dt;
        driven = null;
        if (Held == null && cool <= 0)
        {
            var focus = surfaces.Edges.Find(s => s.preview && InSnow(s, last, ly));
            if (focus != null)
                Roll(focus, mx, my, dt);
            else if (surfaces.Visible && InSnow(surfaces.Rim, last, ly))
                Roll(surfaces.Rim, mx, my, dt);
            else if (InSnow(surfaces.Floor, last, ly))
                Roll(surfaces.Floor, mx, my, dt);
            else
                foreach (var s in surfaces.Edges)
                    if (InSnow(s, last, ly))
                    {
                        Roll(s, mx, my, dt);
                        break;
                    }
        }
        last = mx;
        ly = my;
    }
}
