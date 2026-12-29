using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace TapoViewer.Services;

public sealed class RecordingService : IDisposable
{
    private Process? _process;
    private bool _disposed;

    public string? OutputFile { get; private set; }
    public bool IsRecording => _process != null && !_process.HasExited;

    public void Start(string rtspUrl, string outputFile)
    {
        Stop();

        Directory.CreateDirectory(Path.GetDirectoryName(outputFile)!);

        var args = new List<string>
        {
            "-hide_banner",
            "-loglevel", "error",
            "-fflags", "nobuffer",
            "-flags", "low_delay",
            "-rtsp_transport", "tcp",
            "-analyzeduration", "0",
            "-probesize", "32",
            "-i", rtspUrl,
            "-c:v", "copy",
            // Tapo kameralarının sesi pcm_alaw; MP4 bu kodeği desteklemez.
            // AAC'ye çevirerek kaydın oynatılabilir olmasını sağla.
            "-c:a", "aac",
            "-b:a", "64k",
            "-f", "mp4",
            "-movflags", "+frag_keyframe+empty_moov",
            "-y",
            outputFile
        };

        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);

        _process = new Process { StartInfo = startInfo };
        _process.EnableRaisingEvents = true;
        _process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                Logger.Warn($"Kayıt ffmpeg: {e.Data}");
        };
        _process.Start();
        // Stderr'i sürekli oku: aksi halde boru dolar ve ffmpeg kayıt sırasında bloke olur.
        _process.BeginErrorReadLine();
        OutputFile = outputFile;
    }

    public void Stop()
    {
        try
        {
            // ffmpeg'i düzgün kapat (q tuşu), böylece MP4 dosyası bozulmaz
            if (_process != null && !_process.HasExited)
            {
                var stdin = _process.StandardInput;
                if (stdin != null)
                {
                    try { stdin.Write("q"); stdin.Flush(); } catch { }
                }
                try { _process.WaitForExit(5000); } catch { }
            }

            if (_process != null && !_process.HasExited)
            {
                try { _process.Kill(); } catch { }
            }
        }
        catch { }
        _process?.Dispose();
        _process = null;
        OutputFile = null;
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
