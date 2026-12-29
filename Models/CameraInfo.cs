namespace TapoViewer.Models;

public sealed class CameraInfo
{
    public string Ip { get; set; } = string.Empty;
    public string RtspUrl { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
}
