using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using NovaOS.Core;
using static NovaOS.Core.Ui;
using Shapes = System.Windows.Shapes;

namespace NovaOS;

/// <summary>
/// NovaOS 2.0: обзор окон, виртуальные рабочие столы, центр управления,
/// история уведомлений, ночной свет и отслеживание оверлеев.
/// </summary>
public partial class MainWindow
{
    // =====================================================================
    //  Оверлеи (нужно браузеру: его нативное окно прячется под снимок)
    // =====================================================================
    public event Action OverlayChanged;
    bool _ovOpen, _ccOpen;

    /// <summary>Открыто что-то поверх окон: лаунчер, меню, диалог, обзор, центр управления, блокировка.</summary>
    public bool OverlayOpen => _booting || _launcherOpen || _ovOpen || _ccOpen || _dialogTcs != null
                               || (_popupLayer?.Children.Count ?? 0) > 0 || _lock?.Visibility == Visibility.Visible;

    void RaiseOverlay() => OverlayChanged?.Invoke();

    void InitFeatures()
    {
        WM.Changed += () =>
        {
            if (_ovOpen) { LayoutOverview(); RenderDeskStrip(); }
        };
        WM.DesktopsChanged += () =>
        {
            UpdateDeskChip();
            if (_ovOpen) { RenderDeskStrip(); LayoutOverview(); }
        };
        UpdateDeskChip();
    }

    void ApplyFeatureSettings()
    {
        if (_night != null) _night.Visibility = Settings.Current.NightLight ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- Ночной свет ----------
    Border _night;

    UIElement BuildNightLight() => _night = new Border
    {
        Background = B(0xFF, 0x8A, 0x2B, 0x30), IsHitTestVisible = false, Visibility = Visibility.Collapsed
    };

    // =====================================================================
    //  Индикатор рабочего стола в верхней панели
    // =====================================================================
    TextBlock _deskChip;

    UIElement BuildDeskButtons()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(IconBtn("", "Обзор окон  ·  F3", ToggleOverview, 13));
        _deskChip = Txt("", 11.5, Theme.Muted, FontWeights.SemiBold);
        sp.Children.Add(Clickable(_deskChip, ToggleOverview, new Thickness(6, 5, 8, 5), 8, null, null,
            "Рабочие столы  ·  Ctrl+Alt+← / →"));
        return sp;
    }

    void UpdateDeskChip()
    {
        if (_deskChip == null || WM == null) return;
        _deskChip.Text = $"Стол {WM.CurrentDesktop + 1}/{WM.DesktopCount}";
    }

    // =====================================================================
    //  Горячие клавиши новых функций
    // =====================================================================
    bool HandleFeatureKeys(Key key, ModifierKeys mods)
    {
        var ca = ModifierKeys.Control | ModifierKeys.Alt;
        if ((key == Key.F3 && mods == ModifierKeys.None) || (key == Key.Up && mods == ca))
        {
            ToggleOverview();
            return true;
        }
        if ((key == Key.Left || key == Key.Right) && mods == ca)
        {
            WM.SwitchDesktop(WM.CurrentDesktop + (key == Key.Right ? 1 : -1));
            return true;
        }
        if ((key == Key.Left || key == Key.Right) && mods == (ca | ModifierKeys.Shift))
        {
            if (WM.Active is { } a)
            {
                int d = WM.CurrentDesktop + (key == Key.Right ? 1 : -1);
                if (d >= WM.DesktopCount && WM.DesktopCount < WindowManager.MaxDesktops) WM.AddDesktop();
                if (d >= 0 && d < WM.DesktopCount) WM.MoveToDesktop(a, d, follow: true);
            }
            return true;
        }
        if (key == Key.N && mods == ca)
        {
            CloseLauncher();
            Os.Open("nova");
            return true;
        }
        if (key == Key.A && mods == ca)
        {
            ToggleControlCenter();
            return true;
        }
        return false;
    }

    // =====================================================================
    //  Обзор окон
    // =====================================================================
    Grid _ov;
    Canvas _ovCatch;
    StackPanel _ovDesks;
    TextBlock _ovEmpty;
    Border _dockBorder;
    readonly Border _ovDim = new() { Background = B(2, 4, 10, 0xA8), IsHitTestVisible = false };

