using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using static DrawingTools;
using static SnowPhysics;
using Common = nkast.Aether.Physics2D.Common;
using Contacts = nkast.Aether.Physics2D.Dynamics.Contacts;
using Dynamics = nkast.Aether.Physics2D.Dynamics;
using Joints = nkast.Aether.Physics2D.Dynamics.Joints;
using PhysicsVector = nkast.Aether.Physics2D.Common.Vector2;

partial class Drift : FrameworkElement, ISurfaceMotion, ISnowWeather
{
    double ISurfaceMotion.Time => phase;
    double ISurfaceMotion.Gravity => Gravity * gravityScale;
    IReadOnlyList<Snowball> ISurfaceMotion.Balls => balls;

    void ISurfaceMotion.ReleaseSweep(Snowball q)
    {
        if (q == swept)
            swept = null;
    }

    void ISurfaceMotion.Shed(double x, double y, double amount, double speed) =>
        Shed(x, y, amount, speed);

    bool ISnowWeather.Thawing => sunAge < dayLength;
    double ISnowWeather.ThawRate => thaw;
    double ISnowWeather.Heat => sun;
    double ISnowWeather.Settling => settleRate;
    bool ISnowWeather.Storming => gust > .001;

    double ISnowWeather.Warmth(double x) => Warmth(x);

    double ISnowWeather.LowSun(double x, double y) => LowSun(x, y);

    double ISnowWeather.Band(double x, double y) => Band(x, y);

    void ISnowWeather.MeltOn(SnowSurface shelf, double x, double amount) =>
        water.MeltOn(shelf, x, amount);

    readonly Meltwater water;
    readonly SnowRenderer renderer;
    public double OutletHeight
    {
        get => water.OutletHeight;
        set => water.OutletHeight = value;
    }
    internal readonly Tuning options;
    double gravityScale = 1,
        resistance = 1,
        shatter = 1,
        fallSpeed = 1,
        flakeSize = 1,
        settleRate = 1;
    double heatScale = 1,
        thaw = 1,
        dayLength = 21,
        stormLength = 14,
        windSpeed = 1,
        airCount = 1;
    double maxRadius = 43;
    bool allowMerge = true;
    bool allowWater = true,
        allowSun = true,
        allowStorm = true;

    public void Configure()
    {
        double oldDay = dayLength,
            oldStorm = stormLength;
        Count = options["flakes"];
        fallSpeed = options.Scale("fall");
        flakeSize = options.Scale("size");
        settleRate = options.Scale("settle");
        bool previous = Automatic;
        Automatic = options.Is("auto");
        Strong = options.Is("strong");
        dayLength = options["day"];
        stormLength = options["stormTime"];
        windSpeed = options.Scale("wind");
        airCount = options.Scale("powder");
        stormRadius = Limit(w * .135, 92, 215) * options.Scale("width");
        gravityScale = options.Scale("gravity");
        resistance = options.Scale("friction");
        if (!options.Is("motion"))
            motion = MotionFrame.Level;
        world.Gravity = Vec(
            Gravity * gravityScale * motion.side,
            Gravity * gravityScale * motion.down
        );
        shatter = options.Scale("strength");
        allowMerge = options.Is("merge");
        maxRadius = options["maxRadius"];
        thaw = options.Scale("thaw");
        heatScale = options.Scale("heat");
        water.Configure(gravityScale, options["flow"], options.Is("water"));
        bool hadWeather = allowSun || allowStorm;
        if (allowWater && !options.Is("water"))
            tailLeft = tailRight = 0;
        allowWater = options.Is("water");
        allowSun = options.Is("sun");
        allowStorm = options.Is("storm");
        if (!allowStorm)
            focusDelay = -1;
        if (sunAge < oldDay)
        {
            sunAge *= dayLength / oldDay;
            nextWeather = dayLength - sunAge + options["calm"];
        }
        else if (stormAge < oldStorm + .4)
        {
            stormAge *= stormLength / oldStorm;
            untilSun = stormLength + .4 - stormAge;
        }
        else
        {
            sunAge = 1000;
            if (calm != options["calm"])
                nextWeather = Math.Max(0, nextWeather + options["calm"] - calm);
        }
        calm = options["calm"];
        if (
            (previous && !Automatic)
            || (!allowSun && sunAge < dayLength)
            || (!allowStorm && !double.IsInfinity(untilSun))
        )
            StopWeather();
        if (
            (!previous || !hadWeather)
            && Automatic
            && sunAge >= dayLength
            && stormAge > stormLength
        )
            nextWeather = calm;
        UpdateSun();
        Adjust(floor);
        foreach (var shelf in windows.Values)
            Adjust(shelf);
        foreach (var shelf in inputs.Values)
            Adjust(shelf);
        if (rim != null)
            Adjust(rim);
        SelectSolver();
    }

    SnowSurface Adjust(SnowSurface s)
    {
        s.maxBall = maxRadius;
        double old = s.heightLimit;
        s.heightLimit = options["height"];
        if (old > s.heightLimit)
        {
            // Shave only the excess and keep the simulation and artwork on the same surface.
            for (int i = 0; i <= 320; i++)
                if (s.snow[i] > s.Ceiling)
                {
                    double excess = s.snow[i] - s.Ceiling;
                    s.snow[i] = s.Ceiling;
                    water.MeltOn(s, s.x + s.w * i / 320, excess * s.w / 320 * 24);
                }
        }
        return s;
    }

    internal byte MobileWeather
    {
        get
        {
            return (byte)(
                sunAge < dayLength ? 2
                : stormAge < stormLength ? 1
                : 0
            );
        }
    }
    internal string WeatherName
    {
        get
        {
            return focusDelay >= 0 ? "準備降暴雪"
                : sunAge < dayLength
                    ? (
                        sunAge < dayLength * .16 ? "日出"
                        : sunAge > dayLength * .84 ? "日落"
                        : "晴天"
                    )
                : stormAge < stormLength ? "暴風雪"
                : "一般飄雪";
        }
    }

