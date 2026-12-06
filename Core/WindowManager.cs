using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace NovaOS.Core;

/// <summary>Базовый класс всех приложений NovaOS: содержимое окна.</summary>
public abstract class AppBase : Grid
{
    public OsWindow Window { get; internal set; }
    public virtual double PrefWidth => 760;
    public virtual double PrefHeight => 500;

    /// <summary>Вызывается, когда окно создано (можно менять заголовок).</summary>
    public virtual void OnAttached() { }

    /// <summary>Вернуть false, чтобы отменить закрытие (например, есть несохранённые данные).</summary>
    public virtual Task<bool> CanCloseAsync() => Task.FromResult(true);

    public virtual void OnClosed() { }

    /// <summary>Повторный запуск уже открытого приложения с аргументом.</summary>
    public virtual void OnArgument(string arg) { }

    /// <summary>Куда поставить фокус клавиатуры при активации окна.</summary>
    public virtual void FocusDefault()
    {
        if (Focusable) Focus();
    }

    protected void SetTitle(string t) => Window?.SetTitle(t);

    protected static Border ToolbarBorder(UIElement content) => new()
    {
        Child = content, Padding = new Thickness(10, 8, 10, 8),
        BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 0, 0, 1)
    };
}

/// <summary>Окно NovaOS: стеклянная рамка, неоновое свечение, перетаскивание, привязка к краям, изменение размера.</summary>
public class OsWindow : Border
{
    public AppInfo Info { get; }
    public AppBase App { get; }
    public string Title { get; private set; }
    public bool IsMaximized { get; private set; }
    public bool IsMinimized { get; private set; }

    readonly WindowManager _wm;
    readonly TextBlock _title;
    readonly Grid _grid;
    readonly ScaleTransform _scale = new(1, 1);
    readonly TranslateTransform _shift = new();
    readonly DropShadowEffect _glow = new() { BlurRadius = 36, ShadowDepth = 0, Opacity = .45, Color = Colors.Black };
    Rect _restore;
    bool _closing;