    UIElement BuildOverviewLayer()
    {
        _ov = new Grid { Visibility = Visibility.Collapsed, Background = Brushes.Transparent, Margin = new Thickness(0, 34, 0, 0) };
        _ov.MouseLeftButtonDown += (s, e) =>
        {
            if (e.OriginalSource == _ov || e.OriginalSource == _ovCatch) CloseOverview(null);
        };
        _ovCatch = new Canvas();
        _ovDesks = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 0, 0)
        };
        _ovEmpty = Txt("На этом рабочем столе нет открытых окон", 16, Theme.Muted);
        _ovEmpty.HorizontalAlignment = HorizontalAlignment.Center;
        _ov.Children.Add(_ovCatch);
        _ov.Children.Add(_ovEmpty);
        _ov.Children.Add(_ovDesks);
        return _ov;
    }

    public void ToggleOverview()
    {
        if (_ovOpen) CloseOverview(null);
        else OpenOverview();
    }

    void OpenOverview()
    {
        if (_booting || _lock.Visibility == Visibility.Visible) return;
        CloseLauncher();
        CloseMenu();
        CloseControlCenter();
        _ovOpen = true;
        RaiseOverlay();
        _ovDim.Width = _windowLayer.ActualWidth;
        _ovDim.Height = _windowLayer.ActualHeight;
        Panel.SetZIndex(_ovDim, 1);
        if (!_windowLayer.Children.Contains(_ovDim)) _windowLayer.Children.Add(_ovDim);
        Anim(_ovDim, OpacityProperty, 1, 260, 0);
        _dockBorder.IsHitTestVisible = false;
        Anim(_dockBorder, OpacityProperty, 0, 200);
        _ov.Visibility = Visibility.Visible;
        RenderDeskStrip();
        LayoutOverview();
    }

    void CloseOverview(OsWindow target)
    {
        if (!_ovOpen) return;
        _ovOpen = false;
        _ovCatch.Children.Clear();
        foreach (var w in WM.Windows)
        {
            if (w.OnScreen) w.ClearOverview();
            else if (!w.IsMinimized) w.ResetOverviewKeepX();
        }
        Anim(_ovDim, OpacityProperty, 0, 260, done: () => _windowLayer.Children.Remove(_ovDim));
        _dockBorder.IsHitTestVisible = true;
        Anim(_dockBorder, OpacityProperty, 1, 260);
        _ov.Visibility = Visibility.Collapsed;
        if (target != null) WM.Activate(target);
        RaiseOverlay();
    }

    void LayoutOverview()
    {
        if (!_ovOpen) return;
        _ovCatch.Children.Clear();
        var wins = WM.Windows.Where(w => w.OnScreen).OrderBy(Canvas.GetLeft).ToList();
        _ovEmpty.Visibility = wins.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (wins.Count == 0) return;

        double LW = _windowLayer.ActualWidth, LH = _windowLayer.ActualHeight;
        double top = 168, bottom = LH - 30, left = 40, right = LW - 40;
        double aw = Math.Max(200, right - left), ah = Math.Max(150, bottom - top);
        int n = wins.Count;
        int cols = Math.Clamp((int)Math.Ceiling(Math.Sqrt(n * aw / ah / 1.5)), 1, n);
        int rows = (int)Math.Ceiling(n / (double)cols);
        double cw = aw / cols, ch = ah / rows;
        var origin = _windowLayer.TranslatePoint(new Point(), _ovCatch);

        for (int i = 0; i < n; i++)
        {
            var w = wins[i];
            int r = i / cols, c = i % cols;
            int inRow = r == rows - 1 ? n - r * cols : cols;
            double cx = left + (cols - inRow) * cw / 2 + c * cw + cw / 2;
            double cy = top + r * ch + ch / 2 - 12;
            double W = w.ActualWidth > 0 ? w.ActualWidth : w.Width, H = w.ActualHeight > 0 ? w.ActualHeight : w.Height;
            double s = Math.Min(1, Math.Min((cw - 40) / W, (ch - 60) / H));
            var off = new Vector(cx - (Canvas.GetLeft(w) + W / 2), cy - (Canvas.GetTop(w) + H / 2));
            w.OverviewTransform(s, off);
            AddCatcher(w, new Rect(origin.X + cx - W * s / 2, origin.Y + cy - H * s / 2, W * s, H * s), s, off);
        }
    }

    /// <summary>Невидимая «ловушка» над уменьшенным окном: клик, наведение, закрытие, перетаскивание на стол.</summary>
    void AddCatcher(OsWindow w, Rect r, double s, Vector baseOff)
    {
        var hl = new Border
        {
            CornerRadius = new CornerRadius(14 * s + 4), BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent, Background = Brushes.Transparent
        };
        var close = new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Theme.Danger,
            Child = Ico("", 9, Brushes.White), HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -9, -9, 0),
            Visibility = Visibility.Hidden, Cursor = Cursors.Hand, ToolTip = "Закрыть окно"
        };
        var drag = new TranslateTransform();
        var g = new Grid { Width = r.Width + 8, Height = r.Height + 8, Cursor = Cursors.Hand, RenderTransform = drag, Children = { hl, close } };
        Canvas.SetLeft(g, r.X - 4);
        Canvas.SetTop(g, r.Y - 4);

        var cap = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        cap.Children.Add(Ico(w.Info.Glyph, 12, B(w.Info.Tint)));
        cap.Children.Add(new Border { Width = 7 });
        cap.Children.Add(Txt(w.Title, 12.5, Theme.Text, FontWeights.SemiBold));
        var capHost = new Border { Child = cap, Width = Math.Max(140, r.Width), IsHitTestVisible = false };
        Canvas.SetLeft(capHost, r.X + r.Width / 2 - capHost.Width / 2);
        Canvas.SetTop(capHost, r.Bottom + 10);

        g.MouseEnter += (o, e) => { hl.BorderBrush = Theme.Accent; close.Visibility = Visibility.Visible; };
        g.MouseLeave += (o, e) => { hl.BorderBrush = Brushes.Transparent; close.Visibility = Visibility.Hidden; };
        close.MouseLeftButtonDown += (o, e) => e.Handled = true;
        close.MouseLeftButtonUp += (o, e) => { e.Handled = true; _ = w.CloseAsync(); };

        Point start = default;
        bool down = false, dragging = false;
        g.MouseLeftButtonDown += (o, e) =>
        {
            if (e.Handled) return;
            down = true;
            dragging = false;
            start = e.GetPosition(Root);
            g.CaptureMouse();
            e.Handled = true;
        };
        g.MouseMove += (o, e) =>
        {
            if (!down) return;
            var d = e.GetPosition(Root) - start;
            if (!dragging && Math.Abs(d.X) + Math.Abs(d.Y) < 8) return;
            dragging = true;
            capHost.Visibility = Visibility.Hidden;
            drag.X = d.X;
            drag.Y = d.Y;
            w.OverviewTransform(s, baseOff + d, 1);
            HighlightDeskUnder(e.GetPosition(Root));
        };
        g.MouseLeftButtonUp += (o, e) =>
        {
            if (!down) return;
            down = false;
            g.ReleaseMouseCapture();
            HighlightDeskUnder(null);
            if (!dragging) { CloseOverview(w); return; }
            int? desk = DeskUnder(e.GetPosition(Root));
            if (desk is int d && d != WM.CurrentDesktop)
            {
                w.ResetTransformInstant();
                WM.MoveToDesktop(w, d);
                Notify("Окно перемещено", $"«{w.Title}» → рабочий стол {d + 1}", "");
            }
            else LayoutOverview();
        };

        _ovCatch.Children.Add(g);
        _ovCatch.Children.Add(capHost);
    }

    int? DeskUnder(Point p)
    {
        foreach (FrameworkElement card in _ovDesks.Children)
        {
            if (card.Tag is not int d) continue;
            var tl = card.TranslatePoint(new Point(), Root);
            if (new Rect(tl, card.RenderSize).Contains(p)) return d;
        }
        return null;
    }

    void HighlightDeskUnder(Point? p)
    {
        int? d = p.HasValue ? DeskUnder(p.Value) : null;
        foreach (FrameworkElement card in _ovDesks.Children)
            if (card.Tag is int i) card.Opacity = d == null || d == i ? 1 : .55;
    }

    void RenderDeskStrip()
    {
        if (!_ovOpen) return;
        _ovDesks.Children.Clear();
        double LW = Math.Max(1, _windowLayer.ActualWidth), LH = Math.Max(1, _windowLayer.ActualHeight);
        double cardW = 172, cardH = cardW * LH / LW, k = cardW / LW;
        var pal = Theme.Palettes[Settings.Current.Wallpaper];

        for (int d = 0; d < WM.DesktopCount; d++)
        {
            bool cur = d == WM.CurrentDesktop;
            var mini = new Canvas
            {
                Width = cardW, Height = cardH, ClipToBounds = true,
                Background = new LinearGradientBrush(pal.Bg1, Mix(pal.Bg2, pal.A1, .35), 45)
            };
            foreach (var w in WM.OnDesktop(d).Where(x => !x.IsMinimized).OrderBy(Panel.GetZIndex))
            {
                var rect = new Border
                {
                    Width = Math.Max(8, w.ActualWidth * k), Height = Math.Max(6, w.ActualHeight * k),
                    CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1),
                    Background = B(WithAlpha(Mix(w.Info.Tint, Colors.Black, .55), 0xE8)),
                    BorderBrush = B(WithAlpha(w.Info.Tint, 0xC0)),
                    Child = Ico(w.Info.Glyph, Math.Clamp(w.ActualHeight * k / 3, 7, 14), Brushes.White)
                };
                Canvas.SetLeft(rect, Canvas.GetLeft(w) * k);
                Canvas.SetTop(rect, Canvas.GetTop(w) * k);
                mini.Children.Add(rect);
            }
            var frame = new Border
            {
                BorderThickness = new Thickness(2), BorderBrush = cur ? Theme.Accent : Theme.Border,
                CornerRadius = new CornerRadius(10), Child = mini, Effect = cur ? AccentGlow(18, .6) : null
            };
            mini.Clip = new RectangleGeometry(new Rect(0, 0, cardW, cardH), 8, 8);
            var label = Txt($"Рабочий стол {d + 1}", 12, cur ? Theme.Text : Theme.Muted, cur ? FontWeights.SemiBold : FontWeights.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 7, 0, 0);

            int dd = d;
            var card = new Grid { Margin = new Thickness(8, 0, 8, 0), Tag = d, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            card.Children.Add(new StackPanel { Children = { frame, label } });
            if (WM.DesktopCount > 1)
            {
                var del = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = B(0x30, 0x34, 0x44),
                    BorderBrush = Theme.Border, BorderThickness = new Thickness(1), Child = Ico("", 8, Brushes.White),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -8, -8, 0), Visibility = Visibility.Hidden, ToolTip = "Удалить рабочий стол (окна переедут на соседний)"
                };
                del.MouseLeftButtonDown += (o, e) => e.Handled = true;
                del.MouseLeftButtonUp += (o, e) => { e.Handled = true; WM.RemoveDesktop(dd); };
                card.Children.Add(del);
                card.MouseEnter += (o, e) => del.Visibility = Visibility.Visible;
                card.MouseLeave += (o, e) => del.Visibility = Visibility.Hidden;
            }
            card.MouseLeftButtonDown += (o, e) => e.Handled = true;
            card.MouseLeftButtonUp += (o, e) =>
            {
                e.Handled = true;
                if (dd != WM.CurrentDesktop) WM.SwitchDesktop(dd);
            };
            _ovDesks.Children.Add(card);
        }

        if (WM.DesktopCount < WindowManager.MaxDesktops)
        {
            var plus = new Border
            {
                Width = cardH * .9, Height = cardH, CornerRadius = new CornerRadius(10), Margin = new Thickness(8, 0, 8, 0),
                BorderThickness = new Thickness(1.5), BorderBrush = Theme.Border, Background = B(255, 255, 255, 0x0A),
                Child = Ico("", 18, Theme.Muted), VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand,
                ToolTip = "Новый рабочий стол"
            };
            plus.MouseEnter += (o, e) => plus.BorderBrush = Theme.Accent;
            plus.MouseLeave += (o, e) => plus.BorderBrush = Theme.Border;
            plus.MouseLeftButtonDown += (o, e) => e.Handled = true;
            plus.MouseLeftButtonUp += (o, e) => { e.Handled = true; WM.AddDesktop(); };
            _ovDesks.Children.Add(plus);
        }
    }

    // =====================================================================
    //  Центр управления и уведомлений
    // =====================================================================
    record NoteItem(string Title, string Text, string Glyph, DateTime Time);
    readonly List<NoteItem> _notes = new();
    int _unread;
    Border _bellDot;
    TextBlock _wifiIcon, _volIcon, _ccVolIcon;
    Grid _ccLayer;
    Border _ccPanel;
    StackPanel _ccNotes;
    UniformGrid _ccTiles;
    FrameworkElement _ccVolRow, _ccBrightRow;
    Action<double> _setVol, _setBright;

    /// <summary>Записать уведомление в историю. Возвращает false, если всплывашку показывать не нужно.</summary>
    bool RecordNotification(string title, string text, string glyph)
    {
        _notes.Insert(0, new NoteItem(title, text, glyph, DateTime.Now));
        if (_notes.Count > 60) _notes.RemoveAt(_notes.Count - 1);
        if (_ccOpen) RenderNotes();
        else _unread++;
        UpdateStatusCluster();
        bool quiet = Settings.Current.DoNotDisturb && App.Started;
        if (!quiet) Sound.Play("notify");
        return !quiet;
    }

    UIElement BuildStatusCluster()
    {
        _wifiIcon = Ico("", 13, Theme.Muted);
        _volIcon = Ico("", 13, Theme.Muted);
        var bell = Ico("", 13, Theme.Muted);
        _bellDot = new Border
        {
            Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = Theme.Accent,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -2, -4, 0), Visibility = Visibility.Collapsed, Effect = AccentGlow(6, 1)
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(_wifiIcon);
        sp.Children.Add(new Border { Width = 12 });
        sp.Children.Add(_volIcon);
        sp.Children.Add(new Border { Width = 12 });
        sp.Children.Add(new Grid { Children = { bell, _bellDot } });
        SysInfo.Updated += UpdateStatusCluster;
        UpdateStatusCluster();
        return Clickable(sp, ToggleControlCenter, new Thickness(10, 5, 10, 5), 8, null, null, "Центр управления  ·  Ctrl+Alt+A");
    }

    static bool NetworkUp()
    {
        try { return NetworkInterface.GetIsNetworkAvailable(); } catch { return false; }
    }

    void UpdateStatusCluster()
    {
        if (_wifiIcon == null) return;
        _wifiIcon.Opacity = NetworkUp() ? 1 : .35;
        bool muted = AudioControl.Muted;
        _volIcon.Text = muted ? "" : "";
        if (_ccVolIcon != null) _ccVolIcon.Text = _volIcon.Text;
        _bellDot.Visibility = _unread > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    UIElement BuildControlCenter()
    {
        _ccLayer = new Grid { Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
        _ccLayer.MouseDown += (s, e) => { if (e.OriginalSource == _ccLayer) CloseControlCenter(); };

        var content = new StackPanel();

        // Шапка: пользователь и быстрые кнопки
        var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var who = new StackPanel { Orientation = Orientation.Horizontal };
        var initial = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var userName = Txt("", 14, Theme.Text, FontWeights.SemiBold);
        who.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Child = initial,
            Background = new LinearGradientBrush(Theme.Accent.Color, Color.FromRgb(0x7B, 0x2F, 0xF7), 45), Margin = new Thickness(0, 0, 10, 0)
        });
        who.Children.Add(userName);
        _ccLayer.IsVisibleChanged += (s, e) =>
        {
            userName.Text = Settings.Current.User;
            initial.Text = Settings.Current.User.Length > 0 ? Settings.Current.User[..1].ToUpper() : "?";
        };
        head.Children.Add(who);
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        btns.Children.Add(IconBtn("", "Параметры", () => { CloseControlCenter(); Os.Open("settings"); }, 14));
        btns.Children.Add(IconBtn("", "Заблокировать", () => { CloseControlCenter(); ShowLock(); }, 14));
        btns.Children.Add(IconBtn("", "Питание", () => { CloseControlCenter(); PowerMenu(); }, 14));
        Grid.SetColumn(btns, 1);
        head.Children.Add(btns);
        content.Children.Add(head);

        // Плитки-переключатели
        _ccTiles = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 8) };
        content.Children.Add(_ccTiles);

        // Громкость и яркость
        _ccVolRow = SliderRow("", v =>
        {
            AudioControl.Volume = v;
            if (v > 0 && AudioControl.Muted) AudioControl.Muted = false;
            UpdateStatusCluster();
        }, null, () => { AudioControl.Muted = !AudioControl.Muted; UpdateStatusCluster(); }, out _setVol, out _ccVolIcon, "Громкость Windows · щелчок по значку — без звука");
        content.Children.Add(_ccVolRow);
        _ccBrightRow = SliderRow("", v => Brightness.Set((int)Math.Round(v * 100)), () => Brightness.Flush(), null, out _setBright, out _, "Яркость экрана");
        content.Children.Add(_ccBrightRow);

        // Уведомления
        var nh = new Grid { Margin = new Thickness(0, 14, 0, 8) };
        nh.Children.Add(Txt("УВЕДОМЛЕНИЯ", 11, Theme.Muted, FontWeights.SemiBold));
        var clear = Clickable(Txt("Очистить", 12, Theme.Accent), () => { _notes.Clear(); RenderNotes(); }, new Thickness(8, 3, 8, 3), 6);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        nh.Children.Add(clear);
        content.Children.Add(nh);
        _ccNotes = new StackPanel();
        content.Children.Add(new ScrollViewer { Content = _ccNotes, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        _ccPanel = new Border
        {
            Width = 390, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 42, 12, 0), Background = Theme.GlassStrong, BorderBrush = Theme.AccentSoft,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22), Padding = new Thickness(16),
            Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = .65 },
            Child = content, RenderTransform = new TranslateTransform()
        };
        _ccLayer.Children.Add(_ccPanel);
        return _ccLayer;
    }

    /// <summary>Строка с ползунком: значок, дорожка с неоновой заливкой, проценты.</summary>
    static Grid SliderRow(string glyph, Action<double> changed, Action released, Action iconClick,
                          out Action<double> setter, out TextBlock iconOut, string tip)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 4), ToolTip = tip };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        var icon = Ico(glyph, 15, Theme.Text);
        iconOut = icon;
        g.Children.Add(iconClick != null ? Clickable(icon, iconClick, new Thickness(6), 8) : new Border { Child = icon, Padding = new Thickness(6) });

        var track = new Grid { Height = 28, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(8, 0, 8, 0) };
        var rail = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = B(255, 255, 255, 0x1C), VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border
        {
            Height = 6, CornerRadius = new CornerRadius(3), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, Effect = AccentGlow(8, .7)
        };
        var knobT = new TranslateTransform();
        var knob = new Shapes.Ellipse
        {
            Width = 16, Height = 16, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, RenderTransform = knobT,
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = .6 }
        };
        track.Children.Add(rail);
        track.Children.Add(fill);
        track.Children.Add(knob);
        Grid.SetColumn(track, 1);
        g.Children.Add(track);
        var pct = Txt("", 12, Theme.Muted);
        pct.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(pct, 2);
        g.Children.Add(pct);

        double val = 0;
        void Show(double v)
        {
            val = Math.Clamp(v, 0, 1);
            double w = Math.Max(0, track.ActualWidth);
            fill.Width = w * val;
            knobT.X = Math.Clamp(w * val - 8, 0, Math.Max(0, w - 16));
            pct.Text = $"{val * 100:0}%";
        }
        track.SizeChanged += (s, e) => Show(val);
        bool drag = false;
        void FromMouse(MouseEventArgs e)
        {
            Show(e.GetPosition(track).X / Math.Max(1, track.ActualWidth));
            changed(val);
        }
        track.MouseLeftButtonDown += (s, e) => { drag = true; track.CaptureMouse(); FromMouse(e); e.Handled = true; };
        track.MouseMove += (s, e) => { if (drag) FromMouse(e); };
        track.MouseLeftButtonUp += (s, e) =>
        {
            if (!drag) return;
            drag = false;
            track.ReleaseMouseCapture();
            released?.Invoke();
        };
        track.MouseWheel += (s, e) =>
        {
            Show(val + (e.Delta > 0 ? .05 : -.05));
            changed(val);
            released?.Invoke();
        };
        setter = Show;
        return g;
    }

    void RenderTiles()
    {
        var s = Settings.Current;
        _ccTiles.Children.Clear();
        bool net = NetworkUp();
        AddTile("", false, "Сеть", net ? "Подключено" : "Нет сети", net, null);
        AddTile("", false, "Не беспокоить", s.DoNotDisturb ? "Включено" : "Выключено", s.DoNotDisturb, () =>
        {
            s.DoNotDisturb = !s.DoNotDisturb;
            Settings.Save();
            RenderTiles();
        });
        AddTile("☾", true, "Ночной свет", s.NightLight ? "Тёплый экран" : "Выключено", s.NightLight, () =>
        {
            s.NightLight = !s.NightLight;
            ApplyFeatureSettings();
            Settings.Save();
            RenderTiles();
        });
        AddTile("", false, "Звуки системы", s.Sounds ? "Включены" : "Выключены", s.Sounds, () =>
        {
            s.Sounds = !s.Sounds;
            Settings.Save();
            Sound.Play("tap");
            RenderTiles();
        });
        AddTile("", false, "Живые обои", s.AnimatedBg ? "Анимация" : "Статика", s.AnimatedBg, () =>
        {
            s.AnimatedBg = !s.AnimatedBg;
            ApplySettings();
            RenderTiles();
        });
        AddTile("", false, "Полный экран", _fullscreen ? "Включён" : "В окне", _fullscreen, () =>
        {
            ToggleFullscreen();
            RenderTiles();
        });
    }

    void AddTile(string glyph, bool textGlyph, string name, string state, bool on, Action click)
    {
        var fg = on ? Theme.OnAccent : Theme.Text;
        var icon = textGlyph
            ? new TextBlock { Text = glyph, FontSize = 17, Foreground = fg }
            : new TextBlock { Text = glyph, FontFamily = Theme.IconFont, FontSize = 16, Foreground = fg };
        var sp = new StackPanel { Children = { icon } };
        var n = Txt(name, 12, fg, FontWeights.SemiBold);
        n.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(n);
        var st = Txt(state, 11, on ? fg : Theme.Muted);
        st.Opacity = on ? .8 : 1;
        sp.Children.Add(st);
        var tile = Clickable(sp, click, new Thickness(12, 10, 10, 10), 14, on ? Theme.Accent : Theme.Card, on ? null : Theme.Hover);
        tile.Margin = new Thickness(4);
        tile.BorderThickness = new Thickness(1);
        tile.BorderBrush = on ? Brushes.Transparent : Theme.BorderSoft;
        if (on) tile.Effect = AccentGlow(16, .45);
        if (click == null) tile.Cursor = Cursors.Arrow;
        _ccTiles.Children.Add(tile);
    }

    void RenderNotes()
    {
        _ccNotes.Children.Clear();
        if (_notes.Count == 0)
        {
            var t = Txt("Нет уведомлений", 13, Theme.Muted);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 12, 0, 10);
            _ccNotes.Children.Add(t);
            return;
        }
        foreach (var n in _notes)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Background = Theme.AccentFaint,
                Child = Ico(n.Glyph ?? "", 13, Theme.Accent), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left
            });
            var head = new Grid();
            head.Children.Add(Txt(n.Title, 13, Theme.Text, FontWeights.SemiBold));
            var time = Txt(Ago(n.Time), 11, Theme.Muted);
            time.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(time);
            var texts = new StackPanel { Children = { head, Para(n.Text, 12) } };
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);
            _ccNotes.Children.Add(new Border
            {
                Child = g, Background = Theme.Card, CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6)
            });
        }
    }

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        return d.TotalMinutes < 1 ? "сейчас" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} мин назад" : t.ToString("HH:mm");
    }

    public void ToggleControlCenter()
    {
        if (_ccOpen) CloseControlCenter();
        else OpenControlCenter();
    }

    void OpenControlCenter()
    {
        if (_booting || _lock.Visibility == Visibility.Visible) return;
        CloseLauncher();
        CloseMenu();
        if (_ovOpen) CloseOverview(null);
        _ccOpen = true;
        _unread = 0;
        UpdateStatusCluster();
        RenderTiles();
        RenderNotes();

        var vol = AudioControl.Volume;
        _ccVolRow.Visibility = vol == null ? Visibility.Collapsed : Visibility.Visible;
        if (vol != null) _setVol(vol.Value);
        var br = Brightness.Get();
        _ccBrightRow.Visibility = br == null ? Visibility.Collapsed : Visibility.Visible;
        if (br != null) _setBright(br.Value / 100.0);

        _ccLayer.Visibility = Visibility.Visible;
        _ccPanel.Opacity = 0;
        Anim(_ccPanel, OpacityProperty, 1, 200);
        Anim((TranslateTransform)_ccPanel.RenderTransform, TranslateTransform.YProperty, 0, 280, -18);
        RaiseOverlay();
    }

    void CloseControlCenter()
    {
        if (!_ccOpen) return;
        _ccOpen = false;
        Brightness.Flush();
        Anim(_ccPanel, OpacityProperty, 0, 150, done: () => _ccLayer.Visibility = Visibility.Collapsed);
        RaiseOverlay();
    }
}
