using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Shapes = System.Windows.Shapes;

namespace NovaOS.Core;

/// <summary>Живые обои: плывущие туманности, мерцающие звёзды, сетка-горизонт и виньетка.</summary>
public class AuroraBackground : Grid
{
    readonly Shapes.Rectangle _base = new();
    readonly Shapes.Ellipse[] _blobs = new Shapes.Ellipse[3];
    readonly TranslateTransform[] _move = new TranslateTransform[3];
    readonly Canvas _stars = new();
    readonly Random _rnd = new(7);
    bool _animated = true;

    public AuroraBackground()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        Children.Add(_base);

        var align = new[]
        {
            (HorizontalAlignment.Left, VerticalAlignment.Top),
            (HorizontalAlignment.Right, VerticalAlignment.Bottom),
            (HorizontalAlignment.Center, VerticalAlignment.Center)
        };
        for (int i = 0; i < 3; i++)
        {
            _move[i] = new TranslateTransform();
            _blobs[i] = new Shapes.Ellipse
            {
                Width = 1150, Height = 900, Margin = new Thickness(-380),
                HorizontalAlignment = align[i].Item1, VerticalAlignment = align[i].Item2,
                RenderTransform = _move[i]
            };
            Children.Add(_blobs[i]);
        }

        Children.Add(_stars);

        // Сетка-«горизонт», проступающая к низу экрана
        var grid = new Shapes.Rectangle { Fill = GridBrush() };
        grid.OpacityMask = new LinearGradientBrush(Colors.Transparent, Color.FromArgb(0xB0, 0, 0, 0), 90);
        Children.Add(grid);

        // Виньетка
        Children.Add(new Shapes.Rectangle
        {
            Fill = new RadialGradientBrush
            {
                Center = new Point(.5, .45), GradientOrigin = new Point(.5, .45), RadiusX = .8, RadiusY = .8,
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), .55),
                    new GradientStop(Color.FromArgb(0xA8, 0, 0, 0), 1)
                }
            }
        });

        SizeChanged += (s, e) => MakeStars();
    }

    static Brush GridBrush()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), 1);
        var drawing = new GeometryDrawing
        {
            Pen = pen,
            Geometry = new GeometryGroup
            {
                Children =
                {
                    new LineGeometry(new Point(0, 0), new Point(56, 0)),
                    new LineGeometry(new Point(0, 0), new Point(0, 56))
                }
            }
        };
        var b = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 56, 56), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 56, 56), ViewboxUnits = BrushMappingMode.Absolute
        };
        b.Freeze();
        return b;
    }

    public void SetPalette(Palette p)
    {
        _base.Fill = new LinearGradientBrush(p.Bg1, p.Bg2, 60);
        var cols = new[] { p.A1, p.A2, p.A3 };
        for (int i = 0; i < 3; i++)
            _blobs[i].Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Ui.WithAlpha(cols[i], 0x80), 0),
                    new GradientStop(Ui.WithAlpha(cols[i], 0x2C), .45),
                    new GradientStop(Ui.WithAlpha(cols[i], 0), 1)
                }
            };
    }

    public void SetAnimated(bool on)
    {
        _animated = on;
        for (int i = 0; i < 3; i++)
        {
            if (on)
            {
                double dir = i % 2 == 0 ? 1 : -1;
                var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
                _move[i].BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(-240 * dir, 240 * dir, TimeSpan.FromSeconds(19 + i * 6))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
                _move[i].BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(-170 * dir, 170 * dir, TimeSpan.FromSeconds(23 + i * 5))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            }
            else
            {
                _move[i].BeginAnimation(TranslateTransform.XProperty, null);
                _move[i].BeginAnimation(TranslateTransform.YProperty, null);
            }
        }
        MakeStars();
    }

    void MakeStars()
    {
        _stars.Children.Clear();
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        int count = (int)Math.Min(240, w * h / 8000);
        for (int i = 0; i < count; i++)
        {
            double size = 0.7 + _rnd.NextDouble() * 1.8;
            var star = new Shapes.Ellipse
            {
                Width = size, Height = size, Fill = Brushes.White,
                Opacity = 0.15 + _rnd.NextDouble() * 0.65
            };
            Canvas.SetLeft(star, _rnd.NextDouble() * w);
            Canvas.SetTop(star, _rnd.NextDouble() * h);
            if (_animated && i % 6 == 0)
                star.BeginAnimation(OpacityProperty, new DoubleAnimation(0.05, TimeSpan.FromSeconds(1.5 + _rnd.NextDouble() * 3))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(_rnd.NextDouble() * 4)
                });
            _stars.Children.Add(star);
        }
    }
}

/// <summary>Кольцевой индикатор с неоновым свечением.</summary>
public class Ring : Grid
{
    const double S = 92, T = 7;
    readonly Shapes.Path _arc;
    readonly TextBlock _value;

    public Ring(string label)
    {
        Width = S; Height = S;
        Children.Add(new Shapes.Ellipse { Stroke = Ui.B(255, 255, 255, 0x16), StrokeThickness = T });
        _arc = new Shapes.Path
        {
            Stroke = Theme.Accent, StrokeThickness = T,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Effect = Ui.AccentGlow(14, .8)
        };
        Children.Add(_arc);
        _value = new TextBlock { FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center };
        var lbl = new TextBlock { Text = label, FontSize = 10.5, Foreground = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Center };
        Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _value, lbl } });
        Set(0);
    }

    public void Set(double percent)
    {
        _arc.Data = Ui.Arc(S, T, percent / 100);
        _value.Text = $"{percent:0}%";
    }
}

/// <summary>Простой «живой» график (0..100) последних N значений.</summary>
public class Chart : Grid
{
    readonly Shapes.Polyline _line = new() { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
    readonly Shapes.Polygon _fill = new();
    IList<double> _data = Array.Empty<double>();

    public Chart(Color color)
    {
        ClipToBounds = true;
        _line.Stroke = Ui.B(color);
        _line.Effect = new DropShadowEffect { Color = color, BlurRadius = 10, ShadowDepth = 0, Opacity = .8 };
        _fill.Fill = new LinearGradientBrush(Ui.WithAlpha(color, 0x50), Ui.WithAlpha(color, 0), 90);
        for (int i = 1; i < 4; i++)
            Children.Add(new Border
            {
                Height = 1, Background = Theme.BorderSoft, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 0, 0), Tag = i
            });
        Children.Add(_fill);
        Children.Add(_line);
        SizeChanged += (s, e) => Redraw();
    }

    public void SetData(IList<double> data)
    {
        _data = data;
        Redraw();
    }

    void Redraw()
    {
        double w = ActualWidth, h = ActualHeight;
        foreach (var b in Children.OfType<Border>()) b.Margin = new Thickness(0, h * (int)b.Tag / 4, 0, 0);
        if (w <= 0 || _data.Count < 2) return;
        var pts = new PointCollection();
        double step = w / (SysInfo.HistoryLength - 1);
        for (int i = 0; i < _data.Count; i++)
            pts.Add(new Point(w - (_data.Count - 1 - i) * step, h - 2 - _data[i] / 100 * (h - 6)));
        _line.Points = pts;
        var f = new PointCollection(pts) { new Point(pts[^1].X, h), new Point(pts[0].X, h) };
        _fill.Points = f;
    }
}
