using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using TapoViewer.Services;
using TapoViewer.ViewModels;

namespace TapoViewer;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;
    private readonly Dictionary<CameraViewModel, FloatingCameraWindow> _floatingWindows = new();
    private readonly Dictionary<CameraViewModel, FullscreenCameraWindow> _fullscreenWindows = new();
    private int _expandedOverlayVersion;
    private int _infoOverlayVersion;

    public MainWindow()
    {
        InitializeComponent();

        // Windows'ta Avalonia'nın AcrylicBlur efekti: arka plandaki masaüstü
        // buzlu cam gibi görünür. Desteklenmeyen platformlarda renkli yüzey kullanılır.
        if (OperatingSystem.IsWindows())
        {
            try
            {
                TransparencyLevelHint = new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur };
            }
            catch { }
        }

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;

        // Dil değişince yazım yönü ve açık overlay metinleri güncellenir
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        ApplyFlowDirection();
    }

    private void ApplyFlowDirection()
    {
        try { FlowDirection = LocalizationService.Instance.FlowDirection; } catch { }
    }

    /// <summary>
    /// Küçük ekranlarda (ör. 1366x768 Linux dizüstüleri) pencerenin çalışma alanının
    /// dışına taşmasını engeller; pencere gerekirse küçültülüp görünür alana taşınır.
    /// </summary>
    private void ClampToWorkingArea()
    {
        try
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen == null)
                return;

            var area = screen.WorkingArea;
            double scaling = screen.Scaling > 0 ? screen.Scaling : 1.0;
            double maxWidth = area.Width / scaling;
            double maxHeight = area.Height / scaling;

            if (maxWidth > 200 && Width > maxWidth)
                Width = Math.Max(MinWidth, maxWidth - 16);
            if (maxHeight > 200 && Height > maxHeight)
                Height = Math.Max(MinHeight, maxHeight - 16);

            // Pencere tamamen ekran dışında kalıyorsa görünür alana taşı
            double posX = Position.X;
            double posY = Position.Y;
            double areaX = area.X / scaling;
            double areaY = area.Y / scaling;

            if (posX + Width < areaX + 80 || posX > areaX + maxWidth - 80)
                posX = areaX + 16;
            if (posY < areaY - 8 || posY > areaY + maxHeight - 80)
                posY = areaY + 16;

            if (Math.Abs(posX - Position.X) > 0.5 || Math.Abs(posY - Position.Y) > 0.5)
                Position = new PixelPoint((int)Math.Round(posX * scaling), (int)Math.Round(posY * scaling));
        }
        catch { }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        ApplyFlowDirection();
        try
        {
            if (_vm?.SelectedCamera != null)
                ExpandedStatus.Text = _vm.SelectedCamera.Status;
        }
        catch { }
    }

    private void MainWindow_Loaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // Açılışta yumuşak belirme animasyonu
        try { RootContent.Opacity = 1; } catch { }

        ClampToWorkingArea();

        if (DataContext is MainViewModel vm)
        {
            _vm = vm;
            vm.PropertyChanged += Vm_PropertyChanged;
            vm.Cameras.CollectionChanged += Cameras_CollectionChanged;

            if (vm.IsIpDiscoveryInfoVisible)
                SetInfoOverlayVisible(true);
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
        if (_vm != null)
        {
            _vm.PropertyChanged -= Vm_PropertyChanged;
            _vm.Cameras.CollectionChanged -= Cameras_CollectionChanged;
        }

        // Ana pencere kapanınca yüzen ve tam ekran pencereleri de kapat (uygulama arka planda kalmasın)
        CloseAllFloatingWindows();
        CloseAllFullscreenWindows();

        // Kameraları, kayıtları durdur ve ayarları kaydet
        try { _vm?.Dispose(); } catch { }
    }

    private void Cameras_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        try
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                CloseAllFloatingWindows();
                CloseAllFullscreenWindows();
                return;
            }

            if (e.OldItems == null)
                return;

            foreach (var cam in e.OldItems.OfType<CameraViewModel>())
            {
                if (_floatingWindows.TryGetValue(cam, out var window))
                {
                    _floatingWindows.Remove(cam);
                    try { window.Close(); } catch { }
                }

                if (_fullscreenWindows.TryGetValue(cam, out var fullscreenWindow))
                {
                    _fullscreenWindows.Remove(cam);
                    try { fullscreenWindow.Close(); } catch { }
                }
            }
        }
        catch { }
    }

    private void CloseAllFloatingWindows()
    {
        foreach (var window in _floatingWindows.Values.ToList())
        {
            try { window.Close(); } catch { }
        }
        _floatingWindows.Clear();
    }

    private void CloseAllFullscreenWindows()
    {
        foreach (var window in _fullscreenWindows.Values.ToList())
        {
            try { window.Close(); } catch { }
        }
        _fullscreenWindows.Clear();
    }

    private void OpenFloatingWindow(CameraViewModel cam)
    {
        if (_vm == null)
            return;

        try
        {
            // Aynı kameranın yüzen penceresi zaten açıksa öne getir, yenisini oluşturma
            if (_floatingWindows.TryGetValue(cam, out var existing))
            {
                if (existing.WindowState == WindowState.Minimized)
                    existing.WindowState = WindowState.Normal;
                existing.Show();
                existing.Activate();
                return;
            }

            var window = new FloatingCameraWindow(
                cam,
                _vm.GetFloatingWindowState(),
                (state, saveNow) => _vm?.SaveFloatingWindowState(state, saveNow),
                () => SwitchFloatingToFullscreen(cam));

            _floatingWindows[cam] = window;
            window.Closed += (_, _) =>
            {
                if (_floatingWindows.TryGetValue(cam, out var current) && ReferenceEquals(current, window))
                    _floatingWindows.Remove(cam);
            };

            window.Show();
            Logger.Info($"{cam.Ip}: Yüzen video penceresi açıldı");
        }
        catch (Exception ex)
        {
            Logger.Error($"Yüzen pencere açma hatası: {ex.Message}");
        }
    }

    private void OpenFullscreenWindow(CameraViewModel cam)
    {
        try
        {
            if (_fullscreenWindows.TryGetValue(cam, out var existing))
            {
                if (existing.WindowState == WindowState.Minimized)
                    existing.WindowState = WindowState.Normal;
                existing.Show();
                existing.Activate();
                return;
            }

            var window = new FullscreenCameraWindow(
                cam,
                () => ReturnFullscreenToFloating(cam));

            _fullscreenWindows[cam] = window;
            window.Closed += (_, _) =>
            {
                if (_fullscreenWindows.TryGetValue(cam, out var current) && ReferenceEquals(current, window))
                    _fullscreenWindows.Remove(cam);
            };

            window.Show();
            Logger.Info($"{cam.Ip}: Tam ekran penceresi açıldı");
        }
        catch (Exception ex)
        {
            Logger.Error($"Tam ekran açma hatası: {ex.Message}");
        }
    }

    /// <summary>Yüzen pencereden tam ekrana geçer; yüzen pencere kapanırken konum/boyut/sabitleme durumu kaydedilir.</summary>
    private void SwitchFloatingToFullscreen(CameraViewModel cam)
    {
        if (_floatingWindows.TryGetValue(cam, out var floating))
        {
            _floatingWindows.Remove(cam);
            try { floating.Close(); } catch { }
        }

        Logger.Info($"{cam.Ip}: Yüzen pencereden tam ekrana geçildi");
        OpenFullscreenWindow(cam);
    }

    /// <summary>Tam ekrandan yüzen pencereye döner; kayıtlı konum/boyut/sabitleme ile yüzen pencere açılır.</summary>
    private void ReturnFullscreenToFloating(CameraViewModel cam)
    {
        if (_fullscreenWindows.TryGetValue(cam, out var window))
        {
            _fullscreenWindows.Remove(cam);
            try { window.Close(); } catch { }
        }

        Logger.Info($"{cam.Ip}: Tam ekrandan yüzen pencereye dönüldü");
        OpenFloatingWindow(cam);
    }

    private void FloatingCamera_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button button || button.DataContext is not CameraViewModel cam || _vm == null)
            return;

        OpenFloatingWindow(cam);
    }

    private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedCamera))
        {
            if (_vm?.SelectedCamera != null)
            {
                ExpandedIp.Text = _vm.SelectedCamera.Ip;
                ExpandedStatus.Text = _vm.SelectedCamera.Status;
                ExpandedImage.Source = _vm.SelectedCamera.Image;
                SetExpandedOverlayVisible(true);
            }
            else
            {
                SetExpandedOverlayVisible(false);
            }
        }
        else if (e.PropertyName == nameof(MainViewModel.IsIpDiscoveryInfoVisible))
        {
            SetInfoOverlayVisible(_vm?.IsIpDiscoveryInfoVisible == true);
        }
    }

    private async void SetExpandedOverlayVisible(bool visible)
    {
        var version = ++_expandedOverlayVersion;
        try
        {
            if (visible)
            {
                ExpandedOverlay.IsVisible = true;
                ExpandedOverlay.Opacity = 0;
                await Task.Delay(16);
                if (version != _expandedOverlayVersion)
                    return;
                ExpandedOverlay.Opacity = 1;
            }
            else
            {
                ExpandedOverlay.Opacity = 0;
                await Task.Delay(190);
                if (version == _expandedOverlayVersion)
                    ExpandedOverlay.IsVisible = false;
            }
        }
        catch { }
    }

    private async void SetInfoOverlayVisible(bool visible)
    {
        var version = ++_infoOverlayVersion;
        try
        {
            if (visible)
            {
                IpDiscoveryInfoOverlay.IsVisible = true;
                IpDiscoveryInfoOverlay.Opacity = 0;
                await Task.Delay(16);
                if (version != _infoOverlayVersion)
                    return;
                IpDiscoveryInfoOverlay.Opacity = 1;
            }
            else
            {
                IpDiscoveryInfoOverlay.Opacity = 0;
                await Task.Delay(210);
                if (version == _infoOverlayVersion)
                    IpDiscoveryInfoOverlay.IsVisible = false;
            }
        }
        catch { }
    }

    private void CameraCard_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        try
        {
            // Diğer butonlara (Kaldır, Fotoğraf, Kayıt, Link) tıklandığında kart tıklamasını engelle
            if (e.Source is Button)
                return;

            CameraViewModel? cam = null;
            if (sender is Border b)
            {
                cam = b.DataContext as CameraViewModel;
            }
            if (cam == null && e.Source is Control c)
            {
                cam = c.DataContext as CameraViewModel;
            }

            if (cam != null)
            {
                // Kartın kendisine tıklandığında tam ekran aç
                OpenFullscreenWindow(cam);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"CameraCard_PointerPressed error: {ex.Message}");
        }
    }

    private async void RemoveCamera_Click(object sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button button || button.DataContext is not CameraViewModel cam)
            return;

        try
        {
            var loc = LocalizationService.Instance;
            var dialog = new ConfirmDialog(
                loc.Get("Confirm_Remove_Title"),
                loc.Format("Confirm_Remove_Message", cam.Ip));
            var confirmed = await dialog.ShowDialog<bool?>(this);
            if (confirmed == true)
                _vm?.RemoveCamera(cam);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"RemoveCamera_Click error: {ex.Message}");
        }
    }

    private void SnapshotCamera_Click(object sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button button && button.DataContext is CameraViewModel cam)
        {
            cam.Snapshot();
        }
    }

    private void RecordCamera_Click(object sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button button && button.DataContext is CameraViewModel cam)
        {
            if (cam.IsRecording)
                cam.StopRecording();
            else
                cam.StartRecording();
        }
    }

    private void CaptureLink_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control control && control.DataContext is CameraViewModel cam)
        {
            cam.OpenCaptureFolder();
        }
        else if (e.Source is Control source && source.DataContext is CameraViewModel sourceCam)
        {
            sourceCam.OpenCaptureFolder();
        }
    }

    private void CloseExpanded_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm?.CloseExpanded();
    }

    private void LanguageButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            LanguagePopup.IsOpen = !LanguagePopup.IsOpen;
        }
        catch { }
    }

    private void LanguageItem_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        e.Handled = true;
        try
        {
            if (sender is Button button && button.DataContext is LanguageItemViewModel item)
            {
                _vm?.SelectLanguage(item.Language);
                LanguagePopup.IsOpen = false;
            }
        }
        catch { }
    }

    private void LanguagePopup_Opened(object? sender, EventArgs e)
    {
        try { LanguageMenuPanel.Opacity = 1; } catch { }
    }

    private void LanguagePopup_Closed(object? sender, EventArgs e)
    {
        try { LanguageMenuPanel.Opacity = 0; } catch { }
    }
}
