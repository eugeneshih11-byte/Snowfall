using System;
using static LinkChecks;

internal static class ArrivalChecks
{
    internal static void Verify()
    {
        var pc = new ArrivalPacer();
        var phone = new ArrivalPacer();
        RequireLink(
            pc.Admit(0)
                && !pc.Admit(0)
                && !pc.Admit(79)
                && phone.Admit(1)
                && pc.Admit(80)
                && !phone.Admit(80)
                && phone.Admit(81),
            "per-peer 80ms"
        );
        var plane = new Drift(800, 460).Plane;
        var shot = new Flight
        {
            y = .5f,
            z = .5f,
            r = 12,
            vx = 220,
        };
        var invalid = shot;
        invalid.loose = float.NaN;
        RequireLink(!plane.Enter(invalid), "invalid 2D arrival");
        for (int i = 0; i < Flight.BallLimit; i++)
            RequireLink(plane.Enter(shot), "arrival before cap");
        RequireLink(!plane.Enter(shot) && plane.Balls.Count == Flight.BallLimit, "2D full");
        var removed = plane.Balls[0];
        plane.Bodies.Detach(removed);
        plane.Balls.RemoveAt(0);
        RequireLink(plane.Enter(shot), "2D slot reused");
        var debris = plane.Debris;
        for (int i = 0; i < SnowDebris.PieceLimit + 1; i++)
            debris.Shed(0, 0, 30, 0);
        debris.Burst(removed, 360);
        double total = 0;
        foreach (var piece in debris.Pieces)
            total += piece.volume;
        RequireLink(
            debris.Pieces.Count == SnowDebris.PieceLimit
                && Math.Abs(total - debris.Released) < .0001,
            "fragment mass at capacity"
        );
        var options = new Tuning();
        options.Set("volume", 1);
        options.Set("smooth3", 0);
        options.Set("spacing", 5);
        options.Set("settle", 0);
        options.Set("auto", 0);
        var scene = new Drift(800, 460, options);
        try
        {
            var worker = scene.VolumeView.Solver;
            invalid = shot;
            invalid.r = 98;
            RequireLink(worker.Enter(invalid), "well-formed request reaches solver");
            VolumeChecks.TestVolumeFrame(scene, -100, -100);
            RequireLink(
                worker.RejectedArrivals == 1 && worker.Last.balls == 0 && worker.Error == null,
                "3D import refused"
            );
            RequireLink(worker.Enter(shot), "valid following shot");
            VolumeChecks.TestVolumeFrame(scene, -100, -100);
            RequireLink(
                worker.Last.balls == 1 && worker.Error == null && scene.InVolume,
                "3D recovers"
            );
        }
        finally
        {
            scene.CloseVolume();
        }
        Console.WriteLine(
            "PASS independent arrival pacing, 2D capacity, fragment mass, 3D worker survives refusal"
        );
    }
}
