using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.VisualTree;
using TapoViewer.Services;
using TapoViewer.ViewModels;

namespace TapoViewer;

/// <summary>
/// Yüzen pencere durumu (konum, boyut, sabitleme). Ayarlarda saklanır.
/// </summary>
public readonly record struct FloatingWindowState(
    double? X, double? Y, double Width, double Height, bool IsPinned);

/// <summary>
/// Firefox PiP benzeri, çerçevesiz, sürüklenebilir, yeniden boyutlandırılabilir
/// ve isteğe bağlı olarak her zaman üstte kalan yüzen canlı video penceresi.
/// Ana pencereden bağımsızdır; ana pencere küçültülse bile ekranda kalır.
/// </summary>
public partial class FloatingCameraWindow : Window
{
    private const double MinFloatingWidth = 240;
    private const double MinFloatingHeight = 135;
    private const double DefaultWidth = 480;
    private const double DefaultHeight = 270;
    private const double ScreenMargin = 24;

    private readonly CameraViewModel _camera;
    private readonly Action<FloatingWindowState, bool>? _onStateChanged;
    private readonly Action? _onFullscreenRequested;
    private readonly Border? _rootBorder;
    private readonly Border? _topBar;
    private readonly Border? _resizeGrip;
    private readonly Button? _pinButton;

    private bool _controlsVisible;
    private bool _isPinned;
    private bool _isReady;
    private bool _isResizing;
    private Point _resizeStartPoint;
    private double _resizeStartWidth;
    private double _resizeStartHeight;
    private System.Threading.Timer? _saveTimer;

    // Konum/boyut, pencere özelliklerinden değil gerçek olaylardan izlenir;
    // böylece pencere açılırken oluşan geçici (0,0) değeri kaydedilmez.
    private double? _lastX;
    private double? _lastY;
    private double _lastWidth;
    private double _lastHeight;
    private PixelPoint? _pendingPosition;

