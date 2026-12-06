using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace NovaOS.Core;

/// <summary>Цвета, шрифты и палитры обоев NovaOS.</summary>
public static class Theme
{
    // Изменяемые (не замороженные) кисти: смена акцента перекрашивает всё, что на них ссылается
    public static readonly SolidColorBrush Accent = new(Color.FromRgb(0x5B, 0xE7, 0xFF));
    public static readonly SolidColorBrush AccentSoft = new(Color.FromArgb(0x80, 0x5B, 0xE7, 0xFF));
    public static readonly SolidColorBrush AccentFaint = new(Color.FromArgb(0x22, 0x5B, 0xE7, 0xFF));

    public static readonly Brush Text = Ui.B(0xEE, 0xF2, 0xFF);
    public static readonly Brush Muted = Ui.B(0x8E, 0x98, 0xB8);
    public static readonly Brush Glass = Ui.B(0x0A, 0x0E, 0x1A, 0xE8);
    public static readonly Brush GlassStrong = Ui.B(0x0A, 0x0D, 0x18, 0xF4);
    public static readonly Brush Card = Ui.B(0xFF, 0xFF, 0xFF, 0x0D);
    public static readonly Brush Border = Ui.B(0xFF, 0xFF, 0xFF, 0x24);
    public static readonly Brush BorderSoft = Ui.B(0xFF, 0xFF, 0xFF, 0x12);
    public static readonly Brush Hover = Ui.B(0xFF, 0xFF, 0xFF, 0x18);
    public static readonly Brush Danger = Ui.B(0xE8, 0x3E, 0x5A);
    public static readonly Brush Success = Ui.B(0x86, 0xEF, 0xAC);

    public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily Mono = new("Cascadia Mono, Cascadia Code, Consolas");
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static event Action AccentChanged;

    public static void SetAccent(Color c)
    {
        Accent.Color = c;
        AccentSoft.Color = Color.FromArgb(0x80, c.R, c.G, c.B);
        AccentFaint.Color = Color.FromArgb(0x22, c.R, c.G, c.B);
        // Ресурс для XAML-стилей (рамка поля ввода, каретка) заменяем целиком: его WPF может заморозить
        if (System.Windows.Application.Current != null)
            System.Windows.Application.Current.Resources["AccentBrush"] = new SolidColorBrush(c);
        AccentChanged?.Invoke();
    }

    public static bool TryParse(string hex, out Color c)
    {
        try { c = (Color)ColorConverter.ConvertFromString(hex.Trim()); return true; }
        catch { c = default; return false; }
    }

    public static Color Parse(string hex) => TryParse(hex ?? "", out var c) ? c : Color.FromRgb(0x5B, 0xE7, 0xFF);

    public static double Luma(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

    /// <summary>Цвет текста поверх акцентной заливки (тёмный на светлом акценте и наоборот).</summary>
    public static Brush OnAccent => Luma(Accent.Color) > 0.55 ? Ui.B(0x04, 0x0A, 0x14) : Brushes.White;

    public static readonly Palette[] Palettes =
    {
        new("Аврора",       Parse("#05060F"), Parse("#0B1430"), Parse("#00D2FF"), Parse("#7B2FF7"), Parse("#00FFA3")),
        new("Туманность",   Parse("#0A0614"), Parse("#1A0B2E"), Parse("#FF2E97"), Parse("#7B2FF7"), Parse("#2E5BFF")),
        new("Марс",         Parse("#120606"), Parse("#2A0E0A"), Parse("#FF6B35"), Parse("#FF2E63"), Parse("#FFB86B")),
        new("Глубина",      Parse("#020812"), Parse("#04172A"), Parse("#00A8E8"), Parse("#00E5C3"), Parse("#1E3A8A")),
        new("Биолюм",       Parse("#03100A"), Parse("#0A1F14"), Parse("#22C55E"), Parse("#A3E635"), Parse("#0EA5E9")),
        new("Графит",       Parse("#07080A"), Parse("#14161C"), Parse("#64748B"), Parse("#94A3B8"), Parse("#334155")),
    };
}

public record Palette(string Name, Color Bg1, Color Bg2, Color A1, Color A2, Color A3);

public record MenuEntry(string Glyph, string Text, Action Action, bool Danger = false);

/// <summary>Фабрики элементов интерфейса и анимаций.</summary>
public static class Ui
{
    public static Color C(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);