    internal void StormHere()
    {
        focusDelay = -1;
        StartStorm(w * .48, h * .73);
    }

    readonly WindowSurfaces layout;
    Dictionary<IntPtr, SnowSurface> windows => layout.windows;
    List<SnowSurface> edges => layout.edges;

    public void Windows(List<Pane> panes, IntPtr drag = default(IntPtr), double sample = 0)
    {
        layout.Update(panes, drag, sample, options.Is("shakeWindow"));
    }

    bool Shown(Snowball q)
    {
        return q.bed == null
            || q.bed == floor
            || ((!q.bed.input || q.bed == rim) && (q.bed != rim || visible) && q.bed.Open(q.x));
    }

    readonly Dynamics.World world = new Dynamics.World(
        new PhysicsVector(0, (float)(Gravity / Scale))
    );
    readonly Dictionary<SnowSurface, Bank> terrain = new Dictionary<SnowSurface, Bank>();
    readonly HashSet<SnowSurface> wanted = new HashSet<SnowSurface>();
    readonly List<SnowSurface> oldBanks = new List<SnowSurface>();
    readonly List<Pair> joins = new List<Pair>();
    readonly Dynamics.SolverIterations iterationsTemplate = new Dynamics.SolverIterations
    {
        VelocityIterations = 12,
        PositionIterations = 7,
        TOIVelocityIterations = 12,
        TOIPositionIterations = 8,
        AutoClearForces = true,
    };
    double remainder;
    int stepsTaken,
        contactsSeen;

    sealed class Bank
    {
        internal Dynamics.Body body;
        internal double[] data = new double[0];
        internal bool dirty;
        internal double left,
            width;
    }

    struct Pair
    {
        public Snowball a,
            b;
    }

    void SetupWorld()
    {
        world.ContactManager.PreSolve += Contact;
        world.CreateEdge(Vec(0, -5000), Vec(0, h + 150));
        world.CreateEdge(Vec(w, h + 150), Vec(w, -5000));
        var baseLine = world.CreateEdge(Vec(-15, h + 1), Vec(w + 15, h + 1));
        baseLine.Tag = floor;
    }

