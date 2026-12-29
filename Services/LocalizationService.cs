using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace TapoViewer.Services;

/// <summary>Desteklenen bir arayüz dili (adı, bayrağı, yazım yönü).</summary>
public sealed class LanguageInfo
{
    private Bitmap? _flag;
    private bool _flagLoaded;

    public LanguageInfo(string code, string nativeName, string englishName, string flagFile, bool isRightToLeft = false)
    {
        Code = code;
        NativeName = nativeName;
        EnglishName = englishName;
        FlagFile = flagFile;
        IsRightToLeft = isRightToLeft;
    }

    public string Code { get; }
    public string NativeName { get; }
    public string EnglishName { get; }
    public string FlagFile { get; }
    public bool IsRightToLeft { get; }

    /// <summary>Menüde gösterilecek bayrak görseli (Assets/Flags altından yüklenir).</summary>
    public Bitmap? Flag
    {
        get
        {
            if (!_flagLoaded)
            {
                _flagLoaded = true;
                try
                {
                    using var stream = AssetLoader.Open(new Uri($"avares://TapoViewer/Assets/Flags/{FlagFile}"));
                    _flag = new Bitmap(stream);
                }
                catch
                {
                    _flag = null;
                }
            }
            return _flag;
        }
    }
}

/// <summary>
/// Uygulama arayüzü çeviri servisi. Metinler Localization/{kod}.json gömülü kaynaklarından yüklenir;
/// XAML tarafında {DynamicResource L_Anahtar} ile canlı olarak güncellenir.
/// </summary>
public sealed class LocalizationService
{
    public static LocalizationService Instance { get; } = new();

    private readonly Dictionary<string, LanguageInfo> _byCode = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, string>> _strings = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _allKeys = new();
    private bool _initialized;

    public IReadOnlyList<LanguageInfo> Languages { get; }
    public event EventHandler? LanguageChanged;
    public LanguageInfo Current { get; private set; }
    public string CurrentCode => Current.Code;
    public bool IsRightToLeft => Current.IsRightToLeft;
    public FlowDirection FlowDirection => Current.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    public CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

    private LocalizationService()
    {
        // Dünyada en çok konuşulan 10 dil + kullanıcının isteğiyle Türkçe.
        var list = new List<LanguageInfo>
        {
            new("en", "English", "English", "gb.png"),
            new("zh", "中文", "Chinese", "cn.png"),
            new("hi", "हिन्दी", "Hindi", "in.png"),
            new("es", "Español", "Spanish", "es.png"),
            new("fr", "Français", "French", "fr.png"),
            new("ar", "العربية", "Arabic", "sa.png", isRightToLeft: true),
            new("bn", "বাংলা", "Bengali", "bd.png"),
            new("pt", "Português", "Portuguese", "pt.png"),
            new("ru", "Русский", "Russian", "ru.png"),
            new("ur", "اردو", "Urdu", "pk.png", isRightToLeft: true),
            new("tr", "Türkçe", "Turkish", "tr.png"),
        };

        Languages = list;
        foreach (var lang in list)
            _byCode[lang.Code] = lang;
        Current = list[0];
    }

    /// <summary>
    /// Servisi başlatır. Kayıtlı dil kodu boşsa veya desteklenmiyorsa sistem dili kullanılır.
    /// </summary>
    public void Initialize(string? savedCode)
    {
        if (!_initialized)
        {
            foreach (var lang in Languages)
            {
                var dict = LoadStrings(lang.Code);
                _strings[lang.Code] = dict;
                _allKeys.UnionWith(dict.Keys);
            }
            _initialized = true;
        }

        var code = ResolveCode(savedCode);
        Apply(code, raiseEvent: false);
    }

    /// <summary>Dili canlı olarak değiştirir. Değişiklik olduysa true döner.</summary>
    public bool SetLanguage(string code)
    {
        if (!_byCode.TryGetValue(code, out var info))
            return false;
        if (string.Equals(Current.Code, info.Code, StringComparison.OrdinalIgnoreCase))
            return false;

        Apply(info.Code, raiseEvent: true);
        return true;
    }

    private string ResolveCode(string? savedCode)
    {
        if (!string.IsNullOrWhiteSpace(savedCode) && _byCode.TryGetValue(savedCode.Trim(), out var saved))
            return saved.Code;
        return DetectSystemLanguage();
    }

    private string DetectSystemLanguage()
    {
        try
        {
            var culture = CultureInfo.CurrentUICulture;
            if (culture == null || culture.Equals(CultureInfo.InvariantCulture))
                return "en";

            var twoLetter = culture.TwoLetterISOLanguageName;
            if (!string.IsNullOrEmpty(twoLetter) && _byCode.TryGetValue(twoLetter, out var match))
                return match.Code;
        }
        catch { }
        return "en";
    }

    private void Apply(string code, bool raiseEvent)
    {
        var info = _byCode.TryGetValue(code, out var found) ? found : _byCode["en"];
        Current = info;

        try { Culture = CultureInfo.GetCultureInfo(info.Code); }
        catch { Culture = CultureInfo.InvariantCulture; }

        try
        {
            if (Application.Current?.Resources is { } resources)
            {
                foreach (var key in _allKeys)
                    resources["L_" + key] = GetForCode(info.Code, key);
            }
        }
        catch { }

        if (raiseEvent)
            LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string this[string key] => GetForCode(Current.Code, key);

    public string Get(string key) => GetForCode(Current.Code, key);

    public string Format(string key, params object?[] args) => string.Format(Culture, Get(key), args);

    public string GetForCode(string code, string key)
    {
        if (_strings.TryGetValue(code, out var dict) && dict.TryGetValue(key, out var value) && value != null)
            return value;
        if (_strings.TryGetValue("en", out var en) && en.TryGetValue(key, out var enValue) && enValue != null)
            return enValue;
        if (_strings.TryGetValue("tr", out var tr) && tr.TryGetValue(key, out var trValue) && trValue != null)
            return trValue;
        return key;
    }

    private static Dictionary<string, string> LoadStrings(string code)
    {
        try
        {
            var assembly = typeof(LocalizationService).Assembly;
            using var stream = assembly.GetManifestResourceStream($"TapoViewer.Localization.{code}.json");
            if (stream != null)
            {
                var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                if (dict != null)
                    return dict;
            }
        }
        catch { }
        return new Dictionary<string, string>();
    }
}
