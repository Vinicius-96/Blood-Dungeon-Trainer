using System.Globalization;

namespace Trainer.Core.Logging;

public enum LogLevel { Debug, Info, Warning, Error }

public interface ILog
{
    void Write(LogLevel level, string source, string message, Exception? error = null);
}

public static class LogExtensions
{
    public static void Info(this ILog log, string source, string message) => log.Write(LogLevel.Info, source, message);
    public static void Warn(this ILog log, string source, string message, Exception? e = null) => log.Write(LogLevel.Warning, source, message, e);
    public static void Error(this ILog log, string source, string message, Exception? e = null) => log.Write(LogLevel.Error, source, message, e);
}

/// <summary>Local, rotating, tab-separated log. Nothing leaves the computer.</summary>
public sealed class FileLog(string directory, string name, long maxBytes = 1_000_000, int keep = 3) : ILog
{
    private readonly Lock _gate = new();
    public string FilePath { get; } = Path.Combine(directory, name + ".log");
    public LogLevel Minimum { get; set; } = LogLevel.Info;

    public void Write(LogLevel level, string source, string message, Exception? error = null)
    {
        if (level < Minimum) return;
        var text = error is null ? message : $"{message} | {error.GetType().Name}: {error.Message}";
        var line = string.Join("\t", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
            level.ToString().ToUpperInvariant(), source, text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' '));
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                Rotate();
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A log that cannot be written must not stop the trainer.
            }
        }
    }

    private void Rotate()
    {
        var file = new FileInfo(FilePath);
        if (!file.Exists || file.Length < maxBytes) return;
        for (var i = keep - 1; i >= 1; i--)
            if (File.Exists($"{FilePath}.{i}")) File.Move($"{FilePath}.{i}", $"{FilePath}.{i + 1}", true);
        File.Move(FilePath, $"{FilePath}.1", true);
    }
}
