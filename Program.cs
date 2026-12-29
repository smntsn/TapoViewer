using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;

namespace TapoViewer;

internal sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        EnsureFfmpegOnPath();
        return BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    // ffmpeg/ffprobe must be on PATH for FFmpegService to locate them.
    // If not already resolvable, search common install locations and add the
    // directory containing ffmpeg to PATH so the RTSP worker can launch it.
    private static void EnsureFfmpegOnPath()
    {
        if (IsCommandAvailable("ffmpeg") && IsCommandAvailable("ffprobe"))
            return;

        var candidateDirs = new[]
        {
            // Windows (common video tooling bundles)
            @"C:\Program Files\Shotcut",
            @"C:\Program Files\kdenlive\bin",
            @"C:\Program Files\Krita (x64)\bin",
            @"C:\Program Files\ffmpeg\bin",
            @"C:\Program Files\ffmpeg-master-latest-win64-gpl\bin",
            @"C:\Program Files\Agent\dlls\x64",
            // Linux (paket yöneticileri, snap/flatpak ve kullanıcı kurulumları)
            "/usr/bin",
            "/usr/local/bin",
            "/opt/ffmpeg/bin",
            "/snap/bin",
            "/var/lib/flatpak/exports/bin",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? string.Empty, ".local", "bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? string.Empty, "bin"),
        };

        foreach (var dir in candidateDirs)
        {
            if (!Directory.Exists(dir))
                continue;

            var ffmpeg = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? Path.Combine(dir, "ffmpeg.exe")
                : Path.Combine(dir, "ffmpeg");
            var ffprobe = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? Path.Combine(dir, "ffprobe.exe")
                : Path.Combine(dir, "ffprobe");

            if (File.Exists(ffmpeg) && File.Exists(ffprobe))
            {
                var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                if (!currentPath.Split(Path.PathSeparator).Contains(dir, StringComparer.OrdinalIgnoreCase))
                {
                    Environment.SetEnvironmentVariable("PATH", dir + Path.PathSeparator + currentPath);
                }
                return;
            }
        }
    }

    private static bool IsCommandAvailable(string name)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = name,
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = System.Diagnostics.Process.Start(psi);
            return p != null && p.WaitForExit(3000) && p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