    public OsWindow(AppInfo info, AppBase app, WindowManager wm)
    {
        Info = info; App = app; _wm = wm; Title = info.Name;
        MinWidth = 340; MinHeight = 220;
        CornerRadius = new CornerRadius(14);
        Background = Theme.Glass;
        BorderThickness = new Thickness(1);
        BorderBrush = Theme.Border;
        Effect = _glow;
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = new TransformGroup { Children = { _scale, _shift } };

        _grid = new Grid();
        _grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        _grid.RowDefinitions.Add(new RowDefinition());
        _grid.SizeChanged += (s, e) =>
            _grid.Clip = new RectangleGeometry(new Rect(0, 0, _grid.ActualWidth, _grid.ActualHeight), 13, 13);

        // ----- Заголовок -----
        var bar = new Grid { Background = Brushes.Transparent };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.Children.Add(new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(7), Background = Ui.TileBrush(info.Tint),
            Margin = new Thickness(12, 0, 10, 0), Child = Ui.Ico(info.Glyph, 12, Brushes.White)
        });
        _title = Ui.Txt(info.Name, 12.5, Theme.Text, FontWeights.SemiBold);
        Grid.SetColumn(_title, 1);
        bar.Children.Add(_title);
        var caps = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
        caps.Children.Add(CapButton("", "Свернуть", () => _wm.Minimize(this), Theme.Hover));
        caps.Children.Add(CapButton("", "Развернуть", ToggleMaximize, Theme.Hover));
        caps.Children.Add(CapButton("", "Закрыть", () => _ = CloseAsync(), Theme.Danger));
        Grid.SetColumn(caps, 2);
        bar.Children.Add(caps);
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Background = Theme.BorderSoft };
        Grid.SetColumnSpan(line, 3);
        bar.Children.Add(line);
        _grid.Children.Add(bar);

        bar.MouseLeftButtonDown += Bar_Down;
        bar.MouseMove += Bar_Move;
        bar.MouseLeftButtonUp += Bar_Up;

        // ----- Содержимое -----
        var host = new Border { Child = app };
        Grid.SetRow(host, 1);
        _grid.Children.Add(host);

        // ----- Ручки изменения размера -----
        AddGrip(HorizontalAlignment.Right, VerticalAlignment.Stretch, 5, double.NaN, Cursors.SizeWE, true, false);
        AddGrip(HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 5, Cursors.SizeNS, false, true);
        AddGrip(HorizontalAlignment.Right, VerticalAlignment.Bottom, 16, 16, Cursors.SizeNWSE, true, true);

        Child = _grid;
        PreviewMouseDown += (s, e) => _wm.Activate(this);

        app.Window = this;
        app.OnAttached();
    }

    static Border CapButton(string glyph, string tip, Action act, Brush hover)
    {
        var icon = Ui.Ico(glyph, 9.5);
        var b = Ui.Clickable(icon, act, new Thickness(0), 8, null, hover, tip);
        b.Width = 34; b.Height = 26; b.Margin = new Thickness(2, 0, 0, 0);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        return b;
    }

    public void SetTitle(string t)
    {
        Title = t;
        _title.Text = t;
        _wm.NotifyChanged();
    }

    public void SetActive(bool active)
    {
        BorderBrush = active ? Theme.AccentSoft : Theme.Border;
        _glow.Color = active ? Theme.Accent.Color : Colors.Black;
        _glow.Opacity = active ? .32 : .45;
        _glow.BlurRadius = active ? 46 : 30;
        _title.Foreground = active ? Theme.Text : Theme.Muted;
    }

    // ----- Анимации жизненного цикла -----
    public void PlayOpen()
    {
        Opacity = 0;
        Ui.Anim(this, OpacityProperty, 1, 200);
        Ui.Anim(_scale, ScaleTransform.ScaleXProperty, 1, 260, .92, new BackEase { Amplitude = .25, EasingMode = EasingMode.EaseOut });
        Ui.Anim(_scale, ScaleTransform.ScaleYProperty, 1, 260, .92, new BackEase { Amplitude = .25, EasingMode = EasingMode.EaseOut });
        Ui.Anim(_shift, TranslateTransform.YProperty, 0, 260, 16);
    }

    public async Task CloseAsync(bool force = false)
    {
        if (_closing) return;
        if (!force && !await App.CanCloseAsync()) return;
        _closing = true;
        IsHitTestVisible = false;
        App.OnClosed();
        _wm.Forget(this);
        Ui.Anim(this, OpacityProperty, 0, 160);
        Ui.Anim(_scale, ScaleTransform.ScaleXProperty, .93, 160);
        Ui.Anim(_scale, ScaleTransform.ScaleYProperty, .93, 160, done: () => _wm.Layer.Children.Remove(this));
    }

    public void Minimize()
    {
        if (IsMinimized) return;
        IsMinimized = true;
        IsHitTestVisible = false;
        double drop = Math.Max(120, _wm.Layer.ActualHeight - Canvas.GetTop(this));
        Ui.Anim(this, OpacityProperty, 0, 220);
        Ui.Anim(_scale, ScaleTransform.ScaleXProperty, .6, 240);
        Ui.Anim(_scale, ScaleTransform.ScaleYProperty, .6, 240);
        Ui.Anim(_shift, TranslateTransform.YProperty, drop, 240, ease: new CubicEase { EasingMode = EasingMode.EaseIn },
            done: () => Visibility = Visibility.Collapsed);
    }

    // ----- Виртуальные рабочие столы и обзор -----
    /// <summary>Номер рабочего стола, на котором живёт окно.</summary>
    public int Desktop { get; set; }
    public bool IsClosing => _closing;
    /// <summary>Окно сейчас видно на экране (текущий стол, не свёрнуто, не закрывается).</summary>
    public bool OnScreen => !IsMinimized && !_closing && Desktop == _wm.CurrentDesktop;

    /// <summary>Уехать за край при смене стола (dir: -1 влево, +1 вправо).</summary>
    internal void SlideOut(int dir)
    {
        IsHitTestVisible = false;
        Ui.Anim(this, OpacityProperty, 0, 260);
        Ui.Anim(_shift, TranslateTransform.XProperty, dir * 260, 300, ease: new CubicEase { EasingMode = EasingMode.EaseIn },
            done: () => { Visibility = Visibility.Collapsed; _shift.X = 0; });
    }

    /// <summary>Приехать с края при смене стола.</summary>
    internal void SlideIn(int dir)
    {
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        Ui.Anim(this, OpacityProperty, 1, 300, 0);
        Ui.Anim(_shift, TranslateTransform.XProperty, 0, 340, -dir * 260);
    }

    /// <summary>Мгновенно спрятать/показать окно (без анимации).</summary>
    internal void SetShown(bool shown)
    {
        Ui.Stop(this, OpacityProperty);
        Opacity = shown ? 1 : 0;
        Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        IsHitTestVisible = shown;
    }

    /// <summary>Масштаб и сдвиг окна в режиме обзора.</summary>
    internal void OverviewTransform(double scale, Vector offset, int ms = 320)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Ui.Anim(_scale, ScaleTransform.ScaleXProperty, scale, ms, ease: ease);
        Ui.Anim(_scale, ScaleTransform.ScaleYProperty, scale, ms, ease: ease);
        Ui.Anim(_shift, TranslateTransform.XProperty, offset.X, ms, ease: ease);
        Ui.Anim(_shift, TranslateTransform.YProperty, offset.Y, ms, ease: ease);
    }

    internal Vector OverviewOffset => new(_shift.X, _shift.Y);
    internal double OverviewScale => _scale.ScaleX;

    internal void ClearOverview(int ms = 300) => OverviewTransform(1, new Vector(), ms);

    /// <summary>Сбросить масштаб и вертикальный сдвиг, не трогая X (его может анимировать смена стола).</summary>
    internal void ResetOverviewKeepX()
    {
        Ui.Stop(_scale, ScaleTransform.ScaleXProperty);
        Ui.Stop(_scale, ScaleTransform.ScaleYProperty);
        Ui.Stop(_shift, TranslateTransform.YProperty);
        _scale.ScaleX = _scale.ScaleY = 1;
        _shift.Y = 0;
    }

    internal void ResetTransformInstant()
    {
        ResetOverviewKeepX();
        Ui.Stop(_shift, TranslateTransform.XProperty);
        _shift.X = 0;
    }

    public void Restore()
    {
        if (!IsMinimized) return;
        IsMinimized = false;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Ui.Anim(this, OpacityProperty, 1, 220);
        Ui.Anim(_scale, ScaleTransform.ScaleXProperty, 1, 260);
        Ui.Anim(_scale, ScaleTransform.ScaleYProperty, 1, 260);
        Ui.Anim(_shift, TranslateTransform.YProperty, 0, 260);
    }

    // ----- Развернуть / восстановить -----
    public void ToggleMaximize()
    {
        if (IsMaximized) RestoreSize();
        else Maximize();
    }

    public void Maximize()
    {
        if (!IsMaximized) _restore = CurrentRect;
        IsMaximized = true;
        AnimateTo(_wm.MaxRect);
    }

    void RestoreSize()
    {
        IsMaximized = false;
        AnimateTo(_restore);
    }

    Rect CurrentRect => new(Canvas.GetLeft(this), Canvas.GetTop(this), Width, Height);

    void AnimateTo(Rect r)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Ui.Anim(this, Canvas.LeftProperty, r.X, 230, ease: ease);
        Ui.Anim(this, Canvas.TopProperty, r.Y, 230, ease: ease);
        Ui.Anim(this, WidthProperty, r.Width, 230, ease: ease);
        Ui.Anim(this, HeightProperty, r.Height, 230, ease: ease);
    }

    void StopGeometryAnims()
    {
        Ui.Stop(this, Canvas.LeftProperty);
        Ui.Stop(this, Canvas.TopProperty);
        Ui.Stop(this, WidthProperty);
        Ui.Stop(this, HeightProperty);
    }

    /// <summary>Подогнать развёрнутое окно под новый размер экрана.</summary>
    public void FitMax()
    {
        if (!IsMaximized) return;
        StopGeometryAnims();
        var r = _wm.MaxRect;
        Canvas.SetLeft(this, r.X); Canvas.SetTop(this, r.Y);
        Width = r.Width; Height = r.Height;
    }

    // ----- Перетаскивание с привязкой к краям -----
    Point _dragStart, _winStart;
    bool _armed, _dragging;

    void Bar_Down(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { ToggleMaximize(); e.Handled = true; return; }
        _armed = true;
        _dragging = false;
        _dragStart = e.GetPosition(_wm.Layer);
        _winStart = new Point(Canvas.GetLeft(this), Canvas.GetTop(this));
        ((UIElement)sender).CaptureMouse();
        e.Handled = true;
    }

    void Bar_Move(object sender, MouseEventArgs e)
    {
        if (!_armed) return;
        var p = e.GetPosition(_wm.Layer);
        var d = p - _dragStart;
        if (!_dragging)
        {
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 5) return;
            _dragging = true;
            StopGeometryAnims();
            if (IsMaximized)
            {
                // «Отрываем» развёрнутое окно и оставляем курсор на том же месте заголовка
                double ratio = (_dragStart.X - Canvas.GetLeft(this)) / Math.Max(1, ActualWidth);
                IsMaximized = false;
                Width = _restore.Width;
                Height = _restore.Height;
                _winStart = new Point(p.X - _restore.Width * ratio, Math.Max(0, p.Y - 20));
                _dragStart = p;
                d = new Vector();
            }
        }
        var L = _wm.Layer;
        double x = Math.Clamp(_winStart.X + d.X, -Width + 140, Math.Max(0, L.ActualWidth - 140));
        double y = Math.Clamp(_winStart.Y + d.Y, 0, Math.Max(0, L.ActualHeight - 60));
        Canvas.SetLeft(this, x);
        Canvas.SetTop(this, y);
        _wm.ShowSnapPreview(SnapFor(p));
    }

    void Bar_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_armed) return;
        _armed = false;
        ((UIElement)sender).ReleaseMouseCapture();
        if (!_dragging) return;
        _dragging = false;
        _wm.ShowSnapPreview(null);
        var snap = SnapFor(e.GetPosition(_wm.Layer));
        if (snap == null) return;
        if (snap.Value == _wm.MaxRect) Maximize();
        else
        {
            _restore = CurrentRect;
            AnimateTo(snap.Value);
        }
    }

    Rect? SnapFor(Point p)
    {
        var L = _wm.Layer;
        if (p.Y <= 3) return _wm.MaxRect;
        if (p.X <= 3) return _wm.LeftHalf;
        if (p.X >= L.ActualWidth - 4) return _wm.RightHalf;
        return null;
    }

    void AddGrip(HorizontalAlignment h, VerticalAlignment v, double w, double ht, Cursor cursor, bool horiz, bool vert)
    {
        var g = new Border { Background = Brushes.Transparent, HorizontalAlignment = h, VerticalAlignment = v, Cursor = cursor };
        if (!double.IsNaN(w)) g.Width = w;
        if (!double.IsNaN(ht)) g.Height = ht;
        Grid.SetRowSpan(g, 2);
        Point start = default;
        Size startSize = default;
        bool on = false;
        g.MouseLeftButtonDown += (s, e) =>
        {
            if (IsMaximized) return;
            StopGeometryAnims();
            on = true;
            start = e.GetPosition(_wm.Layer);
            startSize = new Size(Width, Height);
            g.CaptureMouse();
            e.Handled = true;
        };
        g.MouseMove += (s, e) =>
        {
            if (!on) return;
            var p = e.GetPosition(_wm.Layer);
            if (horiz) Width = Math.Max(MinWidth, startSize.Width + p.X - start.X);
            if (vert) Height = Math.Max(MinHeight, startSize.Height + p.Y - start.Y);
        };
        g.MouseLeftButtonUp += (s, e) => { on = false; g.ReleaseMouseCapture(); };
        _grid.Children.Add(g);
    }
}

