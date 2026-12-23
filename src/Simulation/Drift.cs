using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using static SnowPhysics;

// WPF composition root. The desktop samples the pointer once and presents
// either the planar scene or the latest volume frame on the same set of ledges.
internal sealed class Drift : FrameworkElement, ISurfaceMotion
{
    readonly double w;
    internal readonly double h;
    readonly ISnowballTransport link;
    internal readonly Tuning options;
    internal readonly SurfaceSet Surfaces;
    internal readonly Meltwater Water;
    internal readonly WeatherCycle Sky;
    internal readonly Precipitation Snowfall;
    internal readonly SkyRenderer Atmosphere;
    internal readonly PlanarScene Plane;
    internal readonly VolumeScene VolumeView;
    readonly SnowRenderer renderer;
    MotionFrame motion = MotionFrame.Level;
    bool allowWater = true;
    public Geometry panelMask;

    public Drift(
        double width,
        double height,
        Tuning values = null,
        ISnowballTransport connection = null
    )
    {
        link = connection;
        w = width;
        h = height;
        options = values ?? new Tuning();
        // These two streams are shared deliberately. Changing the order of their
        // draws changes how snow settles and where fragments land after an impact.
        var random = new Random(125);
        var wind = new Random(726);
        var balls = new List<Snowball>();
        Surfaces = new SurfaceSet(w, h, options, this, FlingWindow, shelf => Plane.RemoveOn(shelf));
        Water = new Meltwater(
            w,
            h,
            options,
            Surfaces.Floor,
            Surfaces.Edges,
            balls,
            Surfaces.Shown,
            () => Surfaces.Visible ? Surfaces.Rim : null,
            () => motion
        );
        Snowfall = new Precipitation(w, h, options, Surfaces, random, wind);
        Sky = new WeatherCycle(w, h, options, Water, wind, Snowfall.ClearStorm);
        Atmosphere = new SkyRenderer(w, h, Surfaces, Sky, Snowfall);
        renderer = new SnowRenderer(w, Snowfall.Flakes, balls, Surfaces.Shown, Water);
        Plane = new PlanarScene(w, h, options, link, Surfaces, balls, Sky, Water, random);
        VolumeView = new VolumeScene(w, h, this, options, values != null, link, Surfaces, Sky);
        Configure();
    }

    public void Configure()
    {
        if (!options.Is("motion"))
            motion = MotionFrame.Level;
        Plane.Configure(options, motion);
        allowWater = options.Is("water");
        Water.Configure(Plane.GravityScale, options["flow"], allowWater);
        Sky.Configure();
        Surfaces.Configure(Water);
        VolumeView.Configure(Plane.Gesture.Release);
    }

    public bool InVolume => VolumeView.InVolume;
    public string VolumeLabel => VolumeView.VolumeLabel;

    public void CloseVolume() => VolumeView.CloseVolume();

    public bool Active => InVolume || Sky.Gust > .01 || Sky.Thawing || Plane.Active;
    internal string WeatherName => Sky.WeatherName;
    internal byte MobileWeather => Sky.MobileWeather;
    public double DayProgress => Sky.DayProgress;

    public void StartSun() => Sky.StartSun();

    public void StopWeather() => Sky.StopWeather();

    internal void StormHere() => Sky.StormHere();

    public void TargetStorm() => Sky.TargetStorm();

    public double OutletHeight
    {
        get => Water.OutletHeight;
        set => Water.OutletHeight = value;
    }
    ISnowballPointer Pointer => InVolume ? (ISnowballPointer)VolumeView : Plane.Gesture;
    public Snowball held => Pointer.Held;

    public Snowball Hit(Point p) => Pointer.Hit(p);

    public void Grab(Snowball q, Point p) => Pointer.Grab(q, p);

    public void Drag(Point p, double dt) => Pointer.Drag(p, dt);

    public void Release() => Pointer.Release();

    double ISurfaceMotion.Time => Sky.Phase;
    double ISurfaceMotion.Gravity => Gravity * Plane.GravityScale;
    IReadOnlyList<Snowball> ISurfaceMotion.Balls => Plane.Balls;

