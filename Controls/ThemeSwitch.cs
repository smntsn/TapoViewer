using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace TapoViewer.Controls;

/// <summary>
/// "Sunset" temalı gece/gündüz anahtarı (CodeFronts "Dark Mode Sun / Moon" ve AI CSS
/// Animations "Sunset Toggle" örneklerinden uyarlanmıştır).
/// Gündüz: sıcak ufuklu mavi gökyüzü, tepeler ve sol üstte güneş.
/// Gece: yıldızlı lacivert gökyüzü, koyu tepeler ve sağ üstte ay.
/// Güneş ile ay tek bir kol üzerinde, ufkun altındaki bir pivot etrafında 180° döner:
/// güneş tepelerin arkasına batar, ay karşı taraftan doğar.
/// Geçiş, sağlam ve iptal edilebilir bir DispatcherTimer animasyonuyla sürülür;
/// son değer her zaman IsChecked ile birebir aynıdır (gece → ay, gündüz → güneş).
/// </summary>
public sealed class ThemeSwitch : ToggleButton
{
    private const double TrackWidth = 78;
    private const double TrackHeight = 36;
    private const double AnimationMs = 780;

    // Kol geometrisi: pivot ufkun altında, güneş/ay bu kolun iki ucunda
    private const double PivotYFactor = 1.05;   // pivot = 1.05 * H
    private const double RadiusFactor = 0.80;   // kol uzunluğu = 0.80 * H
    private const double StartAngle = -113.6;   // güneşin gündüz açısı (derece)

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ThemeSwitch, double>(nameof(Progress));

    static ThemeSwitch()
    {
        AffectsRender<ThemeSwitch>(ProgressProperty);
    }

    /// <summary>0 = gündüz (güneş), 1 = gece (ay). Animasyonla 0/1 arasında sürülür.</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    // --- Renkler ---
    private static readonly Color DaySkyTop = Color.Parse("#7ECBF5");
    private static readonly Color DaySkyBottom = Color.Parse("#FDF0C4");
    private static readonly Color NightSkyTop = Color.Parse("#0B1026");
    private static readonly Color NightSkyBottom = Color.Parse("#253055");
    private static readonly Color DayHillBack = Color.Parse("#86D99B");
    private static readonly Color DayHillFront = Color.Parse("#3FAE63");
    private static readonly Color NightHillBack = Color.Parse("#2A3F5C");
    private static readonly Color NightHillFront = Color.Parse("#1B2C45");
    private static readonly Color TwilightColor = Color.Parse("#F59E0B");
    private static readonly Color StarColor = Color.Parse("#FFFFFF");
    private static readonly Color CraterColor = Color.Parse("#C3CEDF");

