using System;
using System.Runtime.InteropServices;

static class TestProgram
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--package")
        {
            SetProcessDPIAware();
            Environment.ExitCode = DistributionChecks.Run(args[1]);
            return;
        }
        Boot.ResolveDependencies();
        Run(args);
    }

    // Keep JIT resolution of physics types after the embedded DLL resolver.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining
    )]
    static void Run(string[] args)
    {
        SetProcessDPIAware();
        if (args.Length > 0 && args[0] == "link-peer-test")
        {
            LinkChecks.CheckPeer(args);
            return;
        }
        try
        {
            if (args.Length == 1 && args[0] == "--english")
                WeatherDesk.VerifyEnglish();
            else if (args.Length == 1 && args[0] == "--sleep")
                HibernateChecks.Measure();
            else if (args.Length == 1 && args[0] == "--edges")
                LinkChecks.VerifyFastEdges();
            else if (args.Length == 2 && args[0] == "--motion-error")
                PhoneChecks.VerifyMotionFailure(args[1]);
            else if (args.Length == 2 && args[0] == "--replay")
                ReplayChecks.Replay(args[1]);
            else
                DesktopScenarios.Test();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Environment.ExitCode = 1;
        }
    }
}