    public static SolidColorBrush B(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static SolidColorBrush B(byte r, byte g, byte b, byte a = 255) => B(C(r, g, b, a));

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Градиентная «плитка» значка приложения.</summary>
    public static Brush TileBrush(Color tint)
    {
        var b = new LinearGradientBrush(Mix(tint, Colors.White, .18), Mix(tint, Colors.Black, .45), 45);
        b.Freeze();
        return b;
    }

    public static TextBlock Txt(string s, double size = 13, Brush fg = null, FontWeight? w = null) => new()
    {
        Text = s, FontSize = size, Foreground = fg ?? Theme.Text, FontWeight = w ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    public static TextBlock Para(string s, double size = 13, Brush fg = null) => new()
    {
        Text = s, FontSize = size, Foreground = fg ?? Theme.Muted, TextWrapping = TextWrapping.Wrap
    };

    public static TextBlock Ico(string glyph, double size = 16, Brush fg = null) => new()
    {
        Text = glyph, FontFamily = Theme.IconFont, FontSize = size, Foreground = fg ?? Theme.Text,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };

    /// <summary>Любой элемент, на который можно нажать (с подсветкой при наведении).</summary>
    public static Border Clickable(UIElement child, Action onClick, Thickness? pad = null, double radius = 8,
                                   Brush bg = null, Brush hover = null, string tip = null)
    {
        var baseBg = bg ?? Brushes.Transparent;
        var b = new Border
        {
            Child = child, Padding = pad ?? new Thickness(10, 6, 10, 6),
            CornerRadius = new CornerRadius(radius), Background = baseBg
        };
        if (tip != null) b.ToolTip = tip;
        bool down = false;
        b.MouseEnter += (s, e) =>
        {
            if (hover != null || bg == null) b.Background = hover ?? Theme.Hover;
            else b.Opacity = .85;
        };
        b.MouseLeave += (s, e) => { b.Background = baseBg; b.Opacity = 1; down = false; };
        b.MouseLeftButtonDown += (s, e) => { down = true; e.Handled = true; };
        b.MouseLeftButtonUp += (s, e) =>
        {
            if (!down) return;
            down = false;
            e.Handled = true;
            onClick?.Invoke();
        };
        return b;
    }

    public static Border Btn(string text, Action onClick, string glyph = null, bool primary = false, bool danger = false)
    {
        Brush fg = primary ? (danger ? Brushes.White : Theme.OnAccent) : Theme.Text;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph != null)
            sp.Children.Add(new TextBlock
            {
                Text = glyph, FontFamily = Theme.IconFont, FontSize = 13, Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, string.IsNullOrEmpty(text) ? 0 : 8, 0)
            });
        if (!string.IsNullOrEmpty(text))
            sp.Children.Add(new TextBlock
            {
                Text = text, FontSize = 13, Foreground = fg, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal
            });
        Brush bg = primary ? (danger ? Theme.Danger : Theme.Accent) : Theme.Card;
        var b = Clickable(sp, onClick, new Thickness(14, 8, 14, 8), 9, bg, primary ? null : Theme.Hover);
        b.Margin = new Thickness(0, 0, 8, 0);
        b.BorderThickness = new Thickness(1);
        b.BorderBrush = primary ? Brushes.Transparent : Theme.BorderSoft;
        return b;
    }

    public static Border IconBtn(string glyph, string tip, Action onClick, double size = 14) =>
        Clickable(Ico(glyph, size), onClick, new Thickness(9, 7, 9, 7), 8, null, null, tip);

    public static Border Card(UIElement child, double radius = 18, Thickness? pad = null) => new()
    {
        Child = child, Background = B(0x0C, 0x10, 0x1E, 0xB8), BorderBrush = Theme.Border,
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius),
        Padding = pad ?? new Thickness(18), Margin = new Thickness(0, 0, 0, 14)
    };

