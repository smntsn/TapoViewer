using System;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Styling;
using TapoViewer.Models;
using TapoViewer.Services;

namespace TapoViewer.ViewModels;

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private static readonly string AppVersion =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";

    private readonly List<CameraViewModel> _cameras = new();
    private readonly SettingsService _settings;
    private bool _disposed;

    public MainViewModel(SettingsService? settings = null)
    {
        _settings = settings ?? new SettingsService();

        foreach (var language in LocalizationService.Instance.Languages)
        {
            LanguageItems.Add(new LanguageItemViewModel(language)
            {
                IsSelected = language.Code == LocalizationService.Instance.CurrentCode
            });
        }
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

        _username = _settings.Username;
        _password = _settings.Password;
        _selectedSubnet = _settings.SelectedSubnet;
        _isDarkTheme = !string.Equals(_settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);
        ApplyTheme();

        ClearCommand = new RelayCommand(ClearCameras, () => Cameras.Count > 0);
        TogglePasswordCommand = new RelayCommand(() => ShowPassword = !ShowPassword);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        IpDiscoveryCommand = new RelayCommand(IpDiscoveryScanAsync, () => !IsIpDiscoveryScanning);
        CancelIpDiscoveryCommand = new RelayCommand(CancelIpDiscovery, () => IsIpDiscoveryScanning);
        CloseIpDiscoveryInfoCommand = new RelayCommand(CloseIpDiscoveryInfo, () => !IsIpDiscoveryScanning);

        // Mevcut ağ arayüzlerinden subnetleri yükle
        RefreshAvailableSubnets();

        // Son taramadaki kameraları otomatik başlat
        LoadLastDiscoveredCameras();

        Logger.Info("MainViewModel oluşturuldu");
    }

    public void RefreshAvailableSubnets()
    {
        try
        {
            var discoveryService = new Services.NetworkDiscoveryService();
            var subnets = discoveryService.GetLocalSubnets();
            discoveryService.Dispose();

            AvailableSubnets.Clear();
            foreach (var subnet in subnets)
                AvailableSubnets.Add(subnet);

            if (AvailableSubnets.Count > 0)
            {
                // Kaydedilen alt ağ hâlâ mevcutsa onu seç, değilse ilk alt ağı seç
                if (!string.IsNullOrEmpty(_selectedSubnet) && AvailableSubnets.Contains(_selectedSubnet))
                    SelectedSubnet = _selectedSubnet;
                else
                    SelectedSubnet = AvailableSubnets[0];
            }

            Logger.Info($"Ağ arayüzleri tespit edildi: {AvailableSubnets.Count} subnet, seçili: {SelectedSubnet}");
        }
        catch (Exception ex)
        {
            Logger.Warn($"Alt ağ tespiti hatası: {ex.Message}");
        }
    }

    private void LoadLastDiscoveredCameras()
    {
        try
        {
            var savedIps = _settings.LastDiscoveredIps;
            if (savedIps.Count == 0)
                return;

            foreach (var ip in savedIps.Distinct())
            {
                if (string.IsNullOrWhiteSpace(ip))
                    continue;
                if (_cameras.Any(c => c.Ip == ip))
                    continue;

                var cam = new CameraViewModel(ip, Username, Password);
                _cameras.Add(cam);
                Cameras.Add(cam);
                cam.Start();
            }

            UpdateWindowSize();
            Logger.Info($"Son taramadaki {_cameras.Count} kamera otomatik başlatıldı");
        }
        catch (Exception ex)
        {
            Logger.Warn($"Son kameralar yüklenemedi: {ex.Message}");
        }
    }

    public string Username
    {
        get => _username;
        set
        {
            if (Set(ref _username, value))
                _settings.Username = value;
        }
    }
    private string _username;

    public string Password
    {
        get => _password;
        set
        {
            if (Set(ref _password, value))
                _settings.Password = value;
        }
    }
    private string _password;

    private bool _isDarkTheme;
    public bool IsDarkTheme
    {
        get => _isDarkTheme;
        set
        {
            if (Set(ref _isDarkTheme, value))
            {
                OnPropertyChanged(nameof(ThemeButtonText));
                ApplyTheme();
                // Tema anahtarı IsChecked'e iki yönlü bağlı; fare, klavye veya
                // erişilebilirlik araçlarıyla değişse bile tema anında kaydedilir.
                _settings.Theme = value ? "Dark" : "Light";
                _settings.SaveNow();
                Logger.Info($"Tema değiştirildi: {(value ? "Gece" : "Gündüz")}");
            }
        }
    }

    public string ThemeButtonText => LocalizationService.Instance.Get(IsDarkTheme ? "Theme_Day" : "Theme_Night");

    public string WindowTitle => LocalizationService.Instance.Format("Window_Title", AppVersion);

    public ObservableCollection<LanguageItemViewModel> LanguageItems { get; } = new();

    public string CurrentLanguageName => LocalizationService.Instance.Current.NativeName;

    public Avalonia.Media.Imaging.Bitmap? CurrentLanguageFlag => LocalizationService.Instance.Current.Flag;

    /// <summary>Dil menüsünden seçilen dili anında uygular ve ayarlara kaydeder.</summary>
    public void SelectLanguage(LanguageInfo language)
    {
        if (language == null)
            return;

        try
        {
            var changed = LocalizationService.Instance.SetLanguage(language.Code);
            _settings.Language = language.Code;
            _settings.SaveNow();
            if (!changed)
                UpdateLanguageSelection();
            Logger.Info($"Dil değiştirildi: {language.Code}");
        }
        catch (Exception ex)
        {
            Logger.Warn($"Dil değiştirilemedi: {ex.Message}");
        }
    }

    private void UpdateLanguageSelection()
    {
        var current = LocalizationService.Instance.CurrentCode;
        foreach (var item in LanguageItems)
            item.IsSelected = string.Equals(item.Code, current, StringComparison.OrdinalIgnoreCase);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        try
        {
            UpdateLanguageSelection();
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(ThemeButtonText));
            OnPropertyChanged(nameof(PasswordButtonText));
            OnPropertyChanged(nameof(CurrentLanguageName));
            OnPropertyChanged(nameof(CurrentLanguageFlag));

            foreach (var cam in _cameras)
                cam.RefreshLocalizedTexts();

            RefreshIpDiscoveryTexts();
        }
        catch (Exception ex)
        {
            Logger.Warn($"Dil değişikliği uygulanamadı: {ex.Message}");
        }
    }

    public void ApplyTheme()
    {
        try
        {
            if (Application.Current != null)
                Application.Current.RequestedThemeVariant = _isDarkTheme ? ThemeVariant.Dark : ThemeVariant.Light;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Tema uygulanamadı: {ex.Message}");
        }
    }

    private void ToggleTheme()
    {
        IsDarkTheme = !IsDarkTheme;
    }

    public bool ShowPassword
    {
        get => _showPassword;
        set
        {
            if (Set(ref _showPassword, value))
                OnPropertyChanged(nameof(PasswordButtonText));
        }
    }
    private bool _showPassword;

    public string PasswordButtonText => LocalizationService.Instance.Get(ShowPassword ? "HidePassword" : "ShowPassword");

    private double _zoomLevel = 1.0;
    public double ZoomLevel
    {
        get => _zoomLevel;
        set
        {
            value = Math.Clamp(value, 0.8, 2.0);
            if (Set(ref _zoomLevel, value))
            {
                OnPropertyChanged(nameof(CardWidth));
                OnPropertyChanged(nameof(CardHeight));
            }
        }
    }

    public double CardWidth => 340 * ZoomLevel;
    public double CardHeight => 280 * ZoomLevel;

    private double _windowWidth = 1200;
    public double WindowWidth
    {
        get => _windowWidth;
        set => Set(ref _windowWidth, value);
    }

    private double _windowHeight = 800;
    public double WindowHeight
    {
        get => _windowHeight;
        set => Set(ref _windowHeight, value);
    }

    public ObservableCollection<CameraViewModel> Cameras { get; } = new();

    public ICommand ClearCommand { get; }
    public ICommand TogglePasswordCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand IpDiscoveryCommand { get; }
    public ICommand CancelIpDiscoveryCommand { get; }
    public ICommand CloseIpDiscoveryInfoCommand { get; }

    // IP keşfi özellikleri
    public ObservableCollection<string> DiscoveredIps { get; } = new();
    public List<string> AvailableSubnets { get; } = new();
    public string? SelectedSubnet
    {
        get => _selectedSubnet;
        set
        {
            if (Set(ref _selectedSubnet, value) && !string.IsNullOrWhiteSpace(value))
                _settings.SelectedSubnet = value;
        }
    }
    private string? _selectedSubnet;

    public bool IsIpDiscoveryScanning
    {
        get => _isIpDiscoveryScanning;
        set => Set(ref _isIpDiscoveryScanning, value);
    }
    private bool _isIpDiscoveryScanning;

    public string IpDiscoveryStatus
    {
        get => _ipDiscoveryStatus;
        set => Set(ref _ipDiscoveryStatus, value);
    }
    private string _ipDiscoveryStatus = string.Empty;

    public double IpDiscoveryProgress
    {
        get => _ipDiscoveryProgress;
        set => Set(ref _ipDiscoveryProgress, value);
    }
    private double _ipDiscoveryProgress;

    public string IpDiscoverySummary
    {
        get => _ipDiscoverySummary;
        set => Set(ref _ipDiscoverySummary, value);
    }
    private string _ipDiscoverySummary = string.Empty;

    private string? _ipStatusKey;
    private object?[] _ipStatusArgs = Array.Empty<object?>();
    private string? _ipSummaryKey;
    private object?[] _ipSummaryArgs = Array.Empty<object?>();
    private string? _ipSummaryRaw;

    private void SetIpStatus(string key, params object?[] args)
    {
        _ipStatusKey = key;
        _ipStatusArgs = args;
        IpDiscoveryStatus = LocalizationService.Instance.Format(key, args);
    }

    private void SetIpSummary(string key, params object?[] args)
    {
        _ipSummaryKey = key;
        _ipSummaryArgs = args;
        _ipSummaryRaw = null;
        IpDiscoverySummary = LocalizationService.Instance.Format(key, args);
    }

    private void SetIpSummaryRaw(string message)
    {
        _ipSummaryKey = null;
        _ipSummaryArgs = Array.Empty<object?>();
        _ipSummaryRaw = message;
        IpDiscoverySummary = message;
    }

    private void RefreshIpDiscoveryTexts()
    {
        try
        {
            var loc = LocalizationService.Instance;
            if (_ipStatusKey != null)
                IpDiscoveryStatus = loc.Format(_ipStatusKey, _ipStatusArgs);
            if (_ipSummaryKey != null)
                IpDiscoverySummary = loc.Format(_ipSummaryKey, _ipSummaryArgs);
            else if (_ipSummaryRaw != null)
                IpDiscoverySummary = _ipSummaryRaw;
        }
        catch { }
    }

    public bool IsIpDiscoveryInfoVisible
    {
        get => _isIpDiscoveryInfoVisible;
        set => Set(ref _isIpDiscoveryInfoVisible, value);
    }
    private bool _isIpDiscoveryInfoVisible;

    private CancellationTokenSource? _ipDiscoveryCts;

    private CameraViewModel? _selectedCamera;
    public CameraViewModel? SelectedCamera
    {
        get => _selectedCamera;
        set => Set(ref _selectedCamera, value);
    }

    public void SelectCamera(CameraViewModel camera)
    {
        SelectedCamera = camera;
    }

    public void CloseExpanded()
    {
        SelectedCamera = null;
    }

    private async Task IpDiscoveryScanAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedSubnet))
        {
            SetIpStatus("Scan_Status_NoSubnet");
            IsIpDiscoveryInfoVisible = true;
            SetIpSummary("Scan_Summary_NoSubnet");
            return;
        }

        if (IsIpDiscoveryScanning)
            return;

        var subnet = SelectedSubnet;
        var cts = new CancellationTokenSource();
        _ipDiscoveryCts = cts;

        IsIpDiscoveryScanning = true;
        IsIpDiscoveryInfoVisible = true;
        DiscoveredIps.Clear();
        IpDiscoveryProgress = 0;
        SetIpStatus("Scan_Status_Starting");
        SetIpSummary("Scan_Summary_Subnet", subnet);
        Logger.Info($"IP keşfi başlatıldı: {subnet}");

        var discoveryService = new Services.NetworkDiscoveryService();

        discoveryService.CameraFound += (ip) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (!DiscoveredIps.Contains(ip))
                    DiscoveredIps.Add(ip);
                SetIpSummary("Scan_FoundWithIp", DiscoveredIps.Count, ip);
            });
        };
        discoveryService.ProgressChanged += (pct) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                IpDiscoveryProgress = pct;
                SetIpStatus("Scan_Status_Scanning", (int)Math.Round(pct));
            });
        };
        discoveryService.ErrorOccurred += (err) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                SetIpSummaryRaw(err);
                Logger.Warn($"IP keşfi uyarısı: {err}");
            });
        };

        try
        {
            // Taramayı UI thread'ini bloke etmemek için arka plan görevinde çalıştır
            var found = await Task.Run(() =>
                discoveryService.ScanSubnetAsync(subnet, maxConcurrentTasks: 100, cancellationToken: cts.Token));

            var addedCount = 0;
            foreach (var ip in found)
            {
                // Kamera listesine otomatik ekle
                if (_cameras.Any(c => c.Ip == ip))
                    continue;

                var cam = new CameraViewModel(ip, Username, Password);
                _cameras.Add(cam);
                Cameras.Add(cam);
                cam.Start();
                addedCount++;
            }

            // Son tarama sonucunu kalıcı olarak kaydet (başlangıçta otomatik açılsın)
            _settings.LastDiscoveredIps = found.ToList();

            IpDiscoveryProgress = 100;
            if (found.Count == 0)
                SetIpStatus("Scan_Status_NotFound");
            else
                SetIpStatus("Scan_Status_Found", found.Count);

            if (addedCount > 0)
                SetIpSummary("Scan_Summary_Added", found.Count, addedCount);
            else
                SetIpSummary("Scan_Summary_AllListed", found.Count);
            Logger.Info($"IP keşfi tamamlandı: {found.Count} kamera bulundu, {addedCount} eklendi, {subnet}");
        }
        catch (OperationCanceledException)
        {
            SetIpStatus("Scan_Status_Cancelled");
            SetIpSummary("Scan_Summary_Cancelled", DiscoveredIps.Count);
            Logger.Info("IP keşfi iptal edildi.");
        }
        catch (Exception ex)
        {
            SetIpStatus("Scan_Status_Error");
            SetIpSummaryRaw(ex.Message);
            Logger.Error($"IP keşfi hatası: {ex.Message}");
        }
        finally
        {
            IsIpDiscoveryScanning = false;
            if (ReferenceEquals(_ipDiscoveryCts, cts))
                _ipDiscoveryCts = null;
            cts.Dispose();
            discoveryService.Dispose();
            UpdateWindowSize();
        }
    }

    private void CancelIpDiscovery()
    {
        try
        {
            if (_ipDiscoveryCts != null && !_ipDiscoveryCts.IsCancellationRequested)
            {
                SetIpStatus("Scan_Status_Cancelling");
                _ipDiscoveryCts.Cancel();
            }
        }
        catch (ObjectDisposedException)
        {
            // Tarama zaten bitmiş olabilir
        }
        catch (Exception ex)
        {
            Logger.Warn($"IP keşfi iptal hatası: {ex.Message}");
        }
    }

    private void CloseIpDiscoveryInfo()
    {
        if (!IsIpDiscoveryScanning)
            IsIpDiscoveryInfoVisible = false;
    }

    private void ClearCameras()
    {
        foreach (var cam in _cameras)
            cam.Dispose();

        _cameras.Clear();
        Cameras.Clear();
        Logger.Info("Tüm kameralar temizlendi");
    }

    public FloatingWindowState GetFloatingWindowState()
    {
        return new FloatingWindowState(
            _settings.FloatingX,
            _settings.FloatingY,
            _settings.FloatingWidth > 0 ? _settings.FloatingWidth : 480,
            _settings.FloatingHeight > 0 ? _settings.FloatingHeight : 270,
            _settings.FloatingPinned);
    }

    public void SaveFloatingWindowState(FloatingWindowState state, bool saveImmediately)
    {
        try
        {
            _settings.FloatingX = state.X;
            _settings.FloatingY = state.Y;
            _settings.FloatingWidth = state.Width;
            _settings.FloatingHeight = state.Height;
            _settings.FloatingPinned = state.IsPinned;
            if (saveImmediately)
                _settings.SaveNow();
        }
        catch (Exception ex)
        {
            Logger.Warn($"Yüzen pencere ayarları kaydedilemedi: {ex.Message}");
        }
    }

    public void RemoveCamera(CameraViewModel camera)
    {
        camera.Dispose();
        _cameras.Remove(camera);
        Cameras.Remove(camera);
        // Kaldırılan kamera sonraki açılışta geri gelmesin
        _settings.LastDiscoveredIps = _cameras.Select(c => c.Ip).ToList();
        Logger.Info($"Kamera kaldırıldı: {camera.Ip}, kalan: {Cameras.Count}");

        UpdateWindowSize();
    }

    private void UpdateWindowSize()
    {
        var cardCount = Cameras.Count;
        if (cardCount == 0)
        {
            WindowWidth = 1200;
            WindowHeight = 800;
            return;
        }

        var cardsPerRow = Math.Min(3, cardCount);
        var rows = Math.Ceiling((double)cardCount / cardsPerRow);

        // Pencere boyutu kamera sayısına göre belirlenir; yakınlaştırma seviyesinden bağımsızdır.
        WindowWidth = cardsPerRow * 340 + 120;
        WindowHeight = rows * 280 + 220;
    }

    public void Dispose()
    {
        _disposed = true;
        LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
        try { _ipDiscoveryCts?.Cancel(); } catch { }
        ClearCameras();
        _settings.SaveNow();
        _settings.Dispose();
        GC.SuppressFinalize(this);
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Func<Task>? _executeAsync;
    private readonly Action? _executeSync;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _executeSync = execute;
        _canExecute = canExecute;
    }

    public RelayCommand(Func<Task> executeAsync, Func<bool>? canExecute = null)
    {
        _executeAsync = executeAsync;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public async void Execute(object? parameter)
    {
        if (_executeAsync != null)
        {
            await _executeAsync();
        }
        else
        {
            _executeSync?.Invoke();
        }
    }

    public event EventHandler? CanExecuteChanged;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
