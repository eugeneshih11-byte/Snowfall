using System;
using System.Collections.Generic;
using System.Windows;

// Reconcile front-to-back bounds with persistent snow. Covers mask lower
// ledges even when the covering window cannot collect snow itself.
internal sealed class WindowSurfaces
{
    readonly double w,
        h;
    readonly ISurfaceMotion motion;
    readonly Func<double, SnowSurface> create;
    readonly Action<SnowSurface, double> fling;
    readonly WindowFlick flick = new WindowFlick();
    internal readonly List<Rect> popups = new List<Rect>();

    internal WindowSurfaces(
        double width,
        double height,
        ISurfaceMotion motion,
        Func<double, SnowSurface> create,
        Action<SnowSurface, double> fling
    )
    {
        w = width;
        h = height;
        this.motion = motion;
        this.create = create;
        this.fling = fling;
    }

    internal readonly Dictionary<IntPtr, SnowSurface> windows =
        new Dictionary<IntPtr, SnowSurface>();
    internal readonly List<SnowSurface> edges = new List<SnowSurface>();

    internal void Update(List<Pane> panes, IntPtr drag, double sample, bool shakeWindow)
    {
        if (!shakeWindow || !panes.Exists(p => p.id == drag && !p.preview))
            drag = IntPtr.Zero;
        if (drag == IntPtr.Zero)
            flick.Clear();
        edges.Clear();
        popups.Clear();
        var covers = new List<Rect>();
        var gone = new HashSet<IntPtr>(windows.Keys);
        foreach (var p in panes)
        {
            Rect b = p.bounds;
            if (p.preview)
                popups.Add(b);
            // A maximized or borderless full-screen client still occludes
            // ledges behind it. Only its own top stops collecting snow.
            if (
                !p.preview
                && (
                    p.maximized
                    || (b.Left <= 3 && b.Top <= 3 && b.Right >= w - 3 && b.Bottom >= h - 3)
                )
            )
            {
                if (drag == p.id)
                    flick.Clear();
                covers.Add(b);
                continue;
            }
            SnowSurface s;
            if (!windows.TryGetValue(p.id, out s))
                windows[p.id] = s = create(b.Width);
            gone.Remove(p.id);
            double x = b.Left + 3,
                width = b.Width - 6;

            if (p.preview)
                s.preview = true;
            if (drag != IntPtr.Zero && drag == p.id)
            {
                double speed = flick.Sample(drag, b, sample);
                if (speed != 0)
                    fling(s, speed);
            }
            s.MoveTo(
                x,
                Math.Max(10, b.Top + .5),
                width,
                motion,
                false,
                drag != IntPtr.Zero && drag == p.id
            );
            s.pieces = new List<Rect>();
            if (b.Top >= -12 && s.y < h - 4)
            {
                double l = Math.Max(0, x),
                    r = Math.Min(w, x + width);
                if (r > l)
                    s.pieces.Add(new Rect(l, 0, r - l, h));
                foreach (var c in covers)
                {
                    if (p.preview)
                        continue;
                    if (c.Bottom < s.y - 2 || c.Top > s.y + 1)
                        continue;
                    for (int i = s.pieces.Count - 1; i >= 0; i--)
                    {
                        Rect a = s.pieces[i];
                        if (a.Right <= c.Left || a.Left >= c.Right)
                            continue;
                        s.pieces.RemoveAt(i);
                        if (a.Left < c.Left)
                            s.pieces.Add(new Rect(a.Left, 0, c.Left - a.Left, h));
                        if (a.Right > c.Right)
                            s.pieces.Add(new Rect(c.Right, 0, a.Right - c.Right, h));
                    }
                }
            }
            if (s.pieces.Count > 0)
                edges.Add(s);
            covers.Add(b);
        }
        foreach (var id in gone)
        {
            var s = windows[id];
            s.MoveTo(s.x, s.y, s.w, motion, true);
            windows.Remove(id);
        }
    }
}
