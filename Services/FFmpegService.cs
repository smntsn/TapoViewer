using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TapoViewer.Services;

public sealed class FFmpegService : IDisposable
{
    private Process? _process;
    private Stream? _stdout;
    private readonly byte[] _bgrBuffer;
    private readonly byte[] _bgraBuffer;
    private readonly int _frameSizeBgr;
    private readonly int _frameSizeBgra;
    private bool _disposed;

    public FFmpegService(int width, int height)
    {
        Width = width;
        Height = height;
        _frameSizeBgr = width * height * 3;       // BGR24
        _frameSizeBgra = width * height * 4;      // BGRA32
        _bgrBuffer = new byte[_frameSizeBgr];
        _bgraBuffer = new byte[_frameSizeBgra];
    }

    public int Width { get; }
    public int Height { get; }

    public event Action<byte[]>? FrameReceived;
    public event Action<string>? ErrorReceived;
    public event Action? Exited;

    public void Start(string rtspUrl)
    {
        Logger.Info($"FFmpeg başlatılıyor: {rtspUrl}");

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
            "-f", "rawvideo",
            "-pix_fmt", "bgr24",
            "-r", "10",
            "-"
        };

        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = string.Join(" ", args.Select(a => a.Contains(" ") ? $"\"{a}\"" : a)),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        _process = new Process { StartInfo = startInfo };
        _process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                ErrorReceived?.Invoke(e.Data);
        };
        _process.EnableRaisingEvents = true;
        _process.Exited += (_, _) => Exited?.Invoke();

        _process.Start();
        _process.BeginErrorReadLine();
        _stdout = _process.StandardOutput.BaseStream;

        _ = Task.Run(ReadFramesAsync);
    }

    private async Task ReadFramesAsync()
    {
        int frameCount = 0;
        try
        {
            while (!_disposed && _stdout != null)
            {
                int read = await ReadExactAsync(_stdout, _bgrBuffer, 0, _frameSizeBgr);
                if (read == 0)
                    break;

                if (read == _frameSizeBgr)
                {
                    ConvertBgrToBgra(_bgrBuffer, _bgraBuffer);
                    // Kopya oluştur ki UI thread'de güvenle kullanılsın
                    var frameCopy = new byte[_frameSizeBgra];
                    Array.Copy(_bgraBuffer, frameCopy, _frameSizeBgra);
                    FrameReceived?.Invoke(frameCopy);

                    frameCount++;
                    if (frameCount % 30 == 0)
                        Logger.Info($"FFmpeg: {frameCount} kare işlendi");
                }
            }
        }
        catch (Exception ex)
        {
            ErrorReceived?.Invoke(ex.Message);
        }
        finally
        {
            Logger.Info($"FFmpeg: Akış sona erdi, toplam {frameCount} kare");
            Exited?.Invoke();
        }
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, int offset, int count)
    {
        int totalRead = 0;
        while (totalRead < count)
        {
            var read = await stream.ReadAsync(buffer, offset + totalRead, count - totalRead);
            if (read == 0)
                break;
            totalRead += read;
        }
        return totalRead;
    }

    private static void ConvertBgrToBgra(byte[] bgr, byte[] bgra)
    {
        for (int i = 0, j = 0; i < bgr.Length; i += 3, j += 4)
        {
            bgra[j] = bgr[i];     // B
            bgra[j + 1] = bgr[i + 1]; // G
            bgra[j + 2] = bgr[i + 2]; // R
            bgra[j + 3] = 255;    // A
        }
    }

    public void Stop()
    {
        try
        {
            Logger.Info("FFmpeg durduruluyor...");
            _process?.Kill();
        }
        catch { }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _stdout?.Dispose();
        _process?.Dispose();
        GC.SuppressFinalize(this);
    }
}
