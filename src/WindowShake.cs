using System;
using System.Runtime.InteropServices;
using System.Windows;
using WinForms = System.Windows.Forms;

// Sample the actual window rectangle in desktop DIPs. Mouse motion alone
// (including pushing a ball) cannot produce a kick.
sealed class WindowFlick
{
    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [StructLayout(LayoutKind.Sequential)]
    struct Gui
    {
        public int cb,
            flags;
        public IntPtr active,
            focus,
            capture,
            menu,
            move,
            caret;
        public int left,
            top,
            right,
            bottom;
    }

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint tid, ref Gui info);

    internal static IntPtr Dragged()
    {
        if ((WinForms.Control.MouseButtons & WinForms.MouseButtons.Left) == 0)
            return IntPtr.Zero;
        var info = new Gui { cb = Marshal.SizeOf(typeof(Gui)) };
        if (GetGUIThreadInfo(0, ref info) && info.move != IntPtr.Zero)
            return info.move;
        // Frameless windows sometimes implement their own drag loop.
        return GetForegroundWindow();
    }

    IntPtr owner;
    Rect last;
    double when,
        origin,
        start,
        peak,
        turned,
        finalSpeed,
        fired;
    int direction;

    internal void Clear()
    {
        owner = IntPtr.Zero;
    }

    void Begin(IntPtr id, Rect b, double now)
    {
        owner = id;
        last = b;
        when = start = turned = now;
        origin = peak = b.X;
        direction = 0;
        finalSpeed = 0;
        fired = now - 1;
    }

    internal double Sample(IntPtr id, Rect b, double now)
    {
        double dt = now - when,
            dx = b.X - last.X,
            dy = b.Y - last.Y;
        if (
            id == IntPtr.Zero
            || owner != id
            || dt <= 0
            || dt > .18
            || Math.Abs(b.Width - last.Width) > 1
            || Math.Abs(b.Height - last.Height) > 1
            || Math.Abs(dx) > Math.Min(350, 40 + 5500 * dt)
            || Math.Abs(dy) > Math.Max(8, .72 * Math.Abs(dx))
        )
        {
            Begin(id, b, now);
            return 0;
        }
        last = b;
        when = now;
        if (now - turned > .145)
        {
            Begin(id, b, now);
            return 0;
        }
        if (direction == 0)
        {
            if (Math.Abs(b.X - origin) < 3)
            {
                start = now;
                turned = now;
                return 0;
            }
            direction = Math.Sign(b.X - origin);
        }
        double advance = (b.X - peak) * direction;
        if (advance >= 0)
        {
            if (advance > 0)
            {
                if (now - start > .32)
                {
                    origin = peak;
                    start = turned;
                }
                double speed = advance / Math.Max(.012, now - turned);
                finalSpeed = finalSpeed == 0 ? speed : .58 * speed + .42 * finalSpeed;
                peak = b.X;
                turned = now;
            }
            return 0;
        }
        // Hysteresis at the turning point filters hand tremor. The released
        // mass retains momentum in the direction of the preceding stroke.
        if (advance > -9)
            return 0;
        double length = Math.Abs(peak - origin),
            duration = turned - start;
        double incoming = Math.Min(finalSpeed, length / Math.Max(.016, duration) * 1.35);
        double reverse = -advance / Math.Max(.012, now - turned);
        int sign = direction;
        direction = -direction;
        origin = peak;
        start = turned;
        peak = b.X;
        turned = now;
        finalSpeed = reverse;
        if (length < 24 || duration > .32 || incoming < 175 || reverse < 130 || now - fired < .085)
            return 0;
        fired = now;
        return sign
            * Math.Min(
                855,
                62 + (.32 * incoming + .17 * reverse) * Math.Min(1, .58 + length / 190)
            );
    }
}
