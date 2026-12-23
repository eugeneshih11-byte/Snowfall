using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

class Pane
{
    public IntPtr id;
    public Rect bounds;
    public bool preview,
        maximized;

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr h);

    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out Box b);

    internal static bool Thumbnail(string name, bool shell, Rect b, double height)
    {
        if (name == "TaskListThumbnailWnd" || name == "TaskListThumbnailWindow")
            return true;
        if (
            !shell
            || b.Height < 50
            || b.Height > height * .65
            || b.Bottom < height - 70
            || b.Top >= height - 15
        )
            return false;
        return name == "Xaml_WindowedPopupClass"
            || name.StartsWith("XamlExplorerHostIslandWindow")
            || name == "Windows.UI.Core.CoreWindow"
            || name == "Windows.UI.Composition.DesktopWindowContentBridge"
            || name == "TopLevelWindowForOverflowXamlIsland"
            || name.IndexOf("Thumbnail", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    delegate bool Visitor(IntPtr h, IntPtr state);

    [StructLayout(LayoutKind.Sequential)]
    struct Box
    {
        public int l,
            t,
            r,
            b;
    }

    [DllImport("user32.dll")]
    static extern bool EnumWindows(Visitor v, IntPtr s);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int index);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Box b, int len);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int b, int len);

    static readonly int me = System.Diagnostics.Process.GetCurrentProcess().Id;

    internal static bool IncludeProcess(int pid, IntPtr h, IntPtr desk)
    {
        return pid != me || h == desk && desk != IntPtr.Zero;
    }

    public static List<Pane> Read(Window host, Window settings)
    {
        IntPtr desk =
            settings != null && settings.IsVisible
                ? new WindowInteropHelper(settings).Handle
                : IntPtr.Zero;
        var panes = new List<Pane>();
        int shell;
        GetWindowThreadProcessId(GetShellWindow(), out shell);
        EnumWindows(
            delegate(IntPtr h, IntPtr ignored)
            {
                if (!IsWindowVisible(h) || IsIconic(h))
                    return true;
                int pid,
                    hidden;
                GetWindowThreadProcessId(h, out pid);
                // Only the actual settings HWND is a ledge. The fullscreen
                // drawing surface and tiny mouse target must never catch snow.
                if (!IncludeProcess(pid, h, desk))
                    return true;
                if (DwmGetWindowAttribute(h, 14, out hidden, 4) == 0 && hidden != 0)
                    return true;
                Box b;
                if (DwmGetWindowAttribute(h, 9, out b, 16) != 0 || b.r <= b.l || b.b <= b.t)
                    if (!GetWindowRect(h, out b))
                        return true;
                if (b.r - b.l < 95 || b.b - b.t < 55)
                    return true;
                var name = new System.Text.StringBuilder(128);
                GetClassName(h, name, 128);
                Rect frame = new Rect(
                    host.PointFromScreen(new Point(b.l, b.t)),
                    host.PointFromScreen(new Point(b.r, b.b))
                );
                bool thumb = Thumbnail(
                    name.ToString(),
                    pid == shell,
                    frame,
                    SystemParameters.WorkArea.Height
                );
                if (!thumb && (GetWindowLong(h, -20) & 0x080000A0) != 0)
                    return true;
                if (!thumb)
                    switch (name.ToString())
                    {
                        case "Shell_TrayWnd":
                        case "Shell_SecondaryTrayWnd":
                        case "Progman":
                        case "WorkerW":
                        case "Windows.UI.Core.CoreWindow":
                        case "#32768":
                            return true;
                    }
                Rect r = frame;
                if (h == desk)
                    r = new Rect(
                        host.PointFromScreen(settings.PointToScreen(new Point())),
                        host.PointFromScreen(
                            settings.PointToScreen(
                                new Point(settings.ActualWidth, settings.ActualHeight)
                            )
                        )
                    );
                if (r.IntersectsWith(new Rect(0, 0, host.Width, SystemParameters.WorkArea.Height)))
                    panes.Add(
                        new Pane
                        {
                            id = h,
                            bounds = r,
                            preview = thumb,
                            maximized = !thumb && IsZoomed(h),
                        }
                    );
                return true;
            },
            IntPtr.Zero
        );
        return panes;
    }
}
