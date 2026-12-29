using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using TapoViewer.Services;

namespace TapoViewer;

/// <summary>
/// Basit onay penceresi. ShowDialog&lt;bool?&gt; ile çağrılır; onaylanırsa true döner.
/// </summary>
public sealed class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message)
    {
        Title = title;
        try
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://TapoViewer/Assets/app-icon.png")));
        }
        catch { }
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Pencere arka planı ve metin rengi aktif temaya göre ayarlanır
        var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var surfaceBrush = new SolidColorBrush(Color.Parse(isDark ? "#182233" : "#FFFFFF"));
        var textBrush = new SolidColorBrush(Color.Parse(isDark ? "#F0F6FC" : "#1F2328"));
        Background = surfaceBrush;
        Foreground = textBrush;
        FlowDirection = LocalizationService.Instance.FlowDirection;

        var messageText = new TextBlock
        {
            Text = message,
            Foreground = textBrush,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 16)
        };

        var cancelButton = new Button
        {
            Content = LocalizationService.Instance.Get("Confirm_Cancel"),
            MinWidth = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancelButton.Classes.Add("btn");

        var confirmButton = new Button
        {
            Content = LocalizationService.Instance.Get("Remove"),
            MinWidth = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        confirmButton.Classes.Add("btn");
        confirmButton.Classes.Add("danger");

        cancelButton.Click += (_, _) => Close(false);
        confirmButton.Click += (_, _) => Close(true);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(confirmButton);

        var panel = new StackPanel
        {
            Margin = new Thickness(20)
        };
        panel.Children.Add(messageText);
        panel.Children.Add(buttons);

        Content = panel;

        // Yumuşak açılış animasyonu
        Opacity = 0;
        Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(160)
            }
        };
        Opened += (_, _) => Opacity = 1;
    }
}
