namespace AirMeta;

public static class Logger
{
    static readonly object Gate = new();
    public static event Action<DateTime, string, string>? Entry;

    public static void Write(string level, string message)
    {
        var now = DateTime.Now;
        Entry?.Invoke(now, level, message);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppSettings.Dir);
                var path = Path.Combine(AppSettings.Dir, "bridge.log");
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 2_000_000)
                    File.Move(path, Path.Combine(AppSettings.Dir, "bridge.old.log"), true);
                File.AppendAllText(path, $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch { /* logging mag nooit de app laten crashen */ }
    }
}
