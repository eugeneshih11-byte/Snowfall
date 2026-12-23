using System;
using System.Collections.Generic;
using System.Windows;

// Owns the persistent banks, the current set of exposed ledges and their clipping.
internal sealed class SurfaceSet
{
    readonly double h;
    readonly Tuning options;
    readonly ISurfaceMotion motion;
    readonly Action<SnowSurface> evict;
    internal readonly SnowSurface Floor;
    internal SnowSurface Rim { get; private set; }
    internal bool Visible { get; private set; }

    internal SurfaceSet(
        double width,
        double height,
        Tuning settings,
        ISurfaceMotion motion,
        Action<SnowSurface, double> fling,
        Action<SnowSurface> evict
    )
    {
        h = height;
        options = settings;
        this.motion = motion;
        this.evict = evict;
        Floor = new SnowSurface(width, height) { ground = true };
        layout = new WindowSurfaces(
            width,
            height,
            motion,
            span => Adjust(new SnowSurface(span, 0)),
            fling
        );
    }

    internal void Configure(Meltwater water)
    {
        Adjust(Floor, water);
        foreach (var shelf in WindowsByHandle.Values)
            Adjust(shelf, water);
        foreach (var shelf in inputs.Values)
            Adjust(shelf, water);
        if (Rim != null)
            Adjust(Rim, water);
    }

    SnowSurface Adjust(SnowSurface s, Meltwater water = null)
    {
        s.maxBall = options["maxRadius"];
        double old = s.heightLimit;
        s.heightLimit = options["height"];
        if (water != null && old > s.heightLimit)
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

    readonly WindowSurfaces layout;
    internal Dictionary<IntPtr, SnowSurface> WindowsByHandle => layout.windows;
    internal List<SnowSurface> Edges => layout.edges;

    public void Windows(List<Pane> panes, IntPtr drag = default(IntPtr), double sample = 0)
    {
        layout.Update(panes, drag, sample, options.Is("shakeWindow"));
    }

    internal bool Shown(Snowball q)
    {
        return q.bed == null
            || q.bed == Floor
            || ((!q.bed.input || q.bed == Rim) && (q.bed != Rim || Visible) && q.bed.Open(q.x));
    }

    readonly Dictionary<IntPtr, SnowSurface> inputs = new Dictionary<IntPtr, SnowSurface>();

    internal void TrackSurface(IntPtr owner, Rect b)
    {
        if (b.IsEmpty)
        {
            Visible = false;
            return;
        }
        if (!inputs.TryGetValue(owner, out var shelf))
        {
            if (inputs.Count >= 12)
            {
                var key = new List<IntPtr>(inputs.Keys)[0];
                evict(inputs[key]);
                inputs.Remove(key);
            }
            Rim = null;
            Track(b);
            if (Rim != null)
                inputs[owner] = Rim;
            return;
        }
        Rim = shelf;
        Track(b);
    }

    public void Track(Rect b)
    {
        Visible = !b.IsEmpty && b.Width > 90;
        if (!Visible)
            return;
        double width = b.Width - 26;
        if (Rim == null)
        {
            Rim = Adjust(new SnowSurface(width, b.Top));
            Rim.input = true;
        }
        Rim.MoveTo(b.Left + 13, b.Top + .6, width, motion);
        Rim.pieces = null;
        foreach (var rect in layout.popups)
        {
            if (rect.Top > Rim.y || rect.Bottom < Rim.y)
                continue;
            if (Rim.pieces == null)
                Rim.pieces = new List<Rect> { new Rect(Rim.x, 0, Rim.w, h) };
            for (int k = Rim.pieces.Count - 1; k >= 0; k--)
            {
                var strip = Rim.pieces[k];
                if (strip.Right <= rect.Left || strip.Left >= rect.Right)
                    continue;
                Rim.pieces.RemoveAt(k);
                if (strip.Left < rect.Left)
                    Rim.pieces.Add(new Rect(strip.Left, 0, rect.Left - strip.Left, h));
                if (strip.Right > rect.Right)
                    Rim.pieces.Add(new Rect(rect.Right, 0, strip.Right - rect.Right, h));
            }
        }
    }

    internal void Refill(double dt, ISnowWeather weather)
    {
        foreach (var s in Edges)
            s.Refill(dt, weather);
        Floor.Refill(dt, weather);
        if (Visible)
            Rim.Refill(dt, weather);
        if (weather.Thawing)
        {
            foreach (var s in inputs.Values)
                if (!Visible || s != Rim)
                    s.Refill(dt, weather);
            foreach (var s in WindowsByHandle.Values)
                if (!Edges.Contains(s))
                    s.Refill(dt, weather);
        }
    }
}
