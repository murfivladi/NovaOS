using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using NovaOS.Core;
using static NovaOS.Core.Ui;
using Shapes = System.Windows.Shapes;

namespace NovaOS.Apps;

/// <summary>Неоновая «Змейка». Пауза автоматически, когда окно неактивно.</summary>
public class SnakeApp : AppBase
{
    const int N = 22, Cell = 20;
    readonly Canvas _snakeLayer = new() { Width = N * Cell, Height = N * Cell };
    readonly Canvas _foodLayer = new() { Width = N * Cell, Height = N * Cell };
    readonly TextBlock _score, _overlay;
    readonly DispatcherTimer _timer = new();
    readonly Random _rnd = new();
    List<(int X, int Y)> _snake;
    (int X, int Y) _dir, _next, _food;
    int _points;
    bool _over, _paused;

    public override double PrefWidth => 520;
    public override double PrefHeight => 620;

    public SnakeApp()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Background = B(0x03, 0x06, 0x0E, 0xF0);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        var head = new Grid { Margin = new Thickness(18, 12, 18, 0) };
        _score = Txt("", 15, Theme.Text, FontWeights.SemiBold);
        head.Children.Add(_score);
        var hint = Txt("Стрелки / WASD  ·  Пробел — пауза", 12, Theme.Muted);
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(hint);
        Children.Add(head);

        // Поле с тонкой сеткой
        var board = new Grid { Width = N * Cell, Height = N * Cell, ClipToBounds = true };
        var gridLines = new DrawingBrush(new GeometryDrawing
        {
            Pen = new Pen(B(255, 255, 255, 0x0A), 1),
            Geometry = new RectangleGeometry(new Rect(0, 0, Cell, Cell))
        })
        { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, Cell, Cell), ViewportUnits = BrushMappingMode.Absolute };
        board.Children.Add(new Border { Background = B(0x06, 0x0A, 0x16), CornerRadius = new CornerRadius(10) });
        board.Children.Add(new Border { Background = gridLines });
        _foodLayer.Effect = new DropShadowEffect { Color = Color.FromRgb(0xF8, 0x71, 0x71), BlurRadius = 18, ShadowDepth = 0, Opacity = 1 };
        _snakeLayer.Effect = AccentGlow(16, .9);
        board.Children.Add(_foodLayer);
        board.Children.Add(_snakeLayer);
        _overlay = new TextBlock
        {
            FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Opacity = 1 }
        };
        board.Children.Add(_overlay);
        var frame = new Border { Child = board, BorderBrush = Theme.AccentSoft, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11) };
        var vb = new Viewbox { Child = frame, Margin = new Thickness(18) };
        Grid.SetRow(vb, 1);
        Children.Add(vb);

        PreviewKeyDown += OnKey;
        MouseDown += (s, e) => Focus();
        _timer.Tick += (s, e) => Step();
        Reset();
    }

    public override void OnClosed() => _timer.Stop();

    void Reset()
    {
        _snake = new List<(int, int)> { (11, 11), (10, 11), (9, 11) };
        _dir = _next = (1, 0);
        _points = 0;
        _over = false;
        _paused = false;
        _overlay.Visibility = Visibility.Collapsed;
        _timer.Interval = TimeSpan.FromMilliseconds(115);
        PlaceFood();
        _timer.Start();
        Draw();
    }

    void PlaceFood()
    {
        do _food = (_rnd.Next(N), _rnd.Next(N));
        while (_snake.Contains(_food));
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        (int, int)? d = e.Key switch
        {
            Key.Up or Key.W => (0, -1),
            Key.Down or Key.S => (0, 1),
            Key.Left or Key.A => (-1, 0),
            Key.Right or Key.D => (1, 0),
            _ => null
        };
        if (d is { } v)
        {
            e.Handled = true;
            if (v.Item1 != -_dir.X || v.Item2 != -_dir.Y) _next = v;
        }
        else if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (_over) Reset();
            else { _paused = !_paused; ShowOverlay(_paused ? "Пауза" : null); }
        }
    }

    void ShowOverlay(string text)
    {
        _overlay.Text = text ?? "";
        _overlay.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    void Step()
    {
        if (_over || _paused || Window == null || Window.IsMinimized || Os.Shell.WM.Active != Window) return;
        _dir = _next;
        var h = (X: _snake[0].X + _dir.X, Y: _snake[0].Y + _dir.Y);
        var body = _snake.Take(_snake.Count - 1);
        if (h.X < 0 || h.Y < 0 || h.X >= N || h.Y >= N || body.Contains(h))
        {
            _over = true;
            if (_points > Settings.Current.SnakeBest)
            {
                Settings.Current.SnakeBest = _points;
                Settings.Save();
            }
            ShowOverlay($"Игра окончена\nСчёт: {_points}\n\nПробел — заново");
            Draw();
            return;
        }
        _snake.Insert(0, h);
        if (h == _food)
        {
            _points++;
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(55, 115 - _points * 3));
            PlaceFood();
        }
        else _snake.RemoveAt(_snake.Count - 1);
        Draw();
    }

    void Draw()
    {
        _snakeLayer.Children.Clear();
        for (int i = 0; i < _snake.Count; i++)
        {
            var r = new Shapes.Rectangle
            {
                Width = Cell - 3, Height = Cell - 3, RadiusX = 5, RadiusY = 5,
                Fill = i == 0 ? Brushes.White : Theme.Accent,
                Opacity = i == 0 ? 1 : Math.Max(.35, 1 - i * .03)
            };
            Canvas.SetLeft(r, _snake[i].X * Cell + 1.5);
            Canvas.SetTop(r, _snake[i].Y * Cell + 1.5);
            _snakeLayer.Children.Add(r);
        }
        _foodLayer.Children.Clear();
        var f = new Shapes.Ellipse { Width = Cell - 6, Height = Cell - 6, Fill = B(0xF8, 0x71, 0x71) };
        Canvas.SetLeft(f, _food.X * Cell + 3);
        Canvas.SetTop(f, _food.Y * Cell + 3);
        _foodLayer.Children.Add(f);
        _score.Text = $"Счёт: {_points}     Рекорд: {Math.Max(_points, Settings.Current.SnakeBest)}";
    }
}
