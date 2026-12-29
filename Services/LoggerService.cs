using System;
using System.IO;
using System.Text;

namespace TapoViewer.Services;

public static class Logger
{
    private static readonly object _lock = new();
    private static readonly string _logPath;

    static Logger()
    {
        // Log dosyasını kullanıcı temp klasörüne yaz (yazma izni sorunu olmasın)
        var logDir = Path.Combine(
            Environment.GetEnvironmentVariable("APPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TapoViewer", "logs");
        Directory.CreateDirectory(logDir);
        _logPath = Path.Combine(logDir, $"tapoviewer_{DateTime.Now:yyyyMMdd}.log");
    }

    public static void Info(string message)
        => Write("INFO", message);

    public static void Warn(string message)
        => Write("WARN", message);

    public static void Error(string message, Exception? ex = null)
        => Write("ERROR", ex != null ? $"{message}\n{ex}" : message);

    public static void Fatal(string message, Exception? ex = null)
        => Write("FATAL", ex != null ? $"{message}\n{ex}" : message);

    private static void Write(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}{Environment.NewLine}";
        try
        {
            lock (_lock)
            {
                File.AppendAllText(_logPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Log yazılamazsa sessize geç (uygulamayı bozmasın)
        }

        // Konsola da yaz (debug için)
        Console.Write(line);
    }
}