    public FloatingCameraWindow(
        CameraViewModel camera,
        FloatingWindowState initialState,
        Action<FloatingWindowState, bool>? onStateChanged = null,
        Action? onFullscreenRequested = null)
    {
        InitializeComponent();
        _camera = camera;
        _onStateChanged = onStateChanged;
        _onFullscreenRequested = onFullscreenRequested;

        Title = LocalizationService.Instance.Get("Floating_Title");
        FlowDirection = LocalizationService.Instance.FlowDirection;
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

        _rootBorder = this.FindControl<Border>("RootBorder");
        _topBar = this.FindControl<Border>("TopBar");
        _resizeGrip = this.FindControl<Border>("ResizeGrip");
        _pinButton = this.FindControl<Button>("PinButton");

        // Fare yüzen pencerenin üzerine gelince kontroller animasyonla görünür,
        // pencereden ayrılınca animasyonla kaybolur.
        if (_rootBorder != null)
        {
            _rootBorder.PointerEntered += (_, _) => SetControlsVisible(true);
            _rootBorder.PointerExited += (_, _) => SetControlsVisible(false);
        }

        DataContext = _camera;

        _isPinned = initialState.IsPinned;
        Topmost = _isPinned;
        UpdatePinVisual();

        _lastX = initialState.X;
        _lastY = initialState.Y;

        ApplyInitialGeometry(initialState);

        Opened += (_, _) =>
        {
            _isReady = true;
            UpdatePinVisual();
            if (_isPinned)
                Topmost = true;

            // Konumu pencere görünür olduğunda kesin olarak uygula
            if (_pendingPosition.HasValue)
            {
                try { Position = _pendingPosition.Value; } catch { }
            }
        };

        PositionChanged += (_, e) =>
        {
            if (!_isReady || _isResizing)
                return;
            _lastX = e.Point.X;
            _lastY = e.Point.Y;
            ScheduleSave();
        };

        SizeChanged += (_, e) =>
        {
            if (!_isReady || _isResizing)
                return;
            if (e.NewSize.Width > 0 && e.NewSize.Height > 0)
            {
                _lastWidth = e.NewSize.Width;
                _lastHeight = e.NewSize.Height;
            }
            ScheduleSave();
        };

        Closed += (_, _) =>
        {
            _isReady = false;
            LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            try { _saveTimer?.Dispose(); } catch { }
            _saveTimer = null;
            NotifyStateChanged(true);
        };
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        try
        {
            Title = LocalizationService.Instance.Get("Floating_Title");
            FlowDirection = LocalizationService.Instance.FlowDirection;
            UpdatePinVisual();
        }
        catch { }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private double GetAspectRatio()
    {
        try
        {
            if (_camera.Width > 0 && _camera.Height > 0)
                return _camera.Width / (double)_camera.Height;
        }
        catch { }
        return 16.0 / 9.0;
    }

    private void ApplyInitialGeometry(FloatingWindowState state)
    {
        var aspect = GetAspectRatio();

        var width = state.Width > 0 ? state.Width : DefaultWidth;
        var height = state.Height > 0 ? state.Height : width / aspect;

        // En-boy oranını koru ve minimum boyutu uygula
        height = width / aspect;
        if (width < MinFloatingWidth)
        {
            width = MinFloatingWidth;
            height = width / aspect;
        }
        if (height < MinFloatingHeight)
        {
            height = MinFloatingHeight;
            width = height * aspect;
        }

        // Ekran çalışma alanına sığdır
        try
        {
            var screen = Screens.Primary;
            if (screen != null)
            {
                var maxW = Math.Max(MinFloatingWidth, screen.WorkingArea.Width / screen.Scaling);
                var maxH = Math.Max(MinFloatingHeight, screen.WorkingArea.Height / screen.Scaling);
                if (width > maxW)
                {
                    width = maxW;
                    height = width / aspect;
                }
                if (height > maxH)
                {
                    height = maxH;
                    width = height * aspect;
                }
            }
        }
        catch { }

        Width = Math.Round(width);
        Height = Math.Round(height);
        _lastWidth = Width;
        _lastHeight = Height;

        // Kayıtlı konum varsa geri yükle; yoksa sağ alt köşeye yerleştir.
        try
        {
            WindowStartupLocation = WindowStartupLocation.Manual;

            Screen? screen = null;
            if (state.X.HasValue && state.Y.HasValue)
            {
                screen = Screens.ScreenFromPoint(new PixelPoint((int)state.X.Value, (int)state.Y.Value))
                         ?? Screens.Primary;
            }
            else
            {
                screen = Screens.Primary;
            }

            if (screen != null)
            {
                var wa = screen.WorkingArea;
                var scaling = screen.Scaling > 0 ? screen.Scaling : 1.0;
                var pixelW = (int)Math.Ceiling(Width * scaling);
                var pixelH = (int)Math.Ceiling(Height * scaling);

                int x, y;
                if (state.X.HasValue && state.Y.HasValue)
                {
                    x = (int)state.X.Value;
                    y = (int)state.Y.Value;
                }
                else
                {
                    x = wa.Right - pixelW - (int)ScreenMargin;
                    y = wa.Bottom - pixelH - (int)ScreenMargin;
                }

                // Pencere tamamen ekran dışında kalmasın
                var maxX = Math.Max(wa.X, wa.Right - pixelW);
                var maxY = Math.Max(wa.Y, wa.Bottom - pixelH);
                x = Math.Clamp(x, wa.X, maxX);
                y = Math.Clamp(y, wa.Y, maxY);

                _pendingPosition = new PixelPoint(x, y);
                _lastX = x;
                _lastY = y;
                try { Position = _pendingPosition.Value; } catch { }
            }
        }
        catch { }
    }

    private void SetControlsVisible(bool visible)
    {
        if (_controlsVisible == visible)
            return;

        _controlsVisible = visible;
        try
        {
            var opacity = visible ? 1.0 : 0.0;
            if (_topBar != null)
                _topBar.Opacity = opacity;
            if (_resizeGrip != null)
                _resizeGrip.Opacity = opacity;
        }
        catch { }
    }

    private void UpdatePinVisual()
    {
        if (_pinButton == null)
            return;

        try
        {
            _pinButton.Background = new SolidColorBrush(
                Color.Parse(_isPinned ? "#1F6FEB" : "#77000000"));
            ToolTip.SetTip(_pinButton, LocalizationService.Instance.Get(
                _isPinned ? "Float_TipPinOn" : "Float_TipPinOff"));
        }
        catch { }
    }

    private void ScheduleSave()
    {
        try
        {
            _saveTimer?.Dispose();
            _saveTimer = new System.Threading.Timer(_ =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (_isReady)
                        NotifyStateChanged(true);
                });
            }, null, TimeSpan.FromMilliseconds(800), Timeout.InfiniteTimeSpan);
        }
        catch { }
    }

    private void NotifyStateChanged(bool saveImmediately)
    {
        if (_onStateChanged == null)
            return;

        try
        {
            var w = _lastWidth > 0 ? _lastWidth : Width;
            var h = _lastHeight > 0 ? _lastHeight : Height;
            _onStateChanged(
                new FloatingWindowState(_lastX, _lastY, w, h, _isPinned),
                saveImmediately);
        }
        catch { }
    }

    private void DragArea_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (IsWithinButton(e.Source) || IsWithinNamedControl(e.Source, "ResizeGrip"))
            return;

        try
        {
            BeginMoveDrag(e);
            e.Handled = true;
        }
        catch { }
    }

    private static bool IsWithinButton(object? source)
    {
        var current = source as Visual;
        while (current != null)
        {
            if (current is Button)
                return true;
            current = current.GetVisualParent();
        }
        return false;
    }

    private bool IsWithinNamedControl(object? source, string name)
    {
        var current = source as Visual;
        while (current != null)
        {
            if (current is Control c && c.Name == name)
                return true;
            current = current.GetVisualParent();
        }
        return false;
    }

    private void Pin_Click(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _isPinned = !_isPinned;
        Topmost = _isPinned;
        UpdatePinVisual();
        NotifyStateChanged(true);
    }

    private void Snapshot_Click(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _camera.Snapshot();
    }

    private void Record_Click(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_camera.IsRecording)
            _camera.StopRecording();
        else
            _camera.StartRecording();
    }

    private void Fullscreen_Click(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_onFullscreenRequested != null)
        {
            _onFullscreenRequested();
        }
        else
        {
            try
            {
                new FullscreenCameraWindow(_camera).Show();
                Close();
            }
            catch { }
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Close();
    }

    private void CaptureLink_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        _camera.OpenCaptureFolder();
    }

    private void ResizeGrip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        e.Handled = true;
        _isResizing = true;
        _resizeStartPoint = e.GetPosition(this);
        _resizeStartWidth = Bounds.Width > 0 ? Bounds.Width : Width;
        _resizeStartHeight = Bounds.Height > 0 ? Bounds.Height : Height;

        if (sender is Control grip)
        {
            try { e.Pointer.Capture(grip); } catch { }
        }
    }

    private void ResizeGrip_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isResizing)
            return;

        var pos = e.GetPosition(this);
        var dx = pos.X - _resizeStartPoint.X;
        var dy = pos.Y - _resizeStartPoint.Y;
        var aspect = GetAspectRatio();

        double width, height;

        // Yatay veya dikey hareketin baskın olanına göre boyutlandır, oranı koru
        if (Math.Abs(dx) >= Math.Abs(dy))
        {
            width = Math.Max(MinFloatingWidth, _resizeStartWidth + dx);
            height = width / aspect;
            if (height < MinFloatingHeight)
            {
                height = MinFloatingHeight;
                width = height * aspect;
            }
        }
        else
        {
            height = Math.Max(MinFloatingHeight, _resizeStartHeight + dy);
            width = height * aspect;
            if (width < MinFloatingWidth)
            {
                width = MinFloatingWidth;
                height = width / aspect;
            }
        }

        // Ekran çalışma alanını aşma
        try
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen != null)
            {
                var maxW = Math.Max(MinFloatingWidth, screen.WorkingArea.Width / screen.Scaling);
                var maxH = Math.Max(MinFloatingHeight, screen.WorkingArea.Height / screen.Scaling);
                if (width > maxW)
                {
                    width = maxW;
                    height = width / aspect;
                }
                if (height > maxH)
                {
                    height = maxH;
                    width = height * aspect;
                }
            }
        }
        catch { }

        Width = Math.Round(width);
        Height = Math.Round(height);
        e.Handled = true;
    }

    private void ResizeGrip_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isResizing)
            return;

        _isResizing = false;
        try { e.Pointer.Capture(null); } catch { }
        e.Handled = true;
        CaptureResizeResult();
        NotifyStateChanged(true);
    }

    private void ResizeGrip_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_isResizing)
        {
            _isResizing = false;
            CaptureResizeResult();
            NotifyStateChanged(true);
        }
    }

    private void CaptureResizeResult()
    {
        // SizeChanged sırasında _isResizing true olduğundan burada son boyutu al
        try
        {
            var size = Bounds.Size;
            if (size.Width > 0 && size.Height > 0)
            {
                _lastWidth = size.Width;
                _lastHeight = size.Height;
            }
        }
        catch { }
    }
}
