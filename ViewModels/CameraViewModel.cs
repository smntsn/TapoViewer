using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using TapoViewer.Models;
using TapoViewer.Services;
using System.IO;

namespace TapoViewer.ViewModels;

public sealed class CameraViewModel : ViewModelBase, IDisposable
{
    private FFmpegService? _ffmpeg;
    private WriteableBitmap? _bitmap;
    private CancellationTokenSource? _scanCts;
    private RecordingService? _recordingService;
    private System.Threading.Timer? _recordTimer;
    private System.Threading.Timer? _blinkTimer;
    private DateTime _recordStartTime;
    private bool _disposed;

    public CameraViewModel(string ip, string username, string password)
    {
        Ip = ip;
        Username = username;
        Password = password;

        var encodedUser = Uri.EscapeDataString(username);
        var encodedPass = Uri.EscapeDataString(password);
        RtspUrl = $"rtsp://{encodedUser}:{encodedPass}@{ip}:554/stream1";

        // Varsayılan çözünürlük, Start() içinde ffprobe ile gerçek değer alınır.
        Width = 640;
        Height = 360;

        Logger.Info($"Kamera oluşturuldu: {Ip}, URL: {RtspUrl}");
        RefreshLocalizedTexts();
    }

    public string Ip { get; }
    public string Username { get; }
    public string Password { get; }
    public string RtspUrl { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    private bool _isRecording;
    public bool IsRecording
    {
        get => _isRecording;
        set => Set(ref _isRecording, value);
    }

    private bool _isRecordingBlink;
    public bool IsRecordingBlink
    {
        get => _isRecordingBlink;
        set => Set(ref _isRecordingBlink, value);
    }

    private string _recordingFile = string.Empty;
    public string RecordingFile
    {
        get => _recordingFile;
        set => Set(ref _recordingFile, value);
    }

    private string _recordingElapsed = "00:00:00";
    public string RecordingElapsed
    {
        get => _recordingElapsed;
        set => Set(ref _recordingElapsed, value);
    }

    private string _lastCapturePath = string.Empty;
    public string LastCapturePath
    {
        get => _lastCapturePath;
        set => Set(ref _lastCapturePath, value);
    }

    private bool _showCaptureLink;
    public bool ShowCaptureLink
    {
        get => _showCaptureLink;
        set => Set(ref _showCaptureLink, value);
    }

    private string _captureNotificationTitle = string.Empty;
    public string CaptureNotificationTitle
    {
        get => _captureNotificationTitle;
        set => Set(ref _captureNotificationTitle, value);
    }

    private System.Threading.Timer? _captureLinkTimer;

    private string _status = string.Empty;
    private string _statusKey = "Status_Idle";
    private object?[] _statusArgs = Array.Empty<object?>();
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    private CameraStatus _statusEnum = CameraStatus.Idle;
    public CameraStatus StatusEnum
    {
        get => _statusEnum;
        set
        {
            if (Set(ref _statusEnum, value))
                OnPropertyChanged(nameof(ConnectionStatusText));
        }
    }

    /// <summary>Kartta gösterilen sade durum metni: çevrimiçiyse "Çevrimiçi", değilse "Çevrimdışı" (seçili dile göre).</summary>
    public string ConnectionStatusText => LocalizationService.Instance.Get(
        StatusEnum == CameraStatus.Online ? "Status_Online" : "Status_Offline");

    private string _error = string.Empty;
    private string? _errorKey;
    private object?[] _errorArgs = Array.Empty<object?>();
    private string _rawError = string.Empty;
    public string Error
    {
        get => _error;
        set => Set(ref _error, value);
    }

    private string _captureTitleKey = string.Empty;

    private void SetStatus(string key, params object?[] args)
    {
        _statusKey = key;
        _statusArgs = args;
        Status = LocalizationService.Instance.Format(key, args);
    }

    private void SetError(string? key, params object?[] args)
    {
        _errorKey = key;
        _errorArgs = args;
        _rawError = string.Empty;
        Error = key == null ? string.Empty : LocalizationService.Instance.Format(key, args);
    }

    private void SetRawError(string raw)
    {
        _errorKey = null;
        _errorArgs = Array.Empty<object?>();
        _rawError = raw ?? string.Empty;
        Error = _rawError;
    }

    /// <summary>Dil değiştiğinde durum, hata ve kayıt bildirimi metinlerini seçili dile göre yeniler.</summary>
    public void RefreshLocalizedTexts()
    {
        var loc = LocalizationService.Instance;
        try
        {
            Status = loc.Format(_statusKey, _statusArgs);
            Error = _errorKey != null ? loc.Format(_errorKey, _errorArgs) : _rawError;
            OnPropertyChanged(nameof(ConnectionStatusText));
            if (!string.IsNullOrEmpty(_captureTitleKey))
                CaptureNotificationTitle = loc.Format(_captureTitleKey);
        }
        catch { }
    }

    private WriteableBitmap? _image;
    public WriteableBitmap? Image
    {
        get => _image;
        set => Set(ref _image, value);
    }

    public void Start()
    {
        try
        {
            SetStatus("Status_Connecting");
            StatusEnum = CameraStatus.Scanning;
            SetError(null);

            // ffprobe ile kamera gerçek çözünürlüğünü al (UI'ı donmamasın diye arka planda)
            _ = Task.Run(() =>
            {
                try
                {
                    Logger.Info($"{Ip}: ffprobe başlatılıyor...");
                    var probe = new FFprobeService().Probe(RtspUrl);
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            if (!_disposed)
                            {
                                if (probe.HasValue)
                                {
                                    Width = probe.Value.Width;
                                    Height = probe.Value.Height;
                                    Logger.Info($"{Ip}: ffprobe çözünürlük={Width}x{Height}");
                                }
                                else
                                {
                                    Logger.Warn($"{Ip}: ffprobe çözünürlük algılanamadı, varsayılan 640x360 kullanılacak");
                                }

                                // Eski ffmpeg'i temizle ve yeni çözünürlükte yeniden oluştur
                                _ffmpeg?.Dispose();
                                _ffmpeg = new FFmpegService(Width, Height);
                                _ffmpeg.FrameReceived += OnFrameReceived;
                                _ffmpeg.ErrorReceived += OnErrorReceived;
                                _ffmpeg.Exited += OnExited;

                                _scanCts?.Cancel();
                                _scanCts = new CancellationTokenSource();

                                Logger.Info($"{Ip}: ffmpeg başlatılıyor...");
                                _ffmpeg.Start(RtspUrl);

                                // 10 saniye içinde frame gelmezse scanning'i iptal et
                                _ = Task.Delay(10000, _scanCts.Token).ContinueWith(t2 =>
                                {
                                    try
                                    {
                                        if (t2.IsCanceled || _disposed)
                                            return;

                                        if (StatusEnum == CameraStatus.Scanning)
                                        {
                                            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                                            {
                                                try
                                                {
                                                    if (!_disposed && StatusEnum == CameraStatus.Scanning)
                                                    {
                                                        SetStatus("Status_Timeout");
                                                        StatusEnum = CameraStatus.Error;
                                                        SetError("Error_NoVideo10s");
                                                        Logger.Warn($"{Ip}: 10 saniye içinde video akışı gelmedi (zaman aşımı)");
                                                    }
                                                }
                                                catch { }
                                            });
                                        }
                                    }
                                    catch { }
                                }, _scanCts.Token);
                            }
                        }
                        catch { }
                    });
                }
                catch { }
            });
        }
        catch (Exception ex)
        {
            SetStatus("Status_Error");
            StatusEnum = CameraStatus.Error;
            SetRawError(ex.Message);
        }
    }

    public void Stop()
    {
        try
        {
            _ffmpeg?.Stop();
            Logger.Info($"{Ip}: ffmpeg durduruldu");
        }
        catch { }
        try
        {
            Image = null;
        }
        catch { }
        SetStatus("Status_Stopped");
        StatusEnum = CameraStatus.Offline;
    }

    private bool _snapshotInProgress;

    public void Snapshot()
    {
        // Aynı kamerada üst üste fotoğraf isteğini engelle
        if (_snapshotInProgress)
            return;

        _snapshotInProgress = true;
        _ = SnapshotAsync();
    }

    private async Task SnapshotAsync()
    {
        try
        {
            var folder = GetCaptureFolder();
            Directory.CreateDirectory(folder);

            var fileName = $"snapshot_{Ip.Replace('.', '_')}_{DateTime.Now:yyyyMMdd_HHmmss}.jpg";
            var outputPath = Path.Combine(folder, fileName);

            var args = new List<string>
            {
                "-hide_banner",
                "-loglevel", "error",
                "-fflags", "nobuffer",
                "-flags", "low_delay",
                "-rtsp_transport", "tcp",
                "-analyzeduration", "0",
                "-probesize", "32",
                "-i", RtspUrl,
                "-frames:v", "1",
                "-q:v", "2",
                "-y",
                outputPath
            };

            var startInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                UseShellExecute = false,
                RedirectStandardOutput = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var arg in args)
                startInfo.ArgumentList.Add(arg);

            using var p = Process.Start(startInfo);
            if (p == null)
            {
                Logger.Warn($"{Ip}: Anlık fotoğraf için ffmpeg başlatılamadı");
                return;
            }

            // Stderr'i asenkron oku: boru dolmasını ve UI'ın bloke olmasını engelle
            var stderrTask = p.StandardError.ReadToEndAsync();

            using var timeoutCts = new CancellationTokenSource(10000);
            try
            {
                await p.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                Logger.Warn($"{Ip}: Anlık fotoğraf zaman aşımına uğradı");
                return;
            }

            var stderr = await stderrTask;

            if (p.ExitCode == 0 && File.Exists(outputPath))
            {
                Logger.Info($"{Ip}: Anlık fotoğraf kaydedildi: {outputPath}");
                ShowCaptureLinkNotification(outputPath, "Capture_PhotoSaved");
            }
            else
            {
                Logger.Warn($"{Ip}: Anlık fotoğraf kaydedilemedi, ffmpeg çıkış kodu: {p.ExitCode}{(string.IsNullOrWhiteSpace(stderr) ? "" : $" - {stderr.Trim()}")}");
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"{Ip}: Anlık fotoğraf hatası - {ex.Message}");
        }
        finally
        {
            _snapshotInProgress = false;
        }
    }

    public void StartRecording()
    {
        if (IsRecording)
            return;

        try
        {
            var folder = GetCaptureFolder();
            Directory.CreateDirectory(folder);

            var fileName = $"record_{Ip.Replace('.', '_')}_{DateTime.Now:yyyyMMdd_HHmmss}.mp4";
            var outputPath = Path.Combine(folder, fileName);

            _recordingService = new RecordingService();
            _recordingService.Start(RtspUrl, outputPath);

            if (_recordingService.IsRecording)
            {
                IsRecording = true;
                RecordingFile = outputPath;
                _recordStartTime = DateTime.Now;
                RecordingElapsed = "00:00:00";

                _recordTimer = new System.Threading.Timer(_ =>
                {
                    try
                    {
                        // ffmpeg beklenmedik şekilde sonlandıysa kayıt durumunu kapat
                        if (_recordingService == null || !_recordingService.IsRecording)
                        {
                            Avalonia.Threading.Dispatcher.UIThread.Post(() => StopRecording());
                            return;
                        }

                        var elapsed = DateTime.Now - _recordStartTime;
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        {
                            RecordingElapsed = elapsed.ToString(@"hh\:mm\:ss");
                        });
                    }
                    catch { }
                }, null, TimeSpan.Zero, TimeSpan.FromSeconds(1));

                _blinkTimer = new System.Threading.Timer(_ =>
                {
                    try
                    {
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        {
                            IsRecordingBlink = !IsRecordingBlink;
                        });
                    }
                    catch { }
                }, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(500));

                Logger.Info($"{Ip}: Video kaydı başlatıldı: {outputPath}");
                ShowCaptureLinkNotification(outputPath, "Capture_RecordingStarted");
            }
            else
            {
                _recordingService.Dispose();
                _recordingService = null;
                Logger.Warn($"{Ip}: Video kaydı başlatılamadı");
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"{Ip}: Video kaydı başlatma hatası - {ex.Message}");
        }
    }

    public void StopRecording()
    {
        if (!IsRecording || _recordingService == null)
            return;

        try
        {
            _recordTimer?.Dispose();
            _recordTimer = null;
            _blinkTimer?.Dispose();
            _blinkTimer = null;

            _recordingService.Stop();
            var savedFile = RecordingFile;
            _recordingService.Dispose();
            _recordingService = null;

            IsRecording = false;
            IsRecordingBlink = false;
            RecordingFile = string.Empty;
            RecordingElapsed = "00:00:00";

            Logger.Info($"{Ip}: Video kaydı durduruldu: {savedFile}");
            ShowCaptureLinkNotification(savedFile, "Capture_RecordingSaved");
        }
        catch (Exception ex)
        {
            Logger.Error($"{Ip}: Video kaydı durdurma hatası - {ex.Message}");
        }
    }

    private void ShowCaptureLinkNotification(string filePath, string titleKey)
    {
        try
        {
            _captureTitleKey = titleKey;
            CaptureNotificationTitle = LocalizationService.Instance.Get(titleKey);
            LastCapturePath = filePath;
            ShowCaptureLink = true;

            _captureLinkTimer?.Dispose();
            _captureLinkTimer = new System.Threading.Timer(_ =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    ShowCaptureLink = false;
                    LastCapturePath = string.Empty;
                    CaptureNotificationTitle = string.Empty;
                    _captureTitleKey = string.Empty;
                });
            }, null, TimeSpan.FromSeconds(15), Timeout.InfiniteTimeSpan);

            Logger.Info($"{Ip}: Kayıt bildirimi gösterildi: {CaptureNotificationTitle} - {filePath}");
        }
        catch { }
    }

    /// <summary>
    /// Kayıt ve fotoğrafların kaydedileceği klasörü döndürür.
    /// Linux'ta MyPictures boş dönerse ~/Pictures, o da yoksa geçici klasör kullanılır.
    /// </summary>
    private static string GetCaptureFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(pictures))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(home))
                home = Environment.GetEnvironmentVariable("HOME") ?? string.Empty;

            pictures = !string.IsNullOrWhiteSpace(home)
                ? Path.Combine(home, "Pictures")
                : Path.GetTempPath();
        }

        return Path.Combine(pictures, "TapoViewer");
    }

    public void OpenCaptureFolder()
    {
        try
        {
            if (string.IsNullOrEmpty(LastCapturePath))
                return;

            var fullPath = Path.GetFullPath(LastCapturePath);
            var folder = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                Logger.Warn($"{Ip}: Kayıt klasörü bulunamadı: {folder}");
                return;
            }

            var fileExists = File.Exists(fullPath);

            if (OperatingSystem.IsWindows())
            {
                // Windows'ta dosyayı Gezgin'de seçili olarak göster
                var args = fileExists ? $"/select,\"{fullPath}\"" : $"\"{folder}\"";
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = args,
                    UseShellExecute = true
                });
            }
            else if (OperatingSystem.IsMacOS())
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "open",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                if (fileExists) psi.ArgumentList.Add("-R");
                psi.ArgumentList.Add(fileExists ? fullPath : folder);
                Process.Start(psi);
            }
            else
            {
                // Linux'ta varsayılan dosya yöneticisiyle klasörü aç
                var psi = new ProcessStartInfo
                {
                    FileName = "xdg-open",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add(folder);
                Process.Start(psi);
            }

            Logger.Info($"{Ip}: Kayıt klasörü açıldı: {folder}");
        }
        catch (Exception ex)
        {
            Logger.Error($"{Ip}: Klasör açma hatası - {ex.Message}");
        }
    }

    private void OnFrameReceived(byte[] bgraData)
    {
        try
        {
            _scanCts?.Cancel();

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (_disposed) return;

                    // Her karede yeni bir WriteableBitmap oluştur. Aynı örneği yeniden
                    // kullanmak Avalonia tarafından net değişiklik olarak algılanmayabilir,
                    // dolayısıyla tekrarlayan karelerde tekstür yenilenmez ve görüntü
                    // donmuş gibi görünür.
                    var newBitmap = new WriteableBitmap(
                        new Avalonia.PixelSize(Width, Height),
                        new Avalonia.Vector(96, 96),
                        PixelFormat.Bgra8888);

                    using var fb = newBitmap.Lock();
                    Marshal.Copy(bgraData, 0, fb.Address, bgraData.Length);

                    var previous = _bitmap;
                    _bitmap = newBitmap;
                    // Tek seferlik yeni referans ile ata; PropertyChanged tetikler,
                    // FullscreenCameraWindow'da Source güncellenir.
                    Image = _bitmap;

                    previous?.Dispose();

                    var isFirstFrame = StatusEnum != CameraStatus.Online;
                    SetStatus("Status_Online");
                    StatusEnum = CameraStatus.Online;
                    SetError(null);

                    if (isFirstFrame)
                        Logger.Info($"{Ip}: İlk video kare alındı, kamera çevrimiçi");
                }
                catch { }
            });
        }
        catch { }
    }

    private void OnErrorReceived(string error)
    {
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (!_disposed)
                    {
                        SetStatus("Status_Error");
                        StatusEnum = CameraStatus.Error;
                        SetRawError(error);
                        Logger.Error($"{Ip}: FFmpeg hata - {error}");
                    }
                }
                catch { }
            });
        }
        catch { }
    }

    private void OnExited()
    {
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (_disposed) return;

                    _scanCts?.Cancel();

                    if (StatusEnum == CameraStatus.Scanning)
                    {
                        SetStatus("Status_ConnectionFailed");
                        StatusEnum = CameraStatus.Error;
                        SetError("Error_RtspFailed");
                        Logger.Error($"{Ip}: RTSP bağlantı başarısız (scanning aşamasında)");
                    }
                    else if (StatusEnum == CameraStatus.Online)
                    {
                        SetStatus("Status_ConnectionLost");
                        StatusEnum = CameraStatus.Offline;
                        SetError("Error_StreamStopped");
                        Logger.Warn($"{Ip}: Video akışı kesildi (bağlantı koptu)");
                    }
                }
                catch { }
            });
        }
        catch { }
    }

    public void Dispose()
    {
        try
        {
            Logger.Info($"{Ip}: Kamera dispose ediliyor...");
            _disposed = true;

            // Kayıt devam ediyorsa durdur
            if (IsRecording)
                StopRecording();

            _recordTimer?.Dispose();
            _blinkTimer?.Dispose();
            _captureLinkTimer?.Dispose();
            _recordingService?.Dispose();
            _scanCts?.Cancel();
            _scanCts?.Dispose();
            _ffmpeg?.Dispose();
            _bitmap?.Dispose();
        }
        catch { }
        finally
        {
            GC.SuppressFinalize(this);
        }
    }
}
