using System.Windows;
using System.Windows.Media;

// Keep both render paths in the same desktop clip. Only airborne balls
// and fragments cross the control panel cutout in the planar scene.
internal sealed class SceneRenderer
{
    readonly double w,
        h;
    readonly SurfaceSet surfaces;
    readonly WeatherCycle sky;
    readonly Meltwater water;
    readonly PlanarScene plane;
    readonly SnowRenderer renderer;
    readonly SkyRenderer atmosphere;
    internal int PowderCount => atmosphere.PowderCount;

    internal SceneRenderer(
        double width,
        double height,
        SurfaceSet surfaces,
        WeatherCycle sky,
        Precipitation snowfall,
        Meltwater water,
        PlanarScene plane
    )
    {
        w = width;
        h = height;
        this.surfaces = surfaces;
        this.sky = sky;
        this.water = water;
        this.plane = plane;
        atmosphere = new SkyRenderer(width, height, surfaces, sky, snowfall);
        renderer = new SnowRenderer(width, snowfall.Flakes, plane.Balls, surfaces.Shown, water);
    }

    internal void Sweep(double dt) => atmosphere.Sweep(dt);

    internal void Draw(DrawingContext g, Geometry panelMask, VolumeScene volume)
    {
        if (water.OutletHeight > 0)
            g.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        if (panelMask != null)
            g.PushClip(panelMask);
        atmosphere.Draw(g);
        if (volume.InVolume)
            volume.Draw(g);
        else
            DrawPlanar(g, panelMask);
        if (panelMask != null)
            g.Pop();
        if (water.OutletHeight <= 0)
            return;
        g.Pop();
        if (!water.Enabled)
            return;
        if (volume.InVolume)
            volume.DrawOutlets(g, water.OutletHeight);
        else
            water.DrawOutlets(g);
    }

    void DrawPlanar(DrawingContext g, Geometry panelMask)
    {
        renderer.BeginFrame(sky.Solar, sky.AllowSun && sky.Thawing, sky.Settling);
        if (water.Enabled)
            water.DrawWater(g);
        foreach (var q in plane.Balls)
        {
            if (!surfaces.Shown(q) || q.bed == null)
                continue;
            renderer.Lump(g, q);
        }
        if (panelMask != null)
            g.Pop();
        foreach (var q in plane.Balls)
            if (q.bed == null)
                renderer.Lump(g, q);
        renderer.DrawFragments(g, plane.Debris.Pieces);
        if (panelMask != null)
            g.PushClip(panelMask);
        if (water.Enabled)
            water.DrawPools(g, sky.Solar, sky.Thawing);

        foreach (var shelf in surfaces.Edges)
            DrawShelf(g, shelf);
        renderer.ShelfArt(g, surfaces.Floor);
        if (surfaces.Visible)
            DrawShelf(g, surfaces.Rim);
    }

    void DrawShelf(DrawingContext g, SnowSurface shelf)
    {
        if (shelf.pieces == null)
        {
            renderer.ShelfArt(g, shelf);
            return;
        }
        foreach (var part in shelf.pieces)
        {
            g.PushClip(new RectangleGeometry(part));
            renderer.ShelfArt(g, shelf);
            g.Pop();
        }
    }
}