    /// <summary>Переключатель-«таблетка».</summary>
    public static Border Toggle(bool on, Action<bool> changed)
    {
        var knobT = new TranslateTransform(on ? 20 : 0, 0);
        var knob = new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0),
            RenderTransform = knobT
        };
        var track = new Border
        {
            Width = 42, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1),
            BorderBrush = Theme.Border, Background = on ? Theme.Accent : Theme.Hover, Child = knob,
            Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
        };
        bool state = on;
        track.MouseLeftButtonUp += (s, e) =>
        {
            state = !state;
            Anim(knobT, TranslateTransform.XProperty, state ? 20 : 0, 160);
            track.Background = state ? Theme.Accent : Theme.Hover;
            changed(state);
        };
        return track;
    }

    /// <summary>Тень-свечение, всегда окрашенная в текущий акцентный цвет.</summary>
    public static DropShadowEffect AccentGlow(double blur = 16, double opacity = .8)
    {
        var fx = new DropShadowEffect { ShadowDepth = 0, BlurRadius = blur, Opacity = opacity };
        BindingOperations.SetBinding(fx, DropShadowEffect.ColorProperty,
            new Binding(nameof(SolidColorBrush.Color)) { Source = Theme.Accent });
        return fx;
    }

    // ---------- Анимации ----------
    static readonly Dictionary<(DependencyObject, DependencyProperty), int> Versions = new();

    /// <summary>
    /// Плавно меняет свойство. По окончании фиксирует итоговое значение и снимает анимацию,
    /// чтобы свойство дальше можно было менять обычным присваиванием.
    /// Колбэк done вызывается, только если анимацию не перебила более новая.
    /// </summary>
    public static void Anim(DependencyObject target, DependencyProperty prop, double to, int ms = 200,
                            double? from = null, IEasingFunction ease = null, Action done = null)
    {
        var key = (target, prop);
        int ver = Versions.TryGetValue(key, out var v) ? v + 1 : 1;
        Versions[key] = ver;
        var a = new DoubleAnimation
        {
            To = to, Duration = TimeSpan.FromMilliseconds(ms),
            EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (from.HasValue) a.From = from.Value;
        a.Completed += (s, e) =>
        {
            if (!Versions.TryGetValue(key, out var cur) || cur != ver) return;
            Versions.Remove(key);
            target.SetValue(prop, to);
            ((IAnimatable)target).BeginAnimation(prop, null);
            done?.Invoke();
        };
        ((IAnimatable)target).BeginAnimation(prop, a);
    }

    /// <summary>Останавливает анимацию свойства, оставляя текущее значение.</summary>
    public static void Stop(DependencyObject target, DependencyProperty prop)
    {
        var cur = target.GetValue(prop);
        Versions.Remove((target, prop));
        ((IAnimatable)target).BeginAnimation(prop, null);
        target.SetValue(prop, cur);
    }

    // ---------- Графика ----------
    public static BitmapImage ImageFromData(string content, int decodeWidth = 0)
    {
        try
        {
            int i = content.IndexOf("base64,", StringComparison.Ordinal);
            if (i < 0) return null;
            var bytes = Convert.FromBase64String(content[(i + 7)..]);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = new MemoryStream(bytes);
            if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    /// <summary>Дуга кольцевого индикатора (0..1) для квадрата size со штрихом thickness.</summary>
    public static Geometry Arc(double size, double thickness, double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 0.9999);
        double r = (size - thickness) / 2, c = size / 2;
        double ang = fraction * 360, rad = (ang - 90) * Math.PI / 180;
        var fig = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
        fig.Segments.Add(new ArcSegment(new Point(c + r * Math.Cos(rad), c + r * Math.Sin(rad)),
            new Size(r, r), 0, ang > 180, SweepDirection.Clockwise, true));
        var g = new PathGeometry(new[] { fig });
        g.Freeze();
        return g;
    }
}
