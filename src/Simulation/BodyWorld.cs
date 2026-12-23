using System;
using System.Collections.Generic;
using static SnowPhysics;
using Common = nkast.Aether.Physics2D.Common;
using Dynamics = nkast.Aether.Physics2D.Dynamics;
using PhysicsVector = nkast.Aether.Physics2D.Common.Vector2;

// Adapter between desktop units and Aether's bodies, fixtures and terrain.
internal sealed class BodyWorld
{
    readonly SurfaceSet surfaces;

    internal BodyWorld(double w, double h, SurfaceSet surfaces)
    {
        this.surfaces = surfaces;
        World.CreateEdge(Vec(0, -5000), Vec(0, h + 150));
        World.CreateEdge(Vec(w, h + 150), Vec(w, -5000));
        var baseLine = World.CreateEdge(Vec(-15, h + 1), Vec(w + 15, h + 1));
        baseLine.Tag = surfaces.Floor;
    }

    internal readonly Dynamics.World World = new Dynamics.World(
        new PhysicsVector(0, (float)(Gravity / Scale))
    );
    readonly Dictionary<SnowSurface, Bank> terrain = new Dictionary<SnowSurface, Bank>();
    readonly HashSet<SnowSurface> wanted = new HashSet<SnowSurface>();
    readonly List<SnowSurface> oldBanks = new List<SnowSurface>();

    readonly Dynamics.SolverIterations iterationsTemplate = new Dynamics.SolverIterations
    {
        VelocityIterations = 12,
        PositionIterations = 7,
        TOIVelocityIterations = 12,
        TOIPositionIterations = 8,
        AutoClearForces = true,
    };

    sealed class Bank
    {
        internal Dynamics.Body body;
        internal double[] data = new double[0];
        internal bool dirty;
        internal double left,
            width;
    }

    internal void SyncTerrain()
    {
        wanted.Clear();
        wanted.Add(surfaces.Floor);
        if (surfaces.Visible)
            wanted.Add(surfaces.Rim);
        foreach (var s in surfaces.Edges)
            if (s.y > 10)
                wanted.Add(s);
        oldBanks.Clear();
        foreach (var key in terrain.Keys)
            if (!wanted.Contains(key))
                oldBanks.Add(key);
        foreach (var key in oldBanks)
        {
            var old = terrain[key];
            if (old.body != null)
                World.Remove(old.body);
            terrain.Remove(key);
        }
        foreach (var s in wanted)
        {
            Bank bank;
            if (!terrain.TryGetValue(s, out bank))
                terrain.Add(s, bank = new Bank());
            int n = (int)Limit(Math.Ceiling(s.w / 5.2), 6, 320);
            if (bank.data.Length != n + 1)
            {
                bank.data = new double[n + 1];
                bank.dirty = true;
            }
            bool rebuild = bank.dirty || bank.left != s.x || bank.width != s.w;
            for (int i = 0; !rebuild && i <= n; i++)
            {
                double line = Surface(s, s.x + s.w * i / n, 0);
                if (Math.Abs(bank.data[i] - line) > .52)
                    rebuild = true;
            }
            if (!rebuild)
                continue;
            bank.left = s.x;
            bank.width = s.w;
            bank.dirty = false;
            if (bank.body != null)
                World.Remove(bank.body);
            var path = new Common.Vertices(n + 1);
            for (int i = 0; i <= n; i++)
            {
                double x = s.x + s.w * i / n;
                double line = bank.data[i] = Surface(s, x, 0);
                path.Add(Vec(x, line + .42));
            }
            bank.body = World.CreateBody(PhysicsVector.Zero, 0, Dynamics.BodyType.Static);
            bank.body.Tag = s;
            var shape = bank.body.CreateChainShape(path);
            shape.Friction = .82f;
            shape.Restitution = 0;
        }
    }

    internal void Fit(Snowball q)
    {
        var body = q.body;
        if (body == null)
        {
            body = q.body = World.CreateBody(
                Vec(q.x, q.y),
                (float)q.angle,
                Dynamics.BodyType.Dynamic
            );
            body.Tag = q;
            body.IsBullet = true;
            body.SleepingAllowed = false;
            body.LinearVelocity = Vec(q.v, q.u);
            body.AngularVelocity = (float)q.spin;
        }
        if (q.fixture != null && Math.Abs(q.r - q.fitted) < .22)
            return;
        if (q.fixture != null)
            body.Remove(q.fixture);
        q.fitted = q.r;
        var f = q.fixture = body.CreateCircle((float)(q.r / Scale), (float)Math.Max(.09, q.r / 18));
        f.Restitution = 0;
        f.Friction = .87f;
        if (q is Fragment)
        {
            f.CollisionCategories = Dynamics.Category.Cat3;
            f.CollidesWith = Dynamics.Category.Cat1;
            body.LinearDamping = .46f;
            body.AngularDamping = .3f;
        }
        else
        {
            f.CollisionCategories = Dynamics.Category.Cat2;
            f.CollidesWith = Dynamics.Category.Cat1 | Dynamics.Category.Cat2;
        }
    }

    internal void Detach(Snowball q)
    {
        if (q.body != null)
        {
            World.Remove(q.body);
            q.body = null;
            q.fixture = null;
        }
    }

    internal static void ReadBody(Snowball q)
    {
        PhysicsVector p = q.body.Position,
            v = q.body.LinearVelocity;
        q.x = p.X * Scale;
        q.y = p.Y * Scale;
        q.v = v.X * Scale;
        q.u = v.Y * Scale;
        q.angle = q.body.Rotation;
        q.spin = q.body.AngularVelocity;
    }

    internal void Step()
    {
        var its = iterationsTemplate;
        World.Step((float)FixedDt, ref its);
    }
}
