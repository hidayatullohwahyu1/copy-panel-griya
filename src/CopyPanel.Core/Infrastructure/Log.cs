namespace CopyPanel.Core.Infrastructure;

/// <summary>Log sederhana ke file harian (%LOCALAPPDATA%\CopyPanel\logs). Tidak pernah melempar exception.</summary>
public static class Log
{
    static readonly object Gate = new();

    public static void Info(string message) => Write("INFO ", message);
    public static void Warn(string message) => Write("WARN ", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex == null ? message : $"{message}\r\n{ex}");

    static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.Logs);
                File.AppendAllText(Path.Combine(AppPaths.Logs, $"app-{DateTime.Now:yyyyMMdd}.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} {level} {message}\r\n");
            }
        }
        catch { }
    }
}