    void ISurfaceMotion.ReleaseSweep(Snowball q) => Plane.Gesture.ReleaseSweep(q);

    void ISurfaceMotion.Shed(double x, double y, double amount, double speed) =>
        Plane.Debris.Shed(x, y, amount, speed);

    public void Windows(List<Pane> panes, IntPtr drag = default(IntPtr), double sample = 0) =>
        Surfaces.Windows(panes, drag, sample);

    internal void TrackSurface(IntPtr owner, Rect bounds) => Surfaces.TrackSurface(owner, bounds);

    void FlingWindow(SnowSurface shelf, double speed)
    {
        if (InVolume)
            VolumeView.FlingWindow(shelf, speed);
        else
            Plane.FlingWindow(shelf, speed);
    }

    internal void Motion(MotionFrame frame)
    {
        motion = options.Is("motion") ? frame : MotionFrame.Level;
        Plane.SetGravity(motion);
        if (!InVolume && motion.jolt != 0)
            Plane.Shake(motion.jolt);
    }

    internal void Enter(Flight shot)
    {
        if (InVolume)
            VolumeView.Enter(shot);
        else
            Plane.Enter(shot);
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

    internal void AdvanceWeather(double dt, double mx, double my)
    {
        Sky.Advance(dt, mx, my);
        Snowfall.AdvanceStorm(Sky, dt, InVolume);
    }

    public void Step(double dt, double mx, double my)
    {
        if (link != null)
        {
            Flight shot;
            for (int i = 0; i < 4 && link.Take(out shot); i++)
                Enter(shot);
        }
        Sky.AdvanceClock(dt);
        AdvanceWeather(InVolume ? VolumeView.WeatherInterval() : dt, mx, my);
        Atmosphere.Sweep(dt);
        Snowfall.Advance(Sky, dt, motion, InVolume);
        if (InVolume)
            VolumeView.Step(dt, mx, my, ref motion);
        else
            Plane.Step(dt, mx, my);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext g)
    {
        if (OutletHeight > 0)
            g.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        if (panelMask != null)
            g.PushClip(panelMask);
        Atmosphere.Draw(g);
        if (InVolume)
            VolumeView.Draw(g);
        else
            DrawPlanar(g);
        if (panelMask != null)
            g.Pop();
        if (OutletHeight <= 0)
            return;
        g.Pop();
        if (!allowWater)
            return;
        if (InVolume)
            VolumeView.DrawOutlets(g, OutletHeight);
        else
            Water.DrawOutlets(g);
    }

    void DrawPlanar(DrawingContext g)
    {
        renderer.BeginFrame(Sky.Solar, Sky.AllowSun && Sky.SunAge < Sky.DayLength, Sky.Settling);
        if (allowWater)
            Water.DrawWater(g);
        foreach (var q in Plane.Balls)
        {
            if (!Surfaces.Shown(q) || q.bed == null)
                continue;
            renderer.Lump(g, q);
        }
        if (panelMask != null)
            g.Pop();
        foreach (var q in Plane.Balls)
            if (q.bed == null)
                renderer.Lump(g, q);
        renderer.DrawFragments(g, Plane.Debris.Pieces);
        if (panelMask != null)
            g.PushClip(panelMask);
        if (allowWater)
            Water.DrawPools(g, Sky.Solar, Sky.SunAge < Sky.DayLength);
        foreach (var s in Surfaces.Edges)
        foreach (var part in s.pieces)
        {
            g.PushClip(new RectangleGeometry(part));
            renderer.ShelfArt(g, s);
            g.Pop();
        }
        renderer.ShelfArt(g, Surfaces.Floor);
        if (Surfaces.Visible)
        {
            if (Surfaces.Rim.pieces == null)
                renderer.ShelfArt(g, Surfaces.Rim);
            else
                foreach (var part in Surfaces.Rim.pieces)
                {
                    g.PushClip(new RectangleGeometry(part));
                    renderer.ShelfArt(g, Surfaces.Rim);
                    g.Pop();
                }
        }
    }
}
