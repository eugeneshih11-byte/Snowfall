using System.Windows.Media;

internal static class DrawingTools
{
    internal static Pen Stroke(Brush b, double width)
    {
        var p = new Pen(b, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        p.Freeze();
        return p;
    }

    internal static Brush Paint(byte a, byte r, byte g, byte b)
    {
        var p = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        p.Freeze();
        return p;
    }
}
