using System.IO;

namespace Floe.Core.Services;

/// <summary>
/// The one diagnostics log, %TEMP%\floe.log. Lines carry their date, and a full file becomes floe.old.log (the one
/// before it goes), so the log never holds more than two files' worth.
/// </summary>
public static class FloeLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();

    public static string FilePath { get; } = Path.Combine(Path.GetTempPath(), "floe.log");

    public static void Write(string line) => Write(line, FilePath, MaxBytes);

    internal static void Write(string line, string path, long maxBytes)
    {
        try
        {
            lock (Gate)
            {
                Rotate(path, maxBytes);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch
        {
            // logging must never throw
        }
    }

    private static void Rotate(string path, long maxBytes)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length >= maxBytes) File.Move(path, Path.ChangeExtension(path, ".old.log"), overwrite: true);
        }
        catch
        {
            // another Floe is writing just now: the next line tries again
        }
    }
}
