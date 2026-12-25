using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Automation = System.Windows.Automation;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

// A taskbar preview may be composited into Explorer without a usable HWND.
// Use task-list button bounds as an anchor. Only inspect the strip immediately
// above a hovered app. No image, text, window name or pointer history is saved.
class TaskPreview
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string title);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    public volatile Pane Current;
    readonly ManualResetEventSlim enabled = new ManualResetEventSlim(true);
    volatile bool closed;

    public void Pause(bool value)
    {
        if (value)
        {
            enabled.Reset();
            Current = null;
        }
        else
            enabled.Set();
    }

    public void Stop()
    {
        closed = true;
        enabled.Set();
    }

    readonly System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();
    readonly List<Rect> buttons = new List<Rect>();
    long updated = -10000,
        entered,
        lastGood;
    Rect button = Rect.Empty,
        lastBox = Rect.Empty;
    int hits;
    IntPtr Key
    {
        get { return new IntPtr(-72937 - (int)button.X); }
    }

    static double Mid(Rect b)
    {
        return b.Left + b.Width * .5;
    }

    void Buttons(IntPtr h)
    {
        var root = Automation.AutomationElement.FromHandle(h);
        var items = root.FindAll(
            Automation.TreeScope.Descendants,
            new Automation.PropertyCondition(
                Automation.AutomationElement.ClassNameProperty,
                "Taskbar.TaskListButtonAutomationPeer"
            )
        );
        buttons.Clear();
        foreach (Automation.AutomationElement item in items)
        {
            var r = item.Current.BoundingRectangle;
            if (!r.IsEmpty && !item.Current.IsOffscreen && r.Width > 16)
                buttons.Add(r);
        }
        updated = time.ElapsedMilliseconds;
    }

    public void Run()
    {
        while (!closed)
        {
            int ms = 140;
            try
            {
                if (!enabled.IsSet)
                {
                    Reset();
                    data = null;
                    buttons.Clear();
                    updated = -10000;
                    enabled.Wait();
                    if (closed)
                        break;
                }
                ms = Tick();
                if (!enabled.IsSet)
                    Reset();
            }
            catch (Exception)
            {
                Reset();
                ms = 420;
            }
            Thread.Sleep(ms);
        }
    }

    void Reset()
    {
        Current = null;
        button = lastBox = Rect.Empty;
        hits = 0;
    }

    internal void Observe(Rect box, long now, double scale)
    {
        // Ignore the expanding/contracting animation. Keep the last stable edge
        // for a short interval, rather than drawing over a passing toolbar.
        if (!box.IsEmpty)
        {
            double span = box.Width / scale;
            bool plausible =
                box.Height / scale >= 94 && Math.Abs(Mid(box) - Mid(button)) <= scale * 14;
            if (span < 115 || span > 682 || !plausible)
                box = Rect.Empty;
        }
        if (!box.IsEmpty)
        {
            if (Current != null)
            {
                var prev = Current.bounds;
                if (
                    Math.Abs(box.Y - prev.Y) <= 4 * scale
                    && Math.Abs(box.Width - prev.Width) < 12 * scale
                    && Math.Abs(box.X - prev.X) < 9 * scale
                )
                {
                    lastGood = now;
                    lastBox = prev;
                    hits = 2;
                    return;
                }
            }
            if (
                lastBox.IsEmpty
                || Math.Abs(box.Y - lastBox.Y) > 3
                || Math.Abs(box.X - lastBox.X) > 5
                || Math.Abs(box.Width - lastBox.Width) > 6
            )
                hits = 0;
            if (hits == 0)
                lastBox = box;
            hits++;
            if (hits >= 2)
            {
                lastGood = now;
                Current = new Pane
                {
                    id = Key,
                    preview = true,
                    bounds = lastBox,
                };
            }
            else if (now - lastGood > 150)
                Current = null;
        }
        else if (now - lastGood > 145)
        {
            lastBox = Rect.Empty;
            hits = 0;
            Current = null;
        }
    }

    int Tick()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        var cursor = WinForms.Cursor.Position;
        var p = new Point(cursor.X, cursor.Y);
        var screen = WinForms.Screen.PrimaryScreen;
        int bottom = screen.WorkingArea.Bottom;
        long now = time.ElapsedMilliseconds;
        bool over = cursor.Y >= bottom && screen.Bounds.Contains(cursor);
        if (!over && (button.IsEmpty || now - lastGood > 500 && Current == null))
        {
            Reset();
            return 95;
        }
        if (bar == IntPtr.Zero || !IsWindowVisible(bar))
        {
            Reset();
            return 300;
        }
        if (over)
        {
            if (now - updated > 2200 || buttons.Count == 0)
                Buttons(bar);
            Rect hover = Rect.Empty;
            foreach (Rect b in buttons)
                if (b.Contains(p))
                {
                    hover = b;
                    break;
                }
            if (hover.IsEmpty)
            {
                Reset();
                return 80;
            }
            if (hover != button)
            {
                Reset();
                button = hover;
                entered = now;
            }
            if (now - entered < 190)
                return 36;
        }
        else
        {
            if (lastBox.IsEmpty)
            {
                Reset();
                return 90;
            }
            var zone = lastBox;
            zone.Inflate(25, 52);
            if (!zone.Contains(p))
            {
                Reset();
                return 70;
            }
        }
        double scale = Math.Max(.8, Math.Min(3.5, button.Width / 44.0));
        double cx = Mid(button);
        Rect box = Locate(screen.Bounds, bottom, cx, scale, lastBox);
        Observe(box, now, scale);
        return Current == null ? 39 : 86;
    }

    static int Delta(int a, int b)
    {
        return Math.Max(
            Math.Abs((a & 255) - (b & 255)),
            Math.Max(
                Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)),
                Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255))
            )
        );
    }

    int[] data;

    Rect Locate(Drawing.Rectangle screen, int bottom, double cx, double scale, Rect previous)
    {
        int x0 = Math.Max(screen.Left, (int)(cx - 360 * scale)),
            x1 = Math.Min(screen.Right, (int)(cx + 360 * scale));
        int y0 = Math.Max(screen.Top, bottom - (int)(302 * scale));
        int w = x1 - x0,
            h = bottom - y0;
        if (w < 160 || h < 140)
            return Rect.Empty;
        if (data == null || data.Length != w * h)
            data = new int[w * h];
        try
        {
            using (var map = new Drawing.Bitmap(w, h, Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = Drawing.Graphics.FromImage(map))
                    g.CopyFromScreen(x0, y0, 0, 0, map.Size, Drawing.CopyPixelOperation.SourceCopy);
                var bits = map.LockBits(
                    new Drawing.Rectangle(0, 0, w, h),
                    Drawing.Imaging.ImageLockMode.ReadOnly,
                    Drawing.Imaging.PixelFormat.Format32bppRgb
                );
                try
                {
                    Marshal.Copy(bits.Scan0, data, 0, data.Length);
                }
                finally
                {
                    map.UnlockBits(bits);
                }
            }
            return Find(data, w, h, x0, y0, cx - x0, scale, previous);
        }
        finally
        {
            Array.Clear(data, 0, data.Length);
        }
    }

    // WinUI uses a solid header, including when the thumbnail itself is busy.
    // Check both side edges, the clear band above the title and the outside.
    internal static Rect Header(
        int[] data,
        int w,
        int h,
        int x0,
        int y0,
        double cx,
        double scale,
        Rect previous
    )
    {
        int pad = (int)Math.Round(3 * scale),
            gap = (int)Math.Round(9 * scale);
        int bottom = h - (int)(60 * scale),
            center = (int)cx;
        int best = -1;
        Rect found = Rect.Empty;
        for (int y = 1; y < bottom; y++)
        {
            int row = (y + pad) * w;
            int pixel = data[row + center];
            if (Delta(data[(y - 1) * w + center], pixel) < 9)
                continue;
            int l = center,
                r = center;
            while (l > 0 && Delta(pixel, data[row + l - 1]) <= 10)
                l--;
            while (r < w - 1 && Delta(pixel, data[row + r + 1]) <= 10)
                r++;
            double span = (r - l + 1) / scale;
            if (
                span < 124
                || span > 680
                || r >= w - 2
                || l < 2
                || Math.Abs((r + l) * .5 - cx) > 20 * scale
            )
                continue;
            int inner = 0,
                outer = 0,
                n = 0;
            for (int yy = y + gap; yy < Math.Min(h, y + gap * 4); yy += 2)
            {
                int k = yy * w;
                if (Delta(data[k + l + pad], pixel) < 13)
                    inner++;
                if (Delta(data[k + r - pad], pixel) < 13)
                    inner++;
                if (Delta(data[k + Math.Max(0, l - pad)], pixel) > 8)
                    outer++;
                if (Delta(data[k + Math.Min(w - 1, r + pad)], pixel) > 8)
                    outer++;
                n += 2;
            }
            if (inner * 5 < n * 4 || outer * 5 < n * 3)
                continue;
            int above = 0,
                same = 0,
                count = 0;
            for (int x = l + gap; x < r - gap; x += Math.Max(1, pad))
            {
                if (Delta(data[(y - 1) * w + x], pixel) > 8)
                    above++;
                if (Delta(data[(y + pad) * w + x], data[(y + 1) * w + x]) < 12)
                    same++;
                count++;
            }
            if (above < .57 * count || same < .76 * count)
                continue;
            int score =
                (inner + outer) * 100 / n
                + (same + above) * 100 / count
                - (int)Math.Min(50, Math.Abs(span - 216));
            if (score > best)
            {
                best = score;
                int k = (y + gap) * w;
                while (
                    l > 0
                    && l > center - span * scale * .5 - 10
                    && Delta(data[k + l - 1], pixel) < 13
                )
                    l--;
                while (
                    r < w - 1
                    && r < center + span * scale * .5 + 10
                    && Delta(data[k + r + 1], pixel) < 13
                )
                    r++;
                if (Delta(data[y * w + center], pixel) > 16)
                    y++;
                found = new Rect(x0 + l, y0 + y, r - l + 1, h - y);
            }
        }
        return found;
    }

    internal static Rect Find(
        int[] data,
        int w,
        int h,
        int x0,
        int y0,
        double cx,
        double scale,
        Rect previous
    )
    {
        var hdr = Header(data, w, h, x0, y0, cx, scale, previous);
        if (!hdr.IsEmpty)
            return hdr;
        // The two narrow vertical borders run along the preview, including the
        // thumbnail area. They remain visible after the snow has covered its top.
        int step = Math.Max(1, (int)Math.Round(scale)),
            pad = Math.Max(3, (int)Math.Round(scale * 3));
        int low = h - (int)(20 * scale),
            high = h - (int)(93 * scale);
        int best = 0,
            left = 0,
            right = 0,
            refColor = 0;
        int minSide = (int)(57 * scale),
            maxSide = (int)(336 * scale);
        var L = new List<int>();
        var R = new List<int>();
        var scores = new int[w];
        for (int side = -1; side <= 1; side += 2)
        {
            int origin = (int)cx;
            for (int dist = minSide; dist < maxSide; dist++)
            {
                int x = origin + dist * side;
                if (x < pad * 2 || x >= w - pad * 2)
                    break;
                int inner = x - side * pad,
                    outer = x + side * pad;
                int color = data[(low + high) / 2 * w + inner],
                    flat = 0,
                    border = 0,
                    n = 0;
                for (int y = high; y < low; y += step * 2)
                {
                    int val = data[y * w + inner];
                    if (Delta(color, val) < 13)
                    {
                        flat++;
                        if (Delta(val, data[y * w + outer]) >= 8)
                            border++;
                    }
                    n++;
                }
                if (flat < .73 * n || border < .52 * n)
                    continue;
                scores[x] = (flat + border) * 100 / n;
                (side < 0 ? L : R).Add(x);
            }
        }
        foreach (int l in L)
        foreach (int r in R)
        {
            double width = (r - l) / scale;
            if (width < 124 || width > 668 || Math.Abs((l + r) * .5 - cx) > scale * 25)
                continue;
            int a = data[(low + high) / 2 * w + l + pad],
                b = data[(low + high) / 2 * w + r - pad];
            int diff = Delta(a, b);
            if (diff > 26)
                continue;
            int score =
                scores[l]
                + scores[r]
                - diff * 2
                - (int)(Math.Abs((l + r) * .5 - cx) * 2 / scale)
                - (int)Math.Min(32, Math.Abs(width - 216));
            if (score <= best)
                continue;
            best = score;
            left = l;
            right = r;
            refColor = a;
        }
        if (best == 0)
            return Rect.Empty;
        int top = high;
        for (int y = high - 1; y >= 0; y--)
        {
            int k = y * w;
            if (
                Delta(data[k + left + pad], refColor) > 20
                && Delta(data[k + right - pad], refColor) > 20
            )
                break;
            top = y;
        }
        int flatStart = top;
        for (
            int y = Math.Max(0, flatStart - (int)(13 * scale));
            y <= flatStart + (int)(8 * scale) && y < h;
            y++
        )
        {
            int n = 0,
                like = 0;
            for (int x = left + pad * 3; x <= right - pad * 3; x += step * 2)
            {
                n++;
                if (Delta(data[y * w + x], refColor) < 21)
                    like++;
            }
            if (like > n * .72)
            {
                top = y;
                break;
            }
        }
        if (top < 1 || h - top < 95 * scale || h - top > 290 * scale)
            return Rect.Empty;
        int first = left,
            last = right,
            body = (low + high) / 2 * w;
        while (first > 0 && left - first < pad * 2 && Delta(data[body + first - 1], refColor) < 12)
            first--;
        while (
            last < w - 1 && last - right < pad * 2 && Delta(data[body + last + 1], refColor) < 12
        )
            last++;
        while (first < left + pad && Delta(data[body + first], refColor) >= 12)
            first++;
        while (last > right - pad && Delta(data[body + last], refColor) >= 12)
            last--;
        return new Rect(x0 + first, y0 + top, last - first + 1, h - top);
    }
}
