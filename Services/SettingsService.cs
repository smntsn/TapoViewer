using System;
using System.IO;
using System.Text.Json;

namespace TapoViewer.Services;

public class AppSettings
{
    public string Username { get; set; } = "administrator";
    public string Password { get; set; } = string.Empty;
    public string SelectedSubnet { get; set; } = string.Empty;
    public List<string> LastDiscoveredIps { get; set; } = new();

    // Yüzen video penceresinin son konumu/boyutu ve sabitleme durumu
    public double? FloatingX { get; set; }
    public double? FloatingY { get; set; }
    public double FloatingWidth { get; set; } = 480;
    public double FloatingHeight { get; set; } = 270;
    public bool FloatingPinned { get; set; } = true;

    // Gece/Gündüz teması: "Dark" veya "Light"
    public string Theme { get; set; } = "Dark";

    // Arayüz dili kodu (en, zh, hi, es, fr, ar, bn, pt, ru, ur, tr).
    // Boş bırakılırsa sistem dili kullanılır.
    public string Language { get; set; } = string.Empty;
}

public sealed class SettingsService : IDisposable
{
    private readonly string _settingsPath;
    private readonly AppSettings _settings;
    private bool _disposed;
    private System.Threading.Timer? _saveTimer;
    private bool _dirty;

    public SettingsService()
    {
        var folder = Path.Combine(
            Environment.GetEnvironmentVariable("APPDATA") ??
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TapoViewer");
        Directory.CreateDirectory(folder);
        _settingsPath = Path.Combine(folder, "settings.json");

        _settings = Load();

        // Her 5 saniyede bir değişiklik varsa diske yaz (debounce)
        _saveTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                if (_dirty && !_disposed)
                {
                    Save();
                    _dirty = false;
                }
            }
            catch { }
        }, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    public string Username
    {
        get => _settings.Username;
        set
        {
            if (_settings.Username != value)
            {
                _settings.Username = value;
                MarkDirty();
            }
        }
    }

    public string Password
    {
        get => _settings.Password;
        set
        {
            if (_settings.Password != value)
            {
                _settings.Password = value;
                MarkDirty();
            }
        }
    }

    public string SelectedSubnet
    {
        get => _settings.SelectedSubnet ?? string.Empty;
        set
        {
            value ??= string.Empty;
            if (_settings.SelectedSubnet != value)
            {
                _settings.SelectedSubnet = value;
                MarkDirty();
            }
        }
    }

    public List<string> LastDiscoveredIps
    {
        get => _settings.LastDiscoveredIps ??= new List<string>();
        set
        {
            _settings.LastDiscoveredIps = value ?? new List<string>();
            MarkDirty();
        }
    }

    public double? FloatingX
    {
        get => _settings.FloatingX;
        set
        {
            if (_settings.FloatingX != value)
            {
                _settings.FloatingX = value;
                MarkDirty();
            }
        }
    }

    public double? FloatingY
    {
        get => _settings.FloatingY;
        set
        {
            if (_settings.FloatingY != value)
            {
                _settings.FloatingY = value;
                MarkDirty();
            }
        }
    }

    public double FloatingWidth
    {
        get => _settings.FloatingWidth;
        set
        {
            if (_settings.FloatingWidth != value)
            {
                _settings.FloatingWidth = value;
                MarkDirty();
            }
        }
    }

    public double FloatingHeight
    {
        get => _settings.FloatingHeight;
        set
        {
            if (_settings.FloatingHeight != value)
            {
                _settings.FloatingHeight = value;
                MarkDirty();
            }
        }
    }

    public bool FloatingPinned
    {
        get => _settings.FloatingPinned;
        set
        {
            if (_settings.FloatingPinned != value)
            {
                _settings.FloatingPinned = value;
                MarkDirty();
            }
        }
    }

    public string Theme
    {
        get => string.IsNullOrWhiteSpace(_settings.Theme) ? "Dark" : _settings.Theme;
        set
        {
            value = string.IsNullOrWhiteSpace(value) ? "Dark" : value;
            if (_settings.Theme != value)
            {
                _settings.Theme = value;
                MarkDirty();
            }
        }
    }

    public string Language
    {
        get => _settings.Language ?? string.Empty;
        set
        {
            value ??= string.Empty;
            if (_settings.Language != value)
            {
                _settings.Language = value;
                MarkDirty();
            }
        }
    }

    public void SaveNow()
    {
        try
        {
            Save();
            _dirty = false;
        }
        catch { }
    }

    private void MarkDirty()
    {
        _dirty = true;
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
                    Logger.Info($"Ayarlar yüklendi: {_settingsPath}");
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"Ayarlar okunamadı: {ex.Message}");
        }

        Logger.Info("Varsayılan ayarlar kullanılıyor");
        return new AppSettings();
    }

    private void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_settingsPath, json);
            Logger.Info($"Ayarlar kaydedildi: {_settingsPath}");
        }
        catch (Exception ex)
        {
            Logger.Error($"Ayarlar kaydedilemedi: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _saveTimer?.Dispose();
        try { SaveNow(); } catch { }
        GC.SuppressFinalize(this);
    }
}