    private static readonly IBrush DaySkyBrush = CreateSkyBrush(DaySkyTop, DaySkyBottom);
    private static readonly IBrush NightSkyBrush = CreateSkyBrush(NightSkyTop, NightSkyBottom);
    private static readonly IBrush TwilightBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.FromArgb(0, 245, 158, 11), 0.40),
            new GradientStop(Color.FromArgb(110, 245, 158, 11), 0.82),
            new GradientStop(Color.FromArgb(190, 245, 158, 11), 1)
        }
    };

    private static readonly IBrush SunBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.35, 0.25, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.75, 0.95, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse("#FFF8D0"), 0),
            new GradientStop(Color.Parse("#FCD34D"), 0.55),
            new GradientStop(Color.Parse("#F59E0B"), 1)
        }
    };

    private static readonly IBrush MoonBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.3, 0.2, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.8, 0.9, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse("#FFFFFF"), 0),
            new GradientStop(Color.Parse("#DDE6F5"), 1)
        }
    };

    private static readonly IBrush SunGlowBrush = new SolidColorBrush(Color.Parse("#45FCD34D"));
    private static readonly IBrush SunGlowSoftBrush = new SolidColorBrush(Color.Parse("#20FCD34D"));
    private static readonly IBrush MoonGlowBrush = new SolidColorBrush(Color.Parse("#2EDCE8FF"));
    private static readonly IBrush HighlightBrush = new SolidColorBrush(Color.Parse("#60FFFFFF"));
    private static readonly IBrush StarGlowBrush = new SolidColorBrush(Color.Parse("#33FFFFFF"));
    private static readonly IBrush CraterBrush = new SolidColorBrush(CraterColor);
    private static readonly IBrush InsetShadowBrush = new SolidColorBrush(Color.Parse("#28001030"));
    private static readonly IBrush HoverLayerBrush = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    private static readonly IBrush DayBorderBrush = new SolidColorBrush(Color.Parse("#66FFFFFF"));
    private static readonly IBrush NightBorderBrush = new SolidColorBrush(Color.Parse("#2AFFFFFF"));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#58A6FF"));
    private static readonly IPen AccentPen = new Pen(AccentBrush, 1.8, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen SparklePen = new Pen(new SolidColorBrush(Color.Parse("#B3FFFFFF")), 0.85, null, PenLineCap.Round, PenLineJoin.Round);

    // Yıldızlar: gökyüzündeki göreli konumlar (x, y) ve yarıçap
    private static readonly (double X, double Y, double R)[] Stars =
    {
        (0.20, 0.30, 0.85),
        (0.33, 0.20, 1.15),
        (0.47, 0.34, 0.70),
        (0.60, 0.16, 1.00),
        (0.71, 0.30, 0.80),
        (0.80, 0.20, 0.65),
        (0.55, 0.52, 0.60),
        (0.26, 0.48, 0.55),
    };

    private DispatcherTimer? _timer;
    private double _animFrom;
    private double _animTo;
    private long _animStartTicks;
    private bool _loaded;
    private bool _showFocusRing;

    public ThemeSwitch()
    {
        Width = TrackWidth;
        Height = TrackHeight;
        Cursor = new Cursor(StandardCursorType.Hand);
        Focusable = true;

        // Fluent ToggleButton şablonunu devre dışı bırak; görseli biz çiziyoruz.
        // Şeffaf Border yalnızca tıklama alanını (hit-test) sağlar.
        Template = new FuncControlTemplate<ThemeSwitch>((_, _) => new Border
        {
            Background = Brushes.Transparent
        });

        Loaded += (_, _) =>
        {
            _loaded = true;
            StopTimer();
            SetProgressDirect(IsChecked == true ? 1d : 0d);
        };

        Unloaded += (_, _) =>
        {
            _loaded = false;
            StopTimer();
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsCheckedProperty)
        {
            var target = IsChecked == true ? 1d : 0d;
            if (!_loaded || !IsEffectivelyVisible)
            {
                StopTimer();
                SetProgressDirect(target);
            }
            else
            {
                StartAnimation(target);
            }
        }
        else if (change.Property == IsPointerOverProperty)
        {
            InvalidateVisual();
        }
    }

    private void SetProgressDirect(double value)
    {
        SetCurrentValue(ProgressProperty, value);
    }

    private void StartAnimation(double target)
    {
        StopTimer();
        _animFrom = Progress;
        _animTo = target;

        if (Math.Abs(_animFrom - _animTo) < 0.0005)
        {
            SetProgressDirect(target);
            return;
        }

        _animStartTicks = Stopwatch.GetTimestamp();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(12) };
        _timer.Tick += Timer_Tick;
        _timer.Start();
    }

    private void StopTimer()
    {
        if (_timer != null)
        {
            _timer.Stop();
            _timer.Tick -= Timer_Tick;
            _timer = null;
        }
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        double elapsedMs = (Stopwatch.GetTimestamp() - _animStartTicks) * 1000.0 / Stopwatch.Frequency;
        double k = Math.Clamp(elapsedMs / AnimationMs, 0.0, 1.0);
        double eased = EaseInOutCubic(k);

        SetProgressDirect(_animFrom + (_animTo - _animFrom) * eased);

        if (k >= 1.0)
        {
            StopTimer();
            SetProgressDirect(_animTo);
        }
    }

    private static double EaseInOutCubic(double k)
    {
        return k < 0.5
            ? 4 * k * k * k
            : 1 - Math.Pow(-2 * k + 2, 3) / 2;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _showFocusRing = false;
        base.OnPointerPressed(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter)
            _showFocusRing = true;
        base.OnKeyDown(e);
        InvalidateVisual();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        _showFocusRing = false;
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double t = Math.Clamp(Progress, 0.0, 1.0);
        double w = TrackWidth;
        double h = TrackHeight;
        double radius = h / 2;
        var rounded = new RoundedRect(new Rect(0, 0, w, h), radius);

        using (context.PushClip(rounded))
        {
            // 1) Gökyüzü: gündüz sıcak ufuklu mavi + geçişle beliren gece laciverti
            context.DrawRectangle(DaySkyBrush, null, rounded);
            using (context.PushOpacity(t))
                context.DrawRectangle(NightSkyBrush, null, rounded);

            // 2) Alacakaranlık: geçişin ortasında ufukta sıcak turuncu parlama
            double twilight = Math.Sin(Math.PI * t);
            if (twilight > 0.001)
            {
                using (context.PushOpacity(twilight * 0.5))
                    context.DrawRectangle(TwilightBrush, null, new Rect(0, 0, w, h));
            }

            // 3) Gece yıldızları (kademeli belirir)
            DrawStars(context, w, h, t);

            // 4) Güneş ve ay: ufkun altındaki pivot etrafında 180° dönen tek kol
            double pivotX = w * 0.5;
            double pivotY = h * PivotYFactor;
            double armRadius = h * RadiusFactor;
            double angle = (StartAngle + 180.0 * t) * Math.PI / 180.0;

            var sunPos = new Point(
                pivotX + armRadius * Math.Cos(angle),
                pivotY + armRadius * Math.Sin(angle));
            var moonPos = new Point(
                pivotX - armRadius * Math.Cos(angle),
                pivotY - armRadius * Math.Sin(angle));

            double sunRadius = h * 0.17;
            double moonRadius = h * 0.145;

            DrawSun(context, sunPos, sunRadius);
            DrawMoon(context, moonPos, moonRadius, t);

            // 5) Tepeler: gövde/ay batarken arkalarında kaybolur (gün → gece rengi)
            var backHillColor = Lerp(DayHillBack, NightHillBack, t);
            var frontHillColor = Lerp(DayHillFront, NightHillFront, t);

            context.DrawEllipse(new SolidColorBrush(backHillColor), null,
                new Point(w * 0.20, h * 1.06), w * 0.56, h * 0.38);
            context.DrawEllipse(new SolidColorBrush(frontHillColor), null,
                new Point(w * 0.84, h * 1.10), w * 0.62, h * 0.34);

            // 6) Üst kenarda iç gölge (cam yüzey derinliği)
            using (context.PushOpacity(0.9))
                context.DrawRectangle(InsetShadowBrush, null, new Rect(0, 0, w, h * 0.16));

            // 7) Fare üzerine gelince hafif state layer
            if (IsPointerOver)
                context.DrawRectangle(HoverLayerBrush, null, rounded);
        }

        // 8) İnce yüzey kenarlığı
        var borderRect = new RoundedRect(new Rect(0.75, 0.75, w - 1.5, h - 1.5), radius - 0.75);
        using (context.PushOpacity(1 - t))
            context.DrawRectangle(null, new Pen(DayBorderBrush, 1.3), borderRect);
        using (context.PushOpacity(t))
            context.DrawRectangle(null, new Pen(NightBorderBrush, 1.3), borderRect);

        // 9) Yalnızca klavyeyle odaklanınca görünen erişilebilirlik halkası
        if (IsFocused && _showFocusRing)
        {
            var ringRect = new RoundedRect(new Rect(1.2, 1.2, w - 2.4, h - 2.4), radius - 1.2);
            context.DrawRectangle(null, AccentPen, ringRect);
        }
    }

    private static void DrawStars(DrawingContext context, double w, double h, double t)
    {
        if (t <= 0.001)
            return;

        for (int i = 0; i < Stars.Length; i++)
        {
            var star = Stars[i];
            double alpha = Math.Clamp((t - i * 0.05) / 0.55, 0.0, 1.0);
            if (alpha <= 0.001)
                continue;

            var center = new Point(star.X * w, star.Y * h - (1 - t) * 2.5);
            using (context.PushOpacity(alpha))
            {
                context.DrawEllipse(StarGlowBrush, null, center, star.R * 2.3, star.R * 2.3);
                context.DrawEllipse(new SolidColorBrush(StarColor), null, center, star.R, star.R);
            }
        }

        // En parlak yıldıza küçük ışıltı
        double sparkleAlpha = Math.Clamp((t - 0.35) / 0.5, 0.0, 1.0);
        if (sparkleAlpha > 0.001)
        {
            var c = new Point(Stars[1].X * w, Stars[1].Y * h - (1 - t) * 2.5);
            using (context.PushOpacity(sparkleAlpha * 0.85))
            {
                context.DrawLine(SparklePen, new Point(c.X - 3.2, c.Y), new Point(c.X + 3.2, c.Y));
                context.DrawLine(SparklePen, new Point(c.X, c.Y - 3.2), new Point(c.X, c.Y + 3.2));
            }
        }
    }

    private static void DrawSun(DrawingContext context, Point center, double radius)
    {
        // Halo
        context.DrawEllipse(SunGlowSoftBrush, null, center, radius * 1.85, radius * 1.85);
        context.DrawEllipse(SunGlowBrush, null, center, radius * 1.45, radius * 1.45);

        // Gövde + parlama
        context.DrawEllipse(SunBrush, null, center, radius, radius);
        context.DrawEllipse(HighlightBrush, null,
            new Point(center.X - radius * 0.32, center.Y - radius * 0.36),
            radius * 0.34, radius * 0.24);
    }

    private static void DrawMoon(DrawingContext context, Point center, double radius, double t)
    {
        using (context.PushOpacity(Math.Clamp(t * 1.15, 0, 1)))
        {
            context.DrawEllipse(MoonGlowBrush, null, center, radius * 1.6, radius * 1.6);
            context.DrawEllipse(MoonBrush, null, center, radius, radius);

            // Kraterler
            context.DrawEllipse(CraterBrush, null,
                new Point(center.X - radius * 0.30, center.Y - radius * 0.28), radius * 0.20, radius * 0.20);
            context.DrawEllipse(CraterBrush, null,
                new Point(center.X + radius * 0.28, center.Y + radius * 0.22), radius * 0.26, radius * 0.26);
            context.DrawEllipse(CraterBrush, null,
                new Point(center.X + radius * 0.12, center.Y - radius * 0.48), radius * 0.14, radius * 0.14);
        }
    }

    private static IBrush CreateSkyBrush(Color top, Color bottom)
    {
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(top, 0),
                new GradientStop(bottom, 1)
            }
        };
    }

    private static Color Lerp(Color a, Color b, double t)
    {
        return Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t),
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }
}
