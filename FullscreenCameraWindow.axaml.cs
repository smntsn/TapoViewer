using System.ComponentModel;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Markup.Xaml;
using TapoViewer.Services;
using TapoViewer.ViewModels;

namespace TapoViewer;

public partial class FullscreenCameraWindow : Window
{
    private readonly CameraViewModel _camera;
    private readonly Action? _onFloatingRequested;
    private Image? _imageControl;
    private TextBlock? _ipText;
    private TextBlock? _statusText;
    private TextBlock? _recordingText;
    private TextBlock? _captureLinkText;
    private TextBlock? _captureTitleText;
    private TextBlock? _zoomText;
    private readonly System.Threading.Timer? _timer;
    private double _zoomLevel = 1.0;
    // En küçük zoom seviyesi 1.0: görüntü pencereye tam sığar, daha küçülüp pencere içinde boşluk bırakmaz.
    private const double MinZoom = 1.0;
    private const double MaxZoom = 4.0;
    private const double ZoomStep = 0.1;

    // Pan (sürükle-göster) durumu
    private bool _isPanning;
    private Point _panStartPoint;
    private double _panOffsetX;
    private double _panOffsetY;

    public FullscreenCameraWindow(CameraViewModel camera, Action? onFloatingRequested = null)
    {
        InitializeComponent();
        _camera = camera;
        _onFloatingRequested = onFloatingRequested;

        Title = LocalizationService.Instance.Get("Fullscreen_Title");
        FlowDirection = LocalizationService.Instance.FlowDirection;
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

        // Klavye tuşlarını yakalayabilmek için pencereye focus odakla
        Focusable = true;
        Focus();

        _ipText = this.FindControl<TextBlock>("FullscreenIp");
        _statusText = this.FindControl<TextBlock>("FullscreenStatus");
        _recordingText = this.FindControl<TextBlock>("FullscreenRecording");
        _captureLinkText = this.FindControl<TextBlock>("FullscreenCaptureLink");
        _captureTitleText = this.FindControl<TextBlock>("FullscreenCaptureTitle");
        _zoomText = this.FindControl<TextBlock>("FullscreenZoom");
        _imageControl = this.FindControl<Image>("FullscreenImage");

        // Veri bağlamı olarak kamerayı ayarla, XAML'deki {Binding Image} otomatik çalışır.
        DataContext = _camera;

        // Kamera kare geldiğinde anında pencereyi yenile (WriteableBitmap pikseli değiştiğinde
        // tekstürü zorla yeniden yüklemek için InvalidateVisual gereklidir).
        _camera.PropertyChanged += Camera_PropertyChanged;

        UpdateDisplay();

        _timer = new System.Threading.Timer(_ =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                UpdateDisplay();
            });
        }, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(33));

        Closed += (s, e) =>
        {
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            _timer?.Dispose();
            _camera.PropertyChanged -= Camera_PropertyChanged;
        };
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        try
        {
            Title = LocalizationService.Instance.Get("Fullscreen_Title");
            FlowDirection = LocalizationService.Instance.FlowDirection;
            UpdateDisplay();
        }
        catch { }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void Camera_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CameraViewModel.Image)
            || e.PropertyName == nameof(CameraViewModel.Status)
            || e.PropertyName == nameof(CameraViewModel.IsRecording)
            || e.PropertyName == nameof(CameraViewModel.RecordingElapsed)
            || e.PropertyName == nameof(CameraViewModel.LastCapturePath)
            || e.PropertyName == nameof(CameraViewModel.CaptureNotificationTitle)
            || e.PropertyName == nameof(CameraViewModel.ShowCaptureLink))
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(UpdateDisplay);
        }
    }

    private void UpdateDisplay()
    {
        try
        {
            if (_ipText != null) _ipText.Text = _camera.Ip;
            if (_statusText != null) _statusText.Text = _camera.Status;

            if (_recordingText != null)
            {
                if (_camera.IsRecording)
                    _recordingText.Text = LocalizationService.Instance.Format("Fullscreen_Recording", _camera.RecordingElapsed);
                else
                    _recordingText.Text = string.Empty;
            }

            if (_captureTitleText != null)
                _captureTitleText.Text = _camera.CaptureNotificationTitle;

            if (_captureLinkText != null)
                _captureLinkText.Text = _camera.LastCapturePath;
        }
        catch
        {
            // Görüntü güncellenemediğinde uygulama çökmemesini engelle
        }
    }

    private void CloseFullscreen_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Close();
    }

    private void FloatingWindowButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (_onFloatingRequested != null)
        {
            _onFloatingRequested();
        }
        else
        {
            Close();
        }
    }

    private void SnapshotFullscreen_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _camera.Snapshot();
    }

    private void RecordFullscreen_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_camera.IsRecording)
            _camera.StopRecording();
        else
            _camera.StartRecording();
    }

    private void CaptureLinkFullscreen_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        e.Handled = true;
        _camera.OpenCaptureFolder();
    }

    private void ZoomInButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ZoomIn();
    }

    private void ZoomOutButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ZoomOut();
    }

    private void ResetZoomButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ResetZoom();
    }

    // Yakınlaştırma (+ / - tuşları)
    private void ApplyZoom()
    {
        if (_imageControl == null || _zoomText == null)
            return;

        // ScaleTransform + TranslateTransform (pan) birleşimi
        var group = new TransformGroup();
        group.Children.Add(new ScaleTransform(_zoomLevel, _zoomLevel));
        group.Children.Add(new TranslateTransform(_panOffsetX, _panOffsetY));
        _imageControl.RenderTransform = group;

        // Zoom seviyesini göster (%)
        var loc = LocalizationService.Instance;
        _zoomText.Text = loc.Format("Fullscreen_ZoomLevel", _zoomLevel.ToString("P0", loc.Culture));
        _zoomText.IsVisible = true;

        // 3 saniye sonra gizle
        _ = System.Threading.Tasks.Task.Delay(3000).ContinueWith(_ =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _zoomText.IsVisible = false;
            });
        });
    }

    public void ZoomIn()
    {
        if (_zoomLevel < MaxZoom)
        {
            _zoomLevel = Math.Round(_zoomLevel + ZoomStep, 1);
            if (_zoomLevel > MaxZoom) _zoomLevel = MaxZoom;
            _panOffsetX = 0;
            _panOffsetY = 0;
            ApplyZoom();
        }
    }

    public void ZoomOut()
    {
        if (_zoomLevel > MinZoom)
        {
            _zoomLevel = Math.Round(_zoomLevel - ZoomStep, 1);
            if (_zoomLevel < MinZoom) _zoomLevel = MinZoom;
            _panOffsetX = 0;
            _panOffsetY = 0;
            ApplyZoom();
        }
    }

    // Sol fare tuşu ile pan (sürükle-göster)
    private void Image_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isPanning = true;
            _panStartPoint = e.GetPosition(this);
            e.Handled = true;
        }
    }

    private void Image_PointerMoved(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        if (!_isPanning)
            return;

        var currentPoint = e.GetPosition(this);
        var deltaX = currentPoint.X - _panStartPoint.X;
        var deltaY = currentPoint.Y - _panStartPoint.Y;

        _panOffsetX += deltaX;
        _panOffsetY += deltaY;
        _panStartPoint = currentPoint;

        ApplyZoom();
        e.Handled = true;
    }

    private void Image_PointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        _isPanning = false;
    }

    // Fare tekerleği ile zoom (control koordinatlarında mouse pozisyonu sabit kalsın)
    private void Image_PointerWheelChanged(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (_imageControl == null)
            return;

        var delta = e.Delta.Y;
        var mousePos = e.GetPosition(_imageControl); // control koordinatlarında

        if (delta > 0)
            ZoomInAt(mousePos);
        else if (delta < 0)
            ZoomOutAt(mousePos);

        e.Handled = true;
    }

    private void ZoomInAt(Point mousePos)
    {
        if (_zoomLevel < MaxZoom)
        {
            var oldZoom = _zoomLevel;
            _zoomLevel = Math.Round(_zoomLevel + ZoomStep, 1);
            if (_zoomLevel > MaxZoom) _zoomLevel = MaxZoom;
            AdjustPanForZoomAt(mousePos, oldZoom, _zoomLevel);
            ApplyZoom();
        }
    }

    private void ZoomOutAt(Point mousePos)
    {
        if (_zoomLevel > MinZoom)
        {
            var oldZoom = _zoomLevel;
            _zoomLevel = Math.Round(_zoomLevel - ZoomStep, 1);
            if (_zoomLevel < MinZoom) _zoomLevel = MinZoom;
            if (_zoomLevel <= MinZoom)
            {
                // En küçük seviyede görüntü pencereye tam otursun, kayma kalmasın.
                _panOffsetX = 0;
                _panOffsetY = 0;
            }
            else
            {
                AdjustPanForZoomAt(mousePos, oldZoom, _zoomLevel);
            }
            ApplyZoom();
        }
    }

    // Control koordinatlarında mouse pozisyonu sabit kalsın (merkez referanslı)
    private void AdjustPanForZoomAt(Point mousePos, double oldZoom, double newZoom)
    {
        // RenderTransformOrigin (0.5, 0.5) nedeniyle zoom kontrol merkezi etrafında olur
        // screenPos = mousePos * zoom + center * (1 - zoom) + panOffset
        // Sabit screenPos için:
        // panOffsetNew = panOffsetOld + (mousePos - center) * (oldZoom - newZoom)
        var centerX = _imageControl?.Bounds.Width / 2.0 ?? 0;
        var centerY = _imageControl?.Bounds.Height / 2.0 ?? 0;

        _panOffsetX += (mousePos.X - centerX) * (oldZoom - newZoom);
        _panOffsetY += (mousePos.Y - centerY) * (oldZoom - newZoom);
    }

    // Zoom'u orijinal boyuta (1.0) ve pan'ı sıfırla
    public void ResetZoom()
    {
        _zoomLevel = 1.0;
        _panOffsetX = 0;
        _panOffsetY = 0;
        ApplyZoom();
    }

    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Avalonia.Input.Key.OemPlus || e.Key == Avalonia.Input.Key.Add)
        {
            ZoomIn();
            e.Handled = true;
        }
        else if (e.Key == Avalonia.Input.Key.OemMinus || e.Key == Avalonia.Input.Key.Subtract)
        {
            ZoomOut();
            e.Handled = true;
        }
    }
}
