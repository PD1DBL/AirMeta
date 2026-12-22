namespace AirMeta;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\AirMeta", out bool first);
        if (!first) return;     // draait al (bijvoorbeeld in het systeemvak): geen melding
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Logger.Write("ERR", $"Onverwachte fout (UI): {e.Exception}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Logger.Write("ERR", $"Onverwachte fout: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => { Logger.Write("ERR", $"Onverwachte taakfout: {e.Exception}"); e.SetObserved(); };

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.Contains("--background", StringComparer.OrdinalIgnoreCase)));
    }
}
