using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using static SnowPhysics;

// Owns the native solver session, its ledge IDs and the last presented frame.
internal sealed class VolumeScene : ISnowballPointer
{
    readonly double w,
        h;
    readonly FrameworkElement host;
    readonly Tuning options;
    readonly ISnowballTransport link;
    readonly SurfaceSet surfaces;
    readonly WeatherCycle sky;
    bool allowWater = true;
    double ox,
        oy;
    public Snowball Held { get; private set; }

    internal VolumeScene(
        double width,
        double height,
        FrameworkElement host,
        Tuning options,
        bool enableDesktop,
        ISnowballTransport link,
        SurfaceSet surfaces,
        WeatherCycle sky
    )
    {
        w = width;
        h = height;
        this.host = host;
        this.options = options;
        this.enableDesktop = enableDesktop;
        this.link = link;
        this.surfaces = surfaces;
        this.sky = sky;
        host.Loaded += delegate
        {
            presentLive = true;
        };
        host.Unloaded += delegate
        {
            presentLive = false;
        };
    }

    internal void Enter(Flight shot) => fluid.Enter(shot);

    internal Volume3 Solver => fluid;

    internal void FlingWindow(SnowSurface shelf, double speed)
    {
        flung = shelf;
        flungSpeed = speed;
    }

    public void Grab(Snowball q, Point p)
    {
        Held = q;
        ox = (q.x - p.X) / q.r;
        oy = (q.y - p.Y) / q.r;
        dragX = (float)q.x;
        dragY = (float)q.y;
    }

    public void Drag(Point p, double dt)
    {
        if (Held == null)
            return;
        dragX = (float)Limit(p.X + ox * Held.r, 0, w);
        dragY = (float)Limit(p.Y + oy * Held.r, 0, h);
    }

    public void Release() => Held = null;

    SnowSurface flung;
    double flungSpeed;
    Volume3 fluid;
    readonly bool enableDesktop;
    int spatialKey;
    readonly Dictionary<SnowSurface, int> ledgeIds = new Dictionary<SnowSurface, int>();
    readonly List<SnowSurface> obsolete = new List<SnowSurface>();
    readonly List<Volume3.Ledge> ledges = new List<Volume3.Ledge>();
    readonly HashSet<SnowSurface> used = new HashSet<SnowSurface>();
    float dragX,
        dragY;
    int lastLeft,
        lastRight;
    double tailLeft,
        tailRight,
        lastTick;

    internal double WeatherInterval()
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
                return volumeError
                    ? UiLanguage.Text("3D 模組載入失敗，使用二維模式")
                    : UiLanguage.Text("二維模式");
            var s = fluid.Last;
            string fallback =
                fluid.GraphicsBackend == -1
                    ? " (0x" + fluid.GraphicsError.ToString("X8") + ")"
                    : "";
            return string.Format(
                    UiLanguage.Text("{0}   {1} FPS   雪 {2:N0}   水 {3:N0}   球 {4}"),
                    (
                        fluid.GraphicsBackend == 1 ? "GPU "
                        : fluid.GraphicsBackend == -1 ? "CPU "
                        : ""
                    ) + (fluid.Reduced ? UiLanguage.Text("流暢") : UiLanguage.Text("自訂")),
                    fluid.FrameRate,
                    s.snow,
                    s.water,
                    s.balls
                ) + fallback;
        }
    }
    bool volumeError;

    public void CloseVolume()
    {
        if (fluid == null)
            return;
        Held = null;
        fluid.OnFrame = null;
        fluid.Dispose();
        fluid = null;
        ledgeIds.Clear();
        lastLeft = lastRight = 0;
        tailLeft = tailRight = lastTick = 0;
    }

    internal void Configure(Action release2D)
    {
        if (allowWater && !options.Is("water"))
            tailLeft = tailRight = 0;
        allowWater = options.Is("water");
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
        release2D();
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

    void AddLedge(SnowSurface surface, float depth)
    {
        used.Add(surface);
        int key;
        if (!ledgeIds.TryGetValue(surface, out key))
            ledgeIds.Add(surface, key = ++spatialKey);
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
            ledges.Add(line);
        }
        else
            foreach (var strip in surface.pieces)
            {
                line.x0 = (float)strip.Left;
                line.x1 = (float)strip.Right;
                if (line.x1 > line.x0)
                    ledges.Add(line);
            }
    }

    public Snowball Hit(Point p)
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
            || host.Dispatcher.HasShutdownStarted
            || Interlocked.Exchange(ref presentQueued, 1) != 0
        )
            return;
        host.Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(
                delegate
                {
                    Interlocked.Exchange(ref presentQueued, 0);
                    if (fluid == from && host.IsVisible && from.Receive())
                        RefreshGrab();
                }
            )
        );
    }

    void RefreshGrab()
    {
        if (Held == null)
            return;
        foreach (var q in fluid.Balls)
            if (q.key == Held.spatial)
            {
                Held.x = q.x;
                Held.y = q.y;
                Held.r = q.r;
                return;
            }
        Held = null;
    }

    internal void Step(double dt, double mx, double my, ref MotionFrame motion)
    {
        if (fluid.Error != null)
        {
            CloseVolume();
            volumeError = true;
            return;
        }
        Volume3.Frame f = Volume3.Settings(options);
        if (fluid.Reduced)
            f.spacing = DesktopPacing.Spacing(w);
        motion.Apply(ref f);
        motion.jolt = 0;
        f.dt = (float)dt;
        f.x = (float)mx;
        f.y = (float)my;
        f.sun = (float)sky.Heat;
        f.sx = (float)sky.SunX;
        f.sy = (float)sky.SunY;
        f.lowSun = sky.Heat > 0 ? (float)sky.Solar.grazing : 0;
        if (sky.Thawing)
            f.settle = 0;
        f.storm = (float)sky.Gust;
        f.axis = (float)sky.Axis(h);
        f.width = (float)sky.StormRadius;
        f.grab = Held == null ? 0 : Held.spatial;
        f.dragX = dragX;
        f.dragY = dragY;
        ledges.Clear();
        used.Clear();
        obsolete.Clear();
        foreach (var s in surfaces.Edges)
            AddLedge(s, f.depth);
        if (surfaces.Visible)
            AddLedge(surfaces.Rim, f.depth);
        if (flung != null)
        {
            if (ledgeIds.TryGetValue(flung, out f.shakeKey))
                f.shakeSpeed = (float)flungSpeed;
            flung = null;
        }
        foreach (var s in ledgeIds.Keys)
            if (!used.Contains(s))
                obsolete.Add(s);
        foreach (var s in obsolete)
            ledgeIds.Remove(s);
        if (fluid.Update(f, ledges.ToArray()))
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

    internal void Draw(DrawingContext context)
    {
        if (fluid.Image != null)
            context.DrawImage(fluid.Image, new Rect(0, 0, w, h));
    }

    internal void DrawOutlets(DrawingContext context, double outletHeight)
    {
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
                new Rect(i == 0 ? 0 : w - 3, h, 3, outletHeight)
            );
            context.Pop();
        }
    }
}