    void SyncTerrain()
    {
        wanted.Clear();
        wanted.Add(floor);
        if (visible)
            wanted.Add(rim);
        foreach (var s in edges)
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
                world.Remove(old.body);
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
                world.Remove(bank.body);
            var path = new Common.Vertices(n + 1);
            for (int i = 0; i <= n; i++)
            {
                double x = s.x + s.w * i / n;
                double line = bank.data[i] = Surface(s, x, 0);
                path.Add(Vec(x, line + .42));
            }
            bank.body = world.CreateBody(PhysicsVector.Zero, 0, Dynamics.BodyType.Static);
            bank.body.Tag = s;
            var shape = bank.body.CreateChainShape(path);
            shape.Friction = .82f;
            shape.Restitution = 0;
        }
    }

    void Fit(Snowball q)
    {
        var body = q.body;
        if (body == null)
        {
            body = q.body = world.CreateBody(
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

    void Detach(Snowball q)
    {
        if (q == held)
            Release();
        if (q.body != null)
        {
            world.Remove(q.body);
            q.body = null;
            q.fixture = null;
        }
    }

    static void ReadBody(Snowball q)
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
        contactsSeen++;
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
            if (a == held || b == held)
                return;
            if (approach >= shatter * CriticalSpeed(Radius(a.Mass), 0) && a.bed == null)
                a.shock = Math.Max(a.shock, approach);
            if (approach >= shatter * CriticalSpeed(Radius(b.Mass), 0) && b.bed == null)
                b.shock = Math.Max(b.shock, approach);
            if (
                allowMerge
                && a.shock == 0
                && b.shock == 0
                && Math.Max(a.r, b.r) >= 1.25 * Math.Min(a.r, b.r)
                && a.Mass + b.Mass <= Volume(Math.Max(maxRadius * 1.35, 58))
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
                int route = link == null ? 0 : link.ExitRoute;
                if (q != held && route != 0 && Math.Sign(route) * q.wallIn >= 24)
                {
                    var v = q.body.LinearVelocity;
                    q.route = route;
                    q.shot = new Flight
                    {
                        r = (float)q.r,
                        y = (float)(q.body.Position.Y * Scale / h),
                        vx = v.X * (float)Scale,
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
                || q == held && q.y > s.y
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
        if (q == held)
            return;
        double depth = Smooth(s, (int)Limit((x - s.x) * 320 / s.w, 0, 320));
        if (approach >= shatter * CriticalSpeed(Radius(q.Mass), depth))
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
            || a == held
            || b == held
        )
            return;
        double ma = a.Mass,
            mb = b.Mass,
            m = ma + mb;
        if (
            !allowMerge
            || m > Volume(Math.Max(maxRadius * 1.35, 58))
            || Math.Max(a.r, b.r) < 1.25 * Math.Min(a.r, b.r)
        )
            return;
        Snowball big = ma >= mb ? a : b,
            small = ma >= mb ? b : a;
        fusions++;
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
        if (driven == small)
            driven = big;
        if (swept == small)
            swept = big;
        balls.Remove(small);
        Detach(small);
        Fit(big);
        big.body.LinearVelocity = Vec(big.v, big.u);
        big.body.AngularVelocity = (float)big.spin;
    }

    readonly List<Snowball> balls = new List<Snowball>();
    SnowSurface floor,
        rim;
    readonly Dictionary<IntPtr, SnowSurface> inputs = new Dictionary<IntPtr, SnowSurface>();

    internal void TrackSurface(IntPtr owner, Rect b)
    {
        if (b.IsEmpty)
        {
            visible = false;
            return;
        }
        if (!inputs.TryGetValue(owner, out rim))
        {
            if (inputs.Count >= 12)
            {
                var key = new List<IntPtr>(inputs.Keys)[0];
                foreach (var z in balls)
                    if (z.bed == inputs[key])
                        Detach(z);
                balls.RemoveAll(ball => ball.bed == inputs[key]);
                inputs.Remove(key);
            }
            Track(b);
            if (rim != null)
            {
                rim.input = true;
                inputs[owner] = rim;
            }
        }
        else
            Track(b);
    }

    bool visible;

    public Snowball held;
    public bool Active
    {
        get
        {
            if (InVolume)
                return true;
            if (
                held != null
                || gust > .01
                || sunAge < dayLength
                || fragments.Count > 0
                || driven != null
            )
                return true;
            foreach (var q in balls)
                if (q.bed == null || Math.Abs(q.v) > .1 || q.blend > 0 || q.loose > .08)
                    return true;
            return false;
        }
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

    public void Track(Rect b)
    {
        visible = !b.IsEmpty && b.Width > 90;
        if (!visible)
            return;
        double width = b.Width - 26;
        if (rim == null)
        {
            rim = Adjust(new SnowSurface(width, b.Top));
            rim.input = true;
        }
        rim.MoveTo(b.Left + 13, b.Top + .6, width, this);
        rim.pieces = null;
        foreach (var rect in layout.popups)
        {
            if (rect.Top > rim.y || rect.Bottom < rim.y)
                continue;
            if (rim.pieces == null)
                rim.pieces = new List<Rect> { new Rect(rim.x, 0, rim.w, h) };
            for (int k = rim.pieces.Count - 1; k >= 0; k--)
            {
                var strip = rim.pieces[k];
                if (strip.Right <= rect.Left || strip.Left >= rect.Right)
                    continue;
                rim.pieces.RemoveAt(k);
                if (strip.Left < rect.Left)
                    rim.pieces.Add(new Rect(strip.Left, 0, rect.Left - strip.Left, h));
                if (strip.Right > rect.Right)
                    rim.pieces.Add(new Rect(rect.Right, 0, strip.Right - rect.Right, h));
            }
        }
    }

    public Snowball Hit(Point p)
    {
        if (InVolume)
            return Hit3(p);
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            var q = balls[i];
            if (
                (q.bed != null || q.visitor)
                && Shown(q)
                && new Vector(p.X - q.x, p.Y - q.y).Length <= q.r + 1
            )
                return q;
        }
        return null;
    }

    Joints.FixedMouseJoint pull;

    public void Grab(Snowball q, Point p)
    {
        if (held != null)
            Release();
        if (InVolume)
        {
            held = q;
            ox = (q.x - p.X) / q.r;
            oy = (q.y - p.Y) / q.r;
            drag3X = (float)q.x;
            drag3Y = (float)q.y;
            return;
        }
        Fit(q);
        // Store the grab point relative to the ball as it shrinks.
        held = q;
        ox = (q.x - p.X) / q.r;
        oy = (q.y - p.Y) / q.r;
        q.bed = q.castFrom = null;
        q.age = 0;
        pull = new Joints.FixedMouseJoint(q.body, q.body.Position);
        pull.Frequency = 10f;
        pull.DampingRatio = .89f;
        pull.MaxForce = q.body.Mass * 1040;
        world.Add(pull);
        q.body.Awake = true;
    }

    public void Drag(Point p, double dt)
    {
        if (InVolume && held != null)
        {
            drag3X = (float)Limit(p.X + ox * held.r, 0, w);
            drag3Y = (float)Limit(p.Y + oy * held.r, 0, h);
            return;
        }
        if (held == null || pull == null)
            return;
        double r = held.r;
        // Let the cursor reach the wall. The solver must arrest the ball,
        // otherwise the dragging spring brakes one radius before impact.
        pull.WorldAnchorB = Vec(Limit(p.X + ox * r, 0, w), Limit(p.Y + oy * r, r, h - r));
    }

    public void Release()
    {
        if (held == null)
            return;
        if (InVolume)
        {
            held = null;
            return;
        }
        if (pull != null)
        {
            world.Remove(pull);
            pull = null;
        }
        var q = held;
        ReadBody(q);
        double v = Math.Sqrt(q.u * q.u + q.v * q.v);
        double power = options.Scale("throw");
        if ((v > 0 && Math.Abs(power - 1) > .001) || v > 1575)
        {
            double k = Math.Min(power, 1575 / Math.Max(.0001, v));
            q.body.LinearVelocity = Vec(q.v * k, q.u * k);
        }
        held = null;
        cool = .28;
    }

    void Evolve(double dt)
    {
        if (balls.Count == 0 && fragments.Count == 0)
        {
            remainder = 0;
            return;
        }
        remainder += dt;
        if (remainder + 1e-10 < FixedDt)
            return;
        SyncTerrain();
        while (remainder + 1e-10 >= FixedDt)
        {
            remainder -= FixedDt;
            Simulate();
        }
    }

    void Simulate()
    {
        stepsTaken++;
        const double dt = FixedDt;
        joins.Clear();
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            var q = balls[i];
            q.press *= Math.Exp(-dt * 14);
            if (q.joining != null)
            {
                q.blend = Math.Max(0, q.blend - dt / .32);
                if (q.blend <= 0)
                    q.joining = null;
            }
            double originalMass = q.Mass;
            if (q != held)
            {
                q.age += dt;
                if (q.age > 90)
                    q.r -= dt * 1.2;
            }
            if (sun > 0)
            {
                double direct = DirectHeat(q, solar);
                q.r -=
                    dt
                    * thaw
                    * (
                        sun * (1.94 + 2.1 * Warmth(q.x) + 24 * heatScale * direct)
                        + 8 * LowSun(q.x, q.y)
                    );
                q.loose *= Math.Exp(-dt * sun * thaw * (2 + 8 * heatScale * direct));
            }
            double liquid = originalMass - (q.r < 1 ? 0 : q.Mass);
            if (liquid > 0)
                water.MeltOrb(q, liquid);
            if (q.r < 1)
            {
                balls.RemoveAt(i);
                Detach(q);
                continue;
            }
            if (q.loose > .001)
            {
                double old = q.r;
                double settled = q.loose * (1 - Math.Exp(-dt / .12));
                q.r = Radius(Volume(q.r) + settled);
                q.loose -= settled;
                if (q.body != null && q != held)
                {
                    // Accreted snow is initially stationary. The growing
                    // radius also reduces the spin needed for pure rolling.
                    double ratio = old / q.r,
                        slow = ratio * ratio * ratio;
                    q.body.LinearVelocity = Vec(q.v * slow, q.u);
                    q.body.AngularVelocity = (float)(q.spin * slow * ratio);
                }
            }
            Fit(q);
            var b = q.body;
            if (q == held && pull != null)
                pull.MaxForce = b.Mass * 1040;
            if (q.bed != null && (q.x < q.bed.x || q.x > q.bed.x + q.bed.w))
                q.bed = null;
            bool active = Shown(q);
            if (b.Enabled != active)
                b.Enabled = active;
            if (!active)
                continue;
            q.support = null;
            q.shock = 0;
            q.wallIn = 0;
            q.route = 0;
            if (allowWater)
                water.WaterForce(q);
            RollingContact.Apply(
                q,
                q == held,
                q == driven && q.bed == sweptBed,
                drive,
                handX,
                handDirection,
                resistance,
                gravityScale,
                motion
            );
        }
        for (int i = 0; i < fragments.Count; i++)
        {
            var f = fragments[i];
            Fit(f);
            f.support = null;
            f.body.ApplyForce(Vec(Breeze(f.x, f.y) * .3 * f.body.Mass, 0));
        }
        var its = iterationsTemplate;
        world.Step((float)dt, ref its);
        for (int i = fragments.Count - 1; i >= 0; i--)
        {
            var f = fragments[i];
            ReadBody(f);
            SnowSurface land = f.support;
            if (land == null && f.y < h)
                continue;
            if (land == null)
                land = floor;
            land.Deposit(f.x, f.volume, Math.Max(4, Radius(f.volume) * 1.65));
            returned += f.volume;
            Detach(f);
            fragments.RemoveAt(i);
        }
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            var q = balls[i];
            if (!q.body.Enabled)
                continue;
            double before = q.x;
            ReadBody(q);
            // Capture the pre-impact velocity in PreSolve. Only detach a body
            // after Aether has unlocked and the active link accepted the shot.
            if (q.route != 0 && link != null && link.Depart(q.shot, q.route))
            {
                if (q == driven)
                    driven = null;
                if (q == swept)
                    swept = null;
                balls.RemoveAt(i);
                Detach(q);
                continue;
            }
            if (q.wallIn != 0 && RollingContact.WallFracture(q, shatter))
            {
                Burst(q, Math.Abs(q.wallIn), Math.Sign(q.wallIn));
                continue;
            }
            if (q == held)
                continue;
            if (q.shock > 0)
            {
                Burst(q, q.shock);
                continue;
            }
            RollingContact.Finish(q, before, q == driven, maxRadius);
        }
        foreach (var pair in joins)
            Fuse(pair.a, pair.b);
    }

    class Fragment : Snowball
    {
        public double volume;
    }

    readonly List<Fragment> fragments = new List<Fragment>();
    double released,
        returned;
    int breaks,
        fusions;

    void Shed(double at, double level, double amount, double speed)
    {
        if (amount <= 0)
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
        released += amount;
        fragments.Add(fragment);
    }

    void Burst(Snowball q, double speed, int wall = 0)
    {
        if (!balls.Remove(q))
            return;
        Detach(q);
        double material = q.Mass,
            radius = Radius(material);
        released += material;
        breaks++;
        int count = (int)Limit(14 + radius * 1.95, 19, 105);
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
            fragments.Add(piece);
        }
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
                || balls.Count >= 32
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

    void Physics(double dt, double mx, double my)
    {
        foreach (var s in edges)
            s.Refill(dt, this);
        floor.Refill(dt, this);
        if (visible)
            rim.Refill(dt, this);
        if (sunAge < dayLength)
        {
            foreach (var s in inputs.Values)
                if (!visible || s != rim)
                    s.Refill(dt, this);
            foreach (var s in windows.Values)
                if (!edges.Contains(s))
                    s.Refill(dt, this);
        }
        cool -= dt;
        recent -= dt;
        strokeTime -= dt;
        driven = null;
        if (held == null && cool <= 0)
        {
            var focus = edges.Find(s => s.preview && InSnow(s, last, ly));
            if (focus != null)
                Roll(focus, mx, my, dt);
            else if (visible && InSnow(rim, last, ly))
                Roll(rim, mx, my, dt);
            else if (InSnow(floor, last, ly))
                Roll(floor, mx, my, dt);
            else
                foreach (var s in edges)
                    if (InSnow(s, last, ly))
                    {
                        Roll(s, mx, my, dt);
                        break;
                    }
        }
        last = mx;
        ly = my;
        Evolve(dt);
    }

    // Sunlight replaces all sources of precipitation. A visible wave of
    // thaw moves with the sun, and a shaded area still receives diffuse light.
    const double Day = 21;
    double calm = 5,
        sunAge = 1000,
        sun,
        untilSun = double.PositiveInfinity;
    SolarPath solar;
    double SunX
    {
        get { return solar.position.X; }
    }
    double SunY
    {
        get { return solar.position.Y; }
    }

    void UpdateSun()
    {
        solar = SolarPath.At(options, w, h, SunRadius, sunAge / dayLength);
        sun = allowSun && sunAge < dayLength ? solar.heat : 0;
    }

    double LowSun(double x, double y)
    {
        if (sun <= 0 || solar.grazing <= 0)
            return 0;
        double dx = (x - SunX) / Math.Max(65, w * .142),
            dy = (h - y) / Math.Max(86, h * .36);
        double falloff = 1 / (1 + dx * dx + dy * dy);
        return solar.grazing * falloff * falloff;
    }

    double Warmth(double x)
    {
        double t = (x - SunX) / Math.Max(118, w * .21);
        return 1 / (1 + t * t * 1.55);
    }

    public void StartSun()
    {
        if (!allowSun)
            return;
        stormAge = 99;
        untilSun = double.PositiveInfinity;
        focusDelay = -1;
        gust = emit = 0;
        squall.Clear();
        sunAge = 0;
        UpdateSun();
        nextWeather = dayLength + calm;
    }

    public bool Automatic = true;
    public bool Strong;
    double gust,
        stormX,
        stormY,
        stormAge = 99,
        nextWeather = 5,
        focusDelay = -1,
        stormRadius,
        lean,
        windPhase;
    readonly Random wind = new Random(726);
    readonly List<Flake> squall = new List<Flake>();
    double emit;

    public void StopWeather()
    {
        stormAge = 99;
        sunAge = 1000;
        sun = 0;
        gust = emit = 0;
        squall.Clear();
        untilSun = double.PositiveInfinity;
        focusDelay = -1;
        nextWeather = calm;
    }

    public void TargetStorm()
    {
        if (allowStorm)
            focusDelay = 3;
    }

    public void StartStorm(double x, double y)
    {
        if (!allowStorm)
            return;
        sunAge = 1000;
        sun = 0;
        untilSun = stormLength + .4;
        stormAge = 0;
        stormX = Limit(x, 0, w);
        stormY = Limit(y, 0, h);
        stormRadius = Limit(w * .135, 92, 215) * options.Scale("width");
        lean = wind.Next(2) == 0 ? -1 : 1;
        windPhase = wind.NextDouble() * 6.28;
        nextWeather = double.PositiveInfinity;
        calm = options["calm"];
        wind.NextDouble(); // preserve seeded snowfall distribution across versions
    }

    double Axis(double y)
    {
        return stormX
            + (y - stormY) * lean * .17
            + Math.Sin(stormAge * .57 + y * .009 + windPhase) * stormRadius * .19;
    }

    double Band(double x, double y)
    {
        if (gust < .001)
            return 0;
        double d = (x - Axis(y)) / stormRadius;
        if (Math.Abs(d) > 1.4)
            return 0;
        double t = Math.Max(0, 1 - d * d * .51);
        return gust * t * t * (.78 + .22 * Math.Cos(d * 5 + stormAge * .43));
    }

    double Breeze(double x, double y)
    {
        return Band(x, y)
            * (lean * (56 + 29 * Math.Cos(stormAge * 1.3)) + Math.Sin(y * .035 + phase * 3) * 31);
    }

    void Weather(double dt, double mx, double my)
    {
        nextWeather -= dt;
        stormAge += dt;
        sunAge += dt;
        untilSun -= dt;
        if (focusDelay >= 0)
        {
            focusDelay -= dt;
            if (focusDelay < 0)
                StartStorm(mx, my);
        }
        else if (untilSun <= 0)
        {
            if (allowSun)
                StartSun();
            else
                StopWeather();
        }
        else if (Automatic && nextWeather <= 0)
        {
            if (allowStorm)
                StartStorm(w * (.16 + .68 * wind.NextDouble()), h * .73);
            else if (allowSun)
                StartSun();
            else
                nextWeather = calm;
        }
        if (sunAge < dayLength)
            UpdateSun();
        else
            sun = 0;
        gust = allowStorm
            ? Ease(stormAge / 2.3) * Ease((stormLength - stormAge) / 3) * (Strong ? 1.35 : 1)
            : 0;
        emit += gust * dt * (Count < 60 ? 25 : 54);
        while (emit >= 1)
        {
            emit--;
            if (squall.Count >= 310)
                break;
            double y = wind.NextDouble() * (h + 72) - 72;
            double x = Axis(y) + (wind.NextDouble() + wind.NextDouble() - 1) * stormRadius * 1.18;
            double a = wind.NextDouble();
            squall.Add(
                new Flake
                {
                    x = x,
                    y = y,
                    r = .62 + 1.75 * a,
                    v = 82 + a * 91,
                    t = wind.NextDouble() * 6.28,
                    ink = flakes[wind.Next(84)].ink,
                }
            );
        }
        for (int i = squall.Count - 1; i >= 0; i--)
        {
            var f = squall[i];
            double old = f.y;
            f.age += dt;
            f.x += dt * (Breeze(f.x, f.y) + Math.Sin(phase * 4 + f.t) * 24);
            f.y += dt * (f.v + 11 * Math.Cos(phase * 3 + f.t));
            SnowSurface land = null;
            foreach (var s in edges)
                land = Catch(s, f, old, land);
            if (visible)
                land = Catch(rim, f, old, land);
            land = Catch(floor, f, old, land);
            if (!InVolume && land != null && settleRate > 0)
                land.Settle(f.x, f.r * settleRate);
            if (land != null || f.y >= h || f.x < -8 || f.x > w + 8 || f.age > 6)
                squall.RemoveAt(i);
        }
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

    void Sweep(double dt)
    {
        if (gust < .001)
        {
            spindrift = null;
            return;
        }
        int count = (int)Limit(
            1350
                * h
                / 700.0
                * (stormRadius / 160.0)
                * (Count < 60 ? .57 : 1)
                * (Strong ? 1.42 : 1)
                * airCount,
            65,
            4200
        );
        double span = Math.Max(stormRadius * 2.18, 208);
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
        double t = stormAge;
        pulse = .75 + .22 * Math.Sin(3.3 * t + windPhase) + .145 * Math.Sin(5.2 * t + 1.3);
        for (int i = 0; i < count; i++)
        {
            var p = spindrift[i];
            double layer = 205 + p.z * 538;
            double twist = t * 3.8 + p.y * .026 + p.seed * .37;
            double wave = Math.Sin(twist + p.x * .009);
            p.vx =
                lean * layer * (.46 + .63 * pulse + .24 * wave) * (Strong ? 1.31 : 1) * windSpeed;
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
        if (spindrift == null || gust < .001)
            return;
        double span = Math.Max(stormRadius * 2.18, 208),
            clock = stormAge;
        g.PushOpacity(Math.Min(1, gust) * Math.Min(1, .62 + .43 * pulse));
        for (int i = 0; i < 6; i++)
        {
            double y = (h + 190) * ((clock * .069 + i * .1667) % 1) - 95;
            double center = Axis(y) + stormRadius * .51 * Math.Sin(clock * 2.5 + i * 2.3);
            g.PushTransform(new RotateTransform(lean * 19, center, y));
            g.DrawEllipse(
                mist,
                null,
                new Point(center, y),
                stormRadius * 1.68,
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
            double x = Axis(p.y) + p.x;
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
        Lift(g, floor);
        if (visible)
            Lift(g, rim);
        foreach (var s in edges)
            if (s.y > 12)
                Lift(g, s);
        g.Pop();
    }

    void Lift(DrawingContext g, SnowSurface shelf)
    {
        double axis = Axis(shelf.y);
        if (axis < shelf.x - 2 * stormRadius || axis > shelf.x + shelf.w + 2 * stormRadius)
            return;
        for (int i = 0; i < 68; i++)
        {
            double f = (stormAge * (.9 + i % 5 * .24) + i * .61803) % 1;
            double seed = (i * .38197) % 1;
            double x = axis + stormRadius * (seed * 2 - 1) + lean * (f - .5) * (100 + 17 * (i % 7));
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
                new Point(x - lean * (1.8 + i % 6), y + 2.4 * Math.Cos(f * Math.PI))
            );
        }
    }

    void DrawWeather(DrawingContext g)
    {
        Whiteout(g);
        foreach (var f in squall)
        {
            double r = f.r * Ease(f.age * 3) * Ease((6 - f.age) * 2);
            double slant = (Breeze(f.x, f.y) + Math.Sin(phase * 4 + f.t) * 24) / f.v;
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

    readonly Random random = new Random(125);
    readonly Flake[] flakes = new Flake[240];

    double w,
        h,
        last = -1000,
        ly = -1000,
        phase;
    public int Count = 84;
    readonly ISnowballTransport link;

    public Drift(
        double width,
        double height,
        Tuning values = null,
        ISnowballTransport connection = null
    )
    {
        link = connection;
        Loaded += delegate
        {
            presentLive = true;
        };
        Unloaded += delegate
        {
            presentLive = false;
        };
        options = values ?? new Tuning();
        enableDesktop = values != null;
        w = width;
        h = height;
        floor = new SnowSurface(w, h) { ground = true };
        layout = new WindowSurfaces(
            w,
            h,
            this,
            span => Adjust(new SnowSurface(span, 0)),
            FlingWindow
        );
        water = new Meltwater(
            w,
            h,
            options,
            floor,
            edges,
            balls,
            Shown,
            () => visible ? rim : null,
            () => motion
        );
        renderer = new SnowRenderer(w, flakes, balls, Shown, water);
        SetupWorld();
        Configure();

        var more = new Random(7614);
        for (int i = 0; i < flakes.Length; i++)
        {
            var generator = i < 84 ? random : more;
            double s = generator.NextDouble();
            flakes[i] = new Flake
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

    public void Step(double dt, double mx, double my)
    {
        if (link != null)
        {
            Flight shot;
            for (int i = 0; i < 4 && link.Take(out shot); i++)
                Enter(shot);
        }
        phase += dt;
        Weather(InVolume ? WeatherInterval() : dt, mx, my);
        Sweep(dt);
        for (int i = 0; i < Count; i++)
            Fall(flakes[i], dt);
        if (InVolume)
            VolumeStep(dt, mx, my);
        else
        {
            Physics(dt, mx, my);
            if (allowWater)
                water.Flow(dt);
        }
        InvalidateVisual();
    }

    internal void Enter(Flight shot)
    {
        if (InVolume)
        {
            fluid.Enter(shot);
            return;
        }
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
        balls.Add(q);
        Fit(q);
    }

    internal void LaunchTrial()
    {
        int route = link == null ? 0 : link.ExitRoute;
        if (route == 0)
            return;
        Enter(
            new Flight
            {
                y = (float)Math.Max(.32, (h - 108) / h),
                r = 15,
                vx = 690 * Math.Sign(route),
                vy = -230,
                spin = 9 * Math.Sign(route),
                z = .5f,
                inset = (float)Math.Min(170, w * .2),
            }
        );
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

    void Fall(Flake f, double dt)
    {
        double old = f.y;
        f.y += dt * f.v * fallSpeed;
        f.x +=
            dt
            * (
                Breeze(f.x, f.y) * .58
                + 6 * Math.Sin(phase * .52)
                + 11 * Math.Sin(phase * 1.4 + f.t)
                + motion.side * f.v * 1.35
            );
        if (f.x < 0)
            f.x += w;
        if (f.x > w)
            f.x -= w;
        SnowSurface contact = null;
        if (f.r > 1.06)
        {
            foreach (var s in edges)
                contact = Catch(s, f, old, contact);
            if (visible)
                contact = Catch(rim, f, old, contact);
        }
        contact = Catch(floor, f, old, contact);
        if (contact != null || f.y >= h)
        {
            if (!InVolume && sunAge >= dayLength && settleRate > 0)
                (contact ?? floor).Settle(f.x, f.r * settleRate);
            f.x = random.NextDouble() * w;
            f.y = -3;
        }
    }

    // Small wind-blown grains appear near a new ledge, settle into its surface
    // and taper off once a continuous bank has formed.
    public Geometry panelMask;

    protected override void OnRender(DrawingContext g)
    {
        if (OutletHeight > 0)
            g.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        if (panelMask != null)
            g.PushClip(panelMask);
        Sunlight(g);
        if (sun < 1)
        {
            if (sun > 0)
                g.PushOpacity(1 - sun);
            for (int i = 0; i < Count; i++)
            {
                Flake f = flakes[i];
                g.DrawEllipse(
                    f.ink,
                    null,
                    new Point(f.x, f.y),
                    f.r * .84 * flakeSize,
                    f.r * flakeSize
                );
            }
            if (sun > 0)
                g.Pop();
            DrawWeather(g);
        }
        if (InVolume)
        {
            Render3(g);
            return;
        }
        renderer.BeginFrame(solar, allowSun && sunAge < dayLength, settleRate);
        if (allowWater)
            water.DrawWater(g);
        foreach (var q in balls)
        {
            if (!Shown(q) || q.bed == null)
                continue;
            renderer.Lump(g, q);
        }
        if (panelMask != null)
            g.Pop();
        foreach (var q in balls)
            if (q.bed == null)
                renderer.Lump(g, q);
        renderer.DrawFragments(g, fragments);
        if (panelMask != null)
            g.PushClip(panelMask);
        if (allowWater)
            water.DrawPools(g, solar, sunAge < dayLength);
        foreach (var s in edges)
        foreach (var part in s.pieces)
        {
            g.PushClip(new RectangleGeometry(part));
            renderer.ShelfArt(g, s);
            g.Pop();
        }
        renderer.ShelfArt(g, floor);
        if (visible)
        {
            if (rim.pieces == null)
                renderer.ShelfArt(g, rim);
            else
                foreach (var part in rim.pieces)
                {
                    g.PushClip(new RectangleGeometry(part));
                    renderer.ShelfArt(g, rim);
                    g.Pop();
                }
        }
        if (panelMask != null)
            g.Pop();
        if (OutletHeight > 0)
        {
            g.Pop();
            if (allowWater)
                water.DrawOutlets(g);
        }
    }

    Volume3 fluid;
    bool enableDesktop;
    int spatialKey;
    readonly Dictionary<SnowSurface, int> ids3 = new Dictionary<SnowSurface, int>();
    readonly List<SnowSurface> old3 = new List<SnowSurface>();
    readonly List<Volume3.Ledge> strips3 = new List<Volume3.Ledge>();
    readonly HashSet<SnowSurface> used3 = new HashSet<SnowSurface>();
    float drag3X,
        drag3Y;
    int lastLeft,
        lastRight;
    double tailLeft,
        tailRight,
        lastTick;

    double WeatherInterval()
    {
        // Run weather on simulation time even if dense fluid frames take
        // longer to compute than a desktop refresh.
        double now = fluid.Last.time;
        double dt = Math.Max(0, now - lastTick);
        lastTick = now;
        return dt;
    }

    public bool InVolume
    {
        get { return fluid != null; }
    }
    public string VolumeLabel
    {
        get
        {
            if (fluid == null)
                return volumeError ? "3D 模組載入失敗，使用二維模式" : "二維模式";
            var s = fluid.Last;
            return string.Format(
                "{0}   {1} FPS   雪 {2:N0}   水 {3:N0}   球 {4}",
                fluid.Reduced ? "流暢" : "自訂",
                fluid.FrameRate,
                s.snow,
                s.water,
                s.balls
            );
        }
    }
    bool volumeError;

    public void CloseVolume()
    {
        if (fluid == null)
            return;
        held = null;
        fluid.OnFrame = null;
        fluid.Dispose();
        fluid = null;
        ids3.Clear();
        lastLeft = lastRight = 0;
        tailLeft = tailRight = lastTick = 0;
    }

    void SelectSolver()
    {
        if (!enableDesktop)
            return;
        if (!options.Is("volume"))
        {
            CloseVolume();
            volumeError = false;
            return;
        }
        if (fluid != null && fluid.Reduced != options.Is("smooth3"))
            CloseVolume();
        if (fluid != null || volumeError)
            return;
        if (held != null)
            Release();
        fluid = new Volume3(
            w,
            h,
            (int)Math.Ceiling(w),
            (int)Math.Ceiling(h),
            link,
            options.Is("smooth3")
        );
        fluid.OnFrame = PresentWhenReady;
    }

    void Strip3(SnowSurface surface, float depth)
    {
        used3.Add(surface);
        int key;
        if (!ids3.TryGetValue(surface, out key))
            ids3.Add(surface, key = ++spatialKey);
        var line = new Volume3.Ledge
        {
            baseX = (float)surface.x,
            span = (float)surface.w,
            y = (float)surface.y,
            z0 = 0,
            z1 = depth,
            key = key,
        };
        if (surface.pieces == null)
        {
            line.x0 = line.baseX;
            line.x1 = line.x0 + line.span;
            strips3.Add(line);
        }
        else
            foreach (var strip in surface.pieces)
            {
                line.x0 = (float)strip.Left;
                line.x1 = (float)strip.Right;
                if (line.x1 > line.x0)
                    strips3.Add(line);
            }
    }

    Snowball Hit3(Point p)
    {
        if (fluid == null)
            return null;
        Snowball top = null;
        double z = double.NegativeInfinity;
        foreach (var q in fluid.Balls)
        {
            if (
                q.z > z
                && (q.x - p.X) * (q.x - p.X) + (q.y - p.Y) * (q.y - p.Y) < (q.r + 2) * (q.r + 2)
            )
            {
                top = new Snowball
                {
                    spatial = q.key,
                    x = q.x,
                    y = q.y,
                    r = q.r,
                    v = q.vx,
                    u = q.vy,
                };
                z = q.z;
            }
        }
        return top;
    }

    // An uploaded WriteableBitmap already held by WPF updates in place.
    // Prompt presentation avoids an extra timer tick after every solve.
    volatile bool presentLive;
    int presentQueued;

    void PresentWhenReady(Volume3 from)
    {
        if (
            !presentLive
            || Dispatcher.HasShutdownStarted
            || Interlocked.Exchange(ref presentQueued, 1) != 0
        )
            return;
        Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(
                delegate
                {
                    Interlocked.Exchange(ref presentQueued, 0);
                    if (fluid == from && IsVisible && from.Receive())
                        RefreshGrab();
                }
            )
        );
    }

    void RefreshGrab()
    {
        if (held == null)
            return;
        foreach (var q in fluid.Balls)
            if (q.key == held.spatial)
            {
                held.x = q.x;
                held.y = q.y;
                held.r = q.r;
                return;
            }
        held = null;
    }

    void VolumeStep(double dt, double mx, double my)
    {
        if (fluid.Error != null)
        {
            CloseVolume();
            volumeError = true;
            return;
        }
        Volume3.Frame f = Volume3.Settings(options);
        motion.Apply(ref f);
        motion.jolt = 0;
        f.dt = (float)dt;
        f.x = (float)mx;
        f.y = (float)my;
        f.sun = (float)sun;
        f.sx = (float)SunX;
        f.sy = (float)SunY;
        f.lowSun = sun > 0 ? (float)solar.grazing : 0;
        if (sunAge < dayLength)
            f.settle = 0;
        f.storm = (float)gust;
        f.axis = (float)Axis(h);
        f.width = (float)stormRadius;
        f.grab = held == null ? 0 : held.spatial;
        f.dragX = drag3X;
        f.dragY = drag3Y;
        strips3.Clear();
        used3.Clear();
        old3.Clear();
        foreach (var s in edges)
            Strip3(s, f.depth);
        if (visible)
            Strip3(rim, f.depth);
        if (flung != null)
        {
            if (ids3.TryGetValue(flung, out f.shakeKey))
                f.shakeSpeed = (float)flungSpeed;
            flung = null;
        }
        foreach (var s in ids3.Keys)
            if (!used3.Contains(s))
                old3.Add(s);
        foreach (var s in old3)
            ids3.Remove(s);
        if (fluid.Update(f, strips3.ToArray()))
            RefreshGrab();
        var m = fluid.Last;
        tailLeft = Math.Max(0, tailLeft - dt);
        tailRight = Math.Max(0, tailRight - dt);
        if (allowWater && m.west > lastLeft)
            tailLeft = .2;
        if (allowWater && m.east > lastRight)
            tailRight = .2;
        lastLeft = m.west;
        lastRight = m.east;
    }

    void Render3(DrawingContext context)
    {
        context.DrawImage(fluid.Image, new Rect(0, 0, w, h));
        if (panelMask != null)
            context.Pop();
        if (OutletHeight <= 0)
            return;
        context.Pop();
        if (!allowWater)
            return;
        for (int i = 0; i < 2; i++)
        {
            double t = i == 0 ? tailLeft : tailRight;
            if (t <= 0)
                continue;
            context.PushOpacity(t * 5 * options.Scale("alpha"));
            context.DrawRectangle(
                Meltwater.liquidInk,
                null,
                new Rect(i == 0 ? 0 : w - 3, h, 3, OutletHeight)
            );
            context.Pop();
        }
    }

    MotionFrame motion = MotionFrame.Level;

    internal void Motion(MotionFrame frame)
    {
        if (!options.Is("motion"))
            frame = MotionFrame.Level;
        motion = frame;
        world.Gravity = Vec(
            Gravity * gravityScale * motion.side,
            Gravity * gravityScale * motion.down
        );
        if (InVolume || motion.jolt == 0)
            return;
        double jolt = motion.jolt,
            k = Math.Abs(jolt);
        foreach (var q in balls)
        {
            if (q == held || !Shown(q))
                continue;
            Fit(q);
            q.body.Awake = true;
            q.body.ApplyLinearImpulse(Vec(q.body.Mass * 155 * jolt, -q.body.Mass * 228 * k));
            q.bed = q.support = null;
            q.free = 0;
        }
        swept = null;
        strokeTime = 0;
        recent = 0;
        ShakeBank(floor, jolt);
        if (visible)
            ShakeBank(rim, jolt);
        foreach (var shelf in edges)
            ShakeBank(shelf, jolt);
        water.Shake(jolt);
    }

    void ShakeBank(SnowSurface shelf, double jolt, double fling = 0)
    {
        const int limit = 245;
        if (shelf == null || shelf.w <= 0 || fragments.Count >= limit)
            return;
        int width = (int)Limit(320 * 23 / shelf.w, 5, 48);
        double unit = shelf.w * 24 / 320;
        for (int a = 0; a <= 320 && fragments.Count < limit; a += width)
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
            var piece = fragments[fragments.Count - 1];
            piece.u = -Math.Abs(jolt) * (112 + random.NextDouble() * 200);
            if (fling != 0)
            {
                piece.castFrom = shelf;
                piece.v = fling * (.68 + .55 * random.NextDouble());
                piece.u = -(45 + .31 * Math.Abs(fling)) * (.68 + .77 * random.NextDouble());
            }
        }
    }

    public double DayProgress
    {
        get { return allowSun && sunAge < dayLength ? sunAge / dayLength : -1; }
    }

    void Sunlight(DrawingContext g)
    {
        if (allowSun && sunAge < dayLength)
            SolarLight.Get(solar.low).Paint(g, solar, SunRadius);
    }

    SnowSurface flung;
    double flungSpeed;

    void FlingWindow(SnowSurface shelf, double speed)
    {
        if (InVolume)
        {
            flung = shelf;
            flungSpeed = speed;
            return;
        }
        foreach (var q in balls)
            if (q != held && q.bed == shelf && shelf.Open(q.x))
            {
                Fit(q);
                if (q == swept)
                    swept = null;
                if (q == driven)
                    driven = null;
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
        ShakeBank(shelf, Math.Sign(speed), speed);
    }
}