/// <summary>Оконный менеджер: порядок окон, фокус, сворачивание, зоны привязки, рабочие столы.</summary>
public class WindowManager
{
    public Canvas Layer { get; }
    public List<OsWindow> Windows { get; } = new();
    public OsWindow Active { get; private set; }
    public event Action Changed;
    /// <summary>Сменился текущий рабочий стол или их количество.</summary>
    public event Action DesktopsChanged;

    public int CurrentDesktop { get; private set; }
    public int DesktopCount { get; private set; } = 2;
    public const int MaxDesktops = 6;

    /// <summary>Место снизу под док.</summary>
    public const double DockReserve = 96;
    int _z = 10;
    readonly Border _snap;

    public WindowManager(Canvas layer)
    {
        Layer = layer;
        _snap = new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), BorderBrush = Theme.AccentSoft,
            Background = Theme.AccentFaint, Visibility = Visibility.Collapsed, IsHitTestVisible = false
        };
        Panel.SetZIndex(_snap, int.MaxValue);
        layer.Children.Add(_snap);
        layer.SizeChanged += (s, e) => { foreach (var w in Windows) w.FitMax(); };
    }

    public Rect MaxRect => new(8, 8, Math.Max(300, Layer.ActualWidth - 16), Math.Max(200, Layer.ActualHeight - 8 - DockReserve));
    double HalfW => Math.Max(200, (Layer.ActualWidth - 24) / 2);
    public Rect LeftHalf => new(8, 8, HalfW, MaxRect.Height);
    public Rect RightHalf => new(16 + HalfW, 8, HalfW, MaxRect.Height);

    public IEnumerable<OsWindow> OnDesktop(int d) => Windows.Where(w => w.Desktop == d && !w.IsClosing).ToList();

    public OsWindow Open(AppInfo info, AppBase app)
    {
        var w = new OsWindow(info, app, this) { Desktop = CurrentDesktop };
        double W = Math.Min(app.PrefWidth, Math.Max(360, Layer.ActualWidth - 40));
        double H = Math.Min(app.PrefHeight, Math.Max(240, Layer.ActualHeight - DockReserve - 20));
        int n = OnDesktop(CurrentDesktop).Count() % 7 - 3;
        double x = (Layer.ActualWidth - W) / 2 + n * 28;
        double y = (Layer.ActualHeight - DockReserve - H) / 2 + n * 22;
        w.Width = W;
        w.Height = H;
        Canvas.SetLeft(w, Math.Max(8, x));
        Canvas.SetTop(w, Math.Max(8, y));
        Layer.Children.Add(w);
        Windows.Add(w);
        w.PlayOpen();
        Activate(w);
        return w;
    }

    public void Activate(OsWindow w)
    {
        if (w == null || !Windows.Contains(w)) return;
        if (w.Desktop != CurrentDesktop) SwitchDesktop(w.Desktop, activateTop: false);
        bool changed = Active != w || w.IsMinimized;
        if (w.IsMinimized) w.Restore();
        Panel.SetZIndex(w, ++_z);
        if (!changed) return;
        Active = w;
        foreach (var x in Windows) x.SetActive(x == w);
        Changed?.Invoke();
        w.App.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!w.IsKeyboardFocusWithin) w.App.FocusDefault();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    public void Minimize(OsWindow w)
    {
        w.Minimize();
        w.SetActive(false);
        if (Active == w)
        {
            Active = null;
            var next = TopVisible(w);
            if (next != null) { Activate(next); return; }
        }
        Changed?.Invoke();
    }

    public OsWindow TopVisible(OsWindow except = null) =>
        Windows.Where(x => x != except && x.OnScreen).OrderByDescending(Panel.GetZIndex).FirstOrDefault();

    internal void Forget(OsWindow w)
    {
        Windows.Remove(w);
        if (Active == w)
        {
            Active = null;
            var next = TopVisible();
            if (next != null) { Activate(next); return; }
        }
        Changed?.Invoke();
    }

    internal void NotifyChanged() => Changed?.Invoke();

    public IEnumerable<OsWindow> Of(string appId) => Windows.Where(w => w.Info.Id == appId && !w.IsClosing).ToList();

    // ----- Рабочие столы -----
    public void SwitchDesktop(int d, bool activateTop = true)
    {
        d = Math.Clamp(d, 0, DesktopCount - 1);
        if (d == CurrentDesktop) return;
        int dir = d > CurrentDesktop ? -1 : 1; // старые уезжают в сторону, противоположную движению
        int old = CurrentDesktop;
        CurrentDesktop = d;
        foreach (var w in Windows.Where(x => !x.IsMinimized && !x.IsClosing))
        {
            if (w.Desktop == old) w.SlideOut(dir);
            else if (w.Desktop == d) w.SlideIn(dir);
        }
        if (Active != null && Active.Desktop != d)
        {
            Active.SetActive(false);
            Active = null;
        }
        DesktopsChanged?.Invoke();
        if (activateTop && TopVisible() is { } top) Activate(top);
        else Changed?.Invoke();
    }

    public void MoveToDesktop(OsWindow w, int d, bool follow = false)
    {
        d = Math.Clamp(d, 0, DesktopCount - 1);
        if (w.Desktop == d) return;
        w.Desktop = d;
        if (follow) { SwitchDesktop(d, false); Activate(w); return; }
        if (d != CurrentDesktop && !w.IsMinimized) w.SetShown(false);
        if (Active == w)
        {
            w.SetActive(false);
            Active = null;
            if (TopVisible() is { } top) Activate(top);
        }
        DesktopsChanged?.Invoke();
        Changed?.Invoke();
    }

    public void AddDesktop()
    {
        if (DesktopCount >= MaxDesktops) return;
        DesktopCount++;
        DesktopsChanged?.Invoke();
    }

    /// <summary>Удалить стол: его окна переезжают на соседний.</summary>
    public void RemoveDesktop(int d)
    {
        if (DesktopCount <= 1) return;
        int target = d > 0 ? d - 1 : 0;
        foreach (var w in Windows)
        {
            if (w.Desktop == d) w.Desktop = target;
            else if (w.Desktop > d) w.Desktop--;
        }
        DesktopCount--;
        if (CurrentDesktop >= d && CurrentDesktop > 0) CurrentDesktop--;
        foreach (var w in Windows.Where(x => !x.IsMinimized && !x.IsClosing)) w.SetShown(w.Desktop == CurrentDesktop);
        if (Active != null && !Active.OnScreen) { Active.SetActive(false); Active = null; }
        DesktopsChanged?.Invoke();
        Changed?.Invoke();
    }

    public void ShowSnapPreview(Rect? r)
    {
        if (r == null) { _snap.Visibility = Visibility.Collapsed; return; }
        var v = r.Value;
        Canvas.SetLeft(_snap, v.X);
        Canvas.SetTop(_snap, v.Y);
        _snap.Width = v.Width;
        _snap.Height = v.Height;
        _snap.Visibility = Visibility.Visible;
    }

    public void RefreshActive()
    {
        foreach (var w in Windows) w.SetActive(w == Active);
    }

    /// <summary>Мгновенно закрыть все окна (перезагрузка).</summary>
    public void CloseAll()
    {
        foreach (var w in Windows.ToList())
        {
            w.App.OnClosed();
            Layer.Children.Remove(w);
        }
        Windows.Clear();
        Active = null;
        CurrentDesktop = 0;
        DesktopsChanged?.Invoke();
        Changed?.Invoke();
    }
}
