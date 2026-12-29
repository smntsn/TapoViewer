using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace TapoViewer.Controls;

/// <summary>
/// Kamera kartı gibi dar alanlardaki buton çubukları için uyarlanabilir panel.
/// Her butonun doğal genişliği (simge + yazı uzunluğu) ölçülür:
///  - Tüm butonlar tek satıra sığıyorsa, içerik uzunluklarıyla orantılı olarak kart genişliğine yayılır.
///  - Sığmıyorsa, en az satır sayısıyla ve satır genişlikleri dengeli olacak şekilde alt satırlara bölünür.
/// Böylece butonlar seçilen dile göre otomatik genişler/daralır; içerikleri buton içinde ortalanır.
/// </summary>
public sealed class AdaptiveButtonBar : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<AdaptiveButtonBar, double>(nameof(Spacing), 4d);

    static AdaptiveButtonBar()
    {
        AffectsMeasure<AdaptiveButtonBar>(SpacingProperty);
    }

    /// <summary>Butonlar arası yatay ve satırlar arası dikey boşluk (px).</summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var widths = new List<double>();
        double maxHeight = 0;

        foreach (var child in Children)
        {
            if (!child.IsVisible)
                continue;

            // Doğal genişliği (simge + yazı + iç boşluk) kısıtlamadan ölç
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            widths.Add(child.DesiredSize.Width);
            if (child.DesiredSize.Height > maxHeight)
                maxHeight = child.DesiredSize.Height;
        }

        if (widths.Count == 0)
            return new Size(0, 0);

        double available = NormalizeWidth(availableSize.Width);
        var rows = ComputeRows(widths, available, Spacing);
        double total = TotalWidth(widths, Spacing);

        double width = double.IsInfinity(available) ? total : Math.Min(total, available);
        double height = rows.Count * maxHeight + Math.Max(0, rows.Count - 1) * Spacing;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var visible = new List<Control>();
        foreach (var child in Children)
        {
            if (child.IsVisible)
                visible.Add(child);
            else
                child.Arrange(new Rect());
        }

        if (visible.Count == 0)
            return finalSize;

        var widths = new double[visible.Count];
        for (int i = 0; i < visible.Count; i++)
            widths[i] = visible[i].DesiredSize.Width;

        double available = NormalizeWidth(finalSize.Width);
        var rows = ComputeRows(widths, available, Spacing);
        double y = 0;

        foreach (var (start, end) in rows)
        {
            double sum = 0;
            double rowHeight = 0;
            for (int i = start; i < end; i++)
            {
                sum += widths[i];
                if (visible[i].DesiredSize.Height > rowHeight)
                    rowHeight = visible[i].DesiredSize.Height;
            }

            int count = end - start;
            double gaps = Spacing * Math.Max(0, count - 1);
            // Satırdaki butonlar, içerik uzunluklarıyla orantılı biçimde satır genişliğini doldurur.
            double ratio = sum > 0 && available > gaps ? (available - gaps) / sum : 1;

            double x = 0;
            for (int i = start; i < end; i++)
            {
                double w = widths[i] * ratio;
                visible[i].Arrange(new Rect(x, y, w, rowHeight));
                x += w + Spacing;
            }

            y += rowHeight + Spacing;
        }

        return finalSize;
    }

    private static double NormalizeWidth(double width)
    {
        if (double.IsNaN(width) || width < 0)
            return double.PositiveInfinity;
        return width;
    }

    private static double TotalWidth(IReadOnlyList<double> widths, double spacing)
    {
        double total = 0;
        for (int i = 0; i < widths.Count; i++)
            total += widths[i];
        return total + spacing * Math.Max(0, widths.Count - 1);
    }

    /// <summary>
    /// Butonları satırlara böler: önce tek satır denenir; sığmazsa en az satır sayısı bulunur ve
    /// bu satır sayısıyla en geniş satırı en küçük yapan (dengeli) bölünme seçilir.
    /// </summary>
    private static List<(int Start, int End)> ComputeRows(IReadOnlyList<double> widths, double available, double spacing)
    {
        int n = widths.Count;
        var single = new List<(int Start, int End)> { (0, n) };
        if (n <= 1 || double.IsInfinity(available))
            return single;

        double SingleRowWidth() => TotalWidth(widths, spacing);
        if (SingleRowWidth() <= available + 0.5)
            return single;

        var prefix = new double[n + 1];
        for (int i = 0; i < n; i++)
            prefix[i + 1] = prefix[i] + widths[i];

        double RowWidth(int start, int endInclusive) =>
            prefix[endInclusive + 1] - prefix[start] + spacing * (endInclusive - start);

        const double Infinity = double.PositiveInfinity;
        var dp = new double[n + 1, n + 1];
        var split = new int[n + 1, n + 1];
        for (int r = 0; r <= n; r++)
        {
            for (int i = 0; i <= n; i++)
            {
                dp[r, i] = Infinity;
                split[r, i] = -1;
            }
        }

        for (int i = 1; i <= n; i++)
            dp[1, i] = RowWidth(0, i - 1);

        for (int r = 2; r <= n; r++)
        {
            for (int i = r; i <= n; i++)
            {
                for (int j = r - 1; j < i; j++)
                {
                    double previous = dp[r - 1, j];
                    if (double.IsInfinity(previous))
                        continue;

                    double candidate = Math.Max(previous, RowWidth(j, i - 1));
                    if (candidate < dp[r, i])
                    {
                        dp[r, i] = candidate;
                        split[r, i] = j;
                    }
                }
            }
        }

        // Genişliğe sığan en az satır sayısı; hiçbiri sığmıyorsa her buton kendi satırına düşer.
        int rowCount = n;
        for (int r = 1; r <= n; r++)
        {
            if (dp[r, n] <= available + 0.5)
            {
                rowCount = r;
                break;
            }
        }

        var rows = new List<(int Start, int End)>();
        int end = n;
        for (int r = rowCount; r >= 1; r--)
        {
            int start = r == 1 ? 0 : split[r, end];
            if (start < 0 || start >= end)
                start = Math.Max(0, end - 1);
            rows.Add((start, end));
            end = start;
        }
        rows.Reverse();
        return rows;
    }
}
