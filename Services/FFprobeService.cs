using System.Diagnostics;

namespace TapoViewer.Services;

public sealed class FFprobeService : IDisposable
{
    public (int Width, int Height)? Probe(string rtspUrl)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "ffprobe",
                Arguments = $"-v error -select_streams v:0 -show_entries stream=width,height -of csv=s=x:p=0 \"{rtspUrl}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var p = Process.Start(psi);
            if (p == null)
                return null;

            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);

            var parts = output.Trim().Split('x');
            if (parts.Length == 2 &&
                int.TryParse(parts[0], out var w) &&
                int.TryParse(parts[1], out var h) &&
                w > 0 && h > 0)
            {
                return (w, h);
            }
        }
        catch
        {
            // ffprobe yok veya stream erişilemiyor - varsayılan değere dönecek
        }

        return null;
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}
