using Avalonia.Media.Imaging;
using TapoViewer.Services;

namespace TapoViewer.ViewModels;

/// <summary>Dil menüsündeki tek bir satır: bayrak, yerel dil adı ve seçili işareti.</summary>
public sealed class LanguageItemViewModel : ViewModelBase
{
    public LanguageItemViewModel(LanguageInfo language)
    {
        Language = language;
    }

    public LanguageInfo Language { get; }
    public string Code => Language.Code;
    public string NativeName => Language.NativeName;
    public string EnglishName => Language.EnglishName;
    public Bitmap? Flag => Language.Flag;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
