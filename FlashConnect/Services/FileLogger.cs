using Android.Util;

namespace FlashConnect.Services;

public static class FileLogger
{
    private static StreamWriter? _writer;
    private static string? _currentDate;
    private static readonly object Lock = new();
    private static bool _initialized;
    private static string _baseDir = null!;

    private const string Tag = "FlashConnect";
    private const int MaxLogAgeDays = 7;

    public static void Init()
    {
        lock (Lock)
        {
            if (_initialized) return;

            // 优先用外部存储（adb shell 可读），fallback 到 AppDataDirectory
            _baseDir = GetExternalLogDir() ?? Path.Combine(FileSystem.AppDataDirectory, "logs");
            Directory.CreateDirectory(_baseDir);

            // 清理 7 天前的旧日志
            foreach (var f in Directory.GetFiles(_baseDir, "vpn-*.log"))
            {
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-MaxLogAgeDays))
                    File.Delete(f);
            }

            _initialized = true;
        }
    }

    private static string? GetExternalLogDir()
    {
        try
        {
            var context = global::Android.App.Application.Context;
            var external = context.GetExternalFilesDir(null);
            if (external != null)
            {
                var dir = Path.Combine(external.AbsolutePath, "logs");
                return dir;
            }
        }
        catch { }
        return null;
    }

    /// <summary>写日志到文件 + logcat</summary>
    /// <param name="source">来源标识（如 "CORE"）</param>
    /// <param name="message">日志内容</param>
    /// <param name="level">Android 日志级别，默认 Info</param>
    /// <param name="skipLogcat">是否跳过 logcat（用于过滤刷屏行）</param>
    public static void Write(string source, string message,
        LogLevel level = LogLevel.Info, bool skipLogcat = false)
    {
        if (!skipLogcat)
        {
            switch (level)
            {
                case LogLevel.Info:
                    Log.Info(Tag, $"[{source}] {message}");
                    break;
                case LogLevel.Warn:
                    Log.Warn(Tag, $"[{source}] {message}");
                    break;
                case LogLevel.Error:
                    Log.Error(Tag, $"[{source}] {message}");
                    break;
            }
        }

        WriteFile(level switch
        {
            LogLevel.Info => "INFO",
            LogLevel.Warn => "WARN",
            LogLevel.Error => "ERROR",
            _ => "INFO"
        }, source, message);
    }

    private static void WriteFile(string level, string source, string message)
    {
        lock (Lock)
        {
            EnsureWriter();
            _writer?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] [{source}] {message}");
        }
    }

    private static void EnsureWriter()
    {
        var date = DateTime.Now.ToString("yyyy-MM-dd");
        if (_currentDate == date && _writer != null)
            return;

        _writer?.Flush();
        _writer?.Dispose();
        _currentDate = date;

        var dir = _baseDir ?? Path.Combine(FileSystem.AppDataDirectory, "logs");
        var path = Path.Combine(dir, $"vpn-{date}.log");

        _writer = new StreamWriter(path, append: true) { AutoFlush = true };
    }

    /// <summary>获取今日日志的完整路径</summary>
    public static string TodayLogPath =>
        Path.Combine(_baseDir ?? Path.Combine(FileSystem.AppDataDirectory, "logs"),
            $"vpn-{DateTime.Now:yyyy-MM-dd}.log");
}

public enum LogLevel
{
    Info,
    Warn,
    Error
}
