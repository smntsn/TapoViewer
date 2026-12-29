using System;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TapoViewer.Services;
using TapoViewer.ViewModels;

namespace TapoViewer;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Global exception yakalama (çökmeden önce log yazmak için)
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            Logger.Fatal("Unhandled exception", e.ExceptionObject as Exception);
        };

        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            Logger.Fatal("Unobserved task exception", e.Exception);
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";
            var settings = new SettingsService();
            LocalizationService.Instance.Initialize(settings.Language);
            Logger.Info($"Tapo Kamera İzleyici başlatılıyor, versiyon: {version}, dil: {LocalizationService.Instance.CurrentCode}");

            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel(settings),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
