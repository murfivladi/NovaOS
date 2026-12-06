using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>«Скетч»: рисование неоновыми кистями с сохранением в /Изображения.</summary>
public class PaintApp : AppBase
{
    readonly InkCanvas _ink;
    readonly Border _host;
    readonly DropShadowEffect _glow = new() { ShadowDepth = 0, BlurRadius = 16, Opacity = 1 };
    readonly Border[] _toolBtns = new Border[3];
    readonly List<Border> _sizeBtns = new();
    readonly WrapPanel _swatches;
    Color _color;
    double _size = 5;
    int _tool; // 0 перо, 1 маркер, 2 ластик
    bool _neon = true;

    public override double PrefWidth => 940;
    public override double PrefHeight => 620;

    static readonly string[] Colors_ = { "#5BE7FF", "#F472B6", "#A78BFA", "#4ADE80", "#FACC15", "#FB923C", "#F87171", "#FFFFFF" };
    static readonly double[] Sizes = { 2, 5, 10, 20 };

    public PaintApp()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        _color = Theme.Accent.Color;

        var bar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        string[] names = { "Перо", "Маркер", "Ластик" };
        string[] glyphs = { "\uE76D", "\uE7E6", "\uE75C" };
        for (int i = 0; i < 3; i++)
        {
            int t = i;
            _toolBtns[i] = Btn(names[i], () => { _tool = t; ApplyPen(); }, glyphs[i]);
            bar.Children.Add(_toolBtns[i]);
        }
        bar.Children.Add(Sep());

        _swatches = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var hex in Colors_)
        {
            var c = Theme.Parse(hex);
            var dot = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = B(c), Margin = new Thickness(3, 0, 3, 0),
                BorderBrush = Brushes.White, Cursor = System.Windows.Input.Cursors.Hand, Tag = c, VerticalAlignment = VerticalAlignment.Center
            };
            dot.MouseLeftButtonUp += (s, e) =>
            {
                _color = c;
                if (_tool == 2) _tool = 0;
                ApplyPen();
            };
            _swatches.Children.Add(dot);
        }
        bar.Children.Add(_swatches);
        bar.Children.Add(Sep());

        foreach (var sz in Sizes)
        {
            var size = sz;
            var dot = new Border
            {
                Width = Math.Min(18, 4 + sz), Height = Math.Min(18, 4 + sz), CornerRadius = new CornerRadius(9),
                Background = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var b = Clickable(new Grid { Width = 22, Height = 22, Children = { dot } }, () => { _size = size; ApplyPen(); }, new Thickness(5), 8, null, null, $"Толщина {size}");
            b.Tag = size;
            b.BorderThickness = new Thickness(1);
            _sizeBtns.Add(b);
            bar.Children.Add(b);
        }
        bar.Children.Add(Sep());

        var neon = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        neon.Children.Add(Txt("Свечение", 13, Theme.Muted));
        neon.Children.Add(new Border { Width = 8 });
        neon.Children.Add(Toggle(true, v => { _neon = v; ApplyPen(); }));
        bar.Children.Add(neon);
        bar.Children.Add(Btn("", Undo, ""));
        bar.Children.Add(Btn("Очистить", () => _ink.Strokes.Clear(), ""));
        bar.Children.Add(Btn("Сохранить", Save, "", primary: true));
        Children.Add(ToolbarBorder(bar));

        // Холст прозрачный, фон у рамки — иначе свечение штрихов скрылось бы под фоном
        _ink = new InkCanvas { Background = Brushes.Transparent };
        _host = new Border { Child = _ink, ClipToBounds = true, Background = B(0x05, 0x08, 0x12) };
        Grid.SetRow(_host, 1);
        Children.Add(_host);

        ApplyPen();
    }

    static Border Sep() => new() { Width = 1, Height = 26, Background = Theme.BorderSoft, Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };

    void ApplyPen()
    {
        var da = new DrawingAttributes { Color = _color, Width = _size, Height = _size, FitToCurve = true };
        if (_tool == 1)
        {
            da.IsHighlighter = true;
            da.Width = da.Height = _size * 3;
            da.Color = WithAlpha(_color, 0x90);
        }
        _ink.DefaultDrawingAttributes = da;
        _ink.EditingMode = _tool == 2 ? InkCanvasEditingMode.EraseByPoint : InkCanvasEditingMode.Ink;
        if (_tool == 2) _ink.EraserShape = new EllipseStylusShape(_size * 3 + 6, _size * 3 + 6);
        _glow.Color = _color;
        _ink.Effect = _neon ? _glow : null;

        for (int i = 0; i < 3; i++) _toolBtns[i].BorderBrush = i == _tool ? Theme.Accent : Theme.BorderSoft;
        foreach (Border dot in _swatches.Children) dot.BorderThickness = new Thickness((Color)dot.Tag == _color && _tool != 2 ? 2 : 0);
        foreach (var b in _sizeBtns) b.BorderBrush = (double)b.Tag == _size ? Theme.Accent : Brushes.Transparent;
    }

    void Undo()
    {
        if (_ink.Strokes.Count > 0) _ink.Strokes.RemoveAt(_ink.Strokes.Count - 1);
    }

    async void Save()
    {
        int w = (int)_host.ActualWidth, h = (int)_host.ActualHeight;
        if (w < 2 || h < 2) return;
        var name = await Os.Ask("Сохранить рисунок", "Имя файла (сохранится в «Изображения»):", Vfs.Unique(Vfs.Pics, "Скетч", ".png"));
        if (name == null) return;
        if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) name += ".png";
        try
        {
            // Рендер через VisualBrush, чтобы не зависеть от положения холста в окне
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(_host), null, new Rect(0, 0, w, h));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            enc.Save(ms);
            var path = Vfs.Join(Vfs.Pics, name);
            Vfs.Write(path, "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()));
            Os.Notify("Рисунок сохранён", path, "");
        }
        catch (Exception e) { Os.Notify("Не удалось сохранить", e.Message); }
    }
}
