using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using NovaOS.Core;
using static NovaOS.Core.Ui;
using Shapes = System.Windows.Shapes;

namespace NovaOS;

/// <summary>Оболочка NovaOS: всё, что не является отдельным приложением.</summary>
public partial class MainWindow : Window
{
    public static MainWindow Shell { get; private set; }
    public WindowManager WM { get; private set; }

    static readonly CultureInfo Ru = new("ru-RU");
    const string QuickNotePath = "/Документы/Быстрая заметка.txt";

    // Слои
    Grid _work;
    AuroraBackground _aurora;
    Canvas _windowLayer;
    readonly BlurEffect _blur = new() { Radius = 0, KernelType = KernelType.Gaussian };

    // Рабочий стол
    WrapPanel _desktopIcons;
    Border _selectedIcon;
    TextBlock _wClock, _wDate, _wGreet, _wUptime;
    Ring _ringCpu, _ringRam;

    // Верхняя панель и док
    TextBlock _clock, _activeName, _cpuText, _ramText, _batText;
    StackPanel _batPanel, _dockItems;

    // Лаунчер
    Grid _launcher;
    StackPanel _launcherCol, _launcherResults;
    TextBox _search;
    TextBlock _searchPh, _launcherGreet;
    WrapPanel _launcherApps;
    readonly List<Action> _launcherActions = new();
    bool _launcherOpen;

    // Оверлеи
    Canvas _popupLayer;
    StackPanel _toasts;
    Grid _dialogLayer;
    TaskCompletionSource<int> _dialogTcs;
    Grid _lock;
    TextBlock _lockTime, _lockDate;
    Grid _boot;
    StackPanel _bootLog;
    Border _bootBar;
    TextBlock _bootTitle;

    DateTime _altF4At;
    bool _booting = true, _allowClose, _firstUnlock = true, _fullscreen = true, _unlocking;

    public MainWindow()
    {
        App.Trace("создание окна…");
        InitializeComponent();
        Shell = this;
        Os.Shell = this;

        Profiles.Load();
        Vfs.Load();
        Settings.Load();
        Settings.Current.User = Profiles.Current.Name;
        BuildUi();
        InitFeatures();
        AppRegistry.LoadModules();
        AppRegistry.Changed += RenderDock;
        ApplySettings();

        SysInfo.Updated += OnSysUpdate;
        SysInfo.Start();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (s, e) => Tick();
        timer.Start();
        Tick();

        Vfs.Changed += RenderDesktopIcons;
        Theme.AccentChanged += () => { WM.RefreshActive(); RenderDock(); };
        PreviewKeyDown += OnKey;
        Closing += (s, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            // Alt+F4 закрывает окно внутри NovaOS, а не всю систему
            if ((DateTime.Now - _altF4At).TotalMilliseconds < 800) return;
            PowerOff();
        };
        Loaded += (s, e) =>
        {
            App.Trace("окно показано, загрузка оболочки…");
            // Вывести окно поверх терминала, из которого запустили
            Activate();
            Topmost = true;
            Topmost = false;
            RunBoot(ShowLock);
            App.Started = true;
            App.Trace("готово. Выход: кнопка питания справа вверху → «Выключить».");
        };
        App.Trace("оболочка построена");
    }

    // =====================================================================
    //  Построение интерфейса
    // =====================================================================
    void BuildUi()
    {
        Root.Children.Clear();

        _work = new Grid();
        _aurora = new AuroraBackground();
        _work.Children.Add(_aurora);

        var desk = new Grid { Margin = new Thickness(0, 34, 0, 0), Background = Brushes.Transparent };
        _desktopIcons = new WrapPanel
        {
            Orientation = Orientation.Vertical, Margin = new Thickness(14, 14, 0, WindowManager.DockReserve),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        desk.Children.Add(_desktopIcons);
        desk.Children.Add(BuildWidgets());
        desk.MouseLeftButtonDown += (s, e) => SelectIcon(null);
        desk.MouseRightButtonUp += (s, e) =>
        {
            if (e.OriginalSource == desk || e.OriginalSource == _desktopIcons) DesktopMenu();
        };
        _work.Children.Add(desk);

        _windowLayer = new Canvas { Margin = new Thickness(0, 34, 0, 0), ClipToBounds = true };
        _work.Children.Add(_windowLayer);
        WM = new WindowManager(_windowLayer);
        WM.Changed += () => { RenderDock(); UpdateActiveName(); };

        Root.Children.Add(_work);
        Root.Children.Add(BuildTopBar());
        Root.Children.Add(BuildDock());
        Root.Children.Add(BuildLauncher());
        Root.Children.Add(BuildOverviewLayer());

        _popupLayer = new Canvas();
        _popupLayer.MouseDown += (s, e) => { if (e.OriginalSource == _popupLayer) CloseMenu(); };
        Root.Children.Add(_popupLayer);

        _toasts = new StackPanel
        {
            Width = 340, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 46, 16, 0)
        };
        Root.Children.Add(_toasts);
        Root.Children.Add(BuildControlCenter());

        _dialogLayer = new Grid { Visibility = Visibility.Collapsed, Background = B(0, 0, 0, 0x90) };
        Root.Children.Add(_dialogLayer);

        Root.Children.Add(BuildLock());
        Root.Children.Add(BuildNightLight());
        Root.Children.Add(BuildBoot());

        RenderDesktopIcons();
        RenderDock();
    }

    public void ApplySettings()
    {
        var s = Settings.Current;
        Theme.SetAccent(Theme.Parse(s.Accent));
        _aurora.SetPalette(Theme.Palettes[Math.Clamp(s.Wallpaper, 0, Theme.Palettes.Length - 1)]);
        _aurora.SetAnimated(s.AnimatedBg);
        RenderLockUsers();
        ApplyFeatureSettings();
        Settings.Save();
    }

    // ---------- Верхняя панель ----------
    UIElement BuildTopBar()
    {
        var bar = new Grid
        {
            Height = 34, VerticalAlignment = VerticalAlignment.Top,
            Background = new LinearGradientBrush(C(4, 6, 12, 0xE8), C(4, 6, 12, 0x99), 90)
        };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());

        var logo = new StackPanel { Orientation = Orientation.Horizontal };
        logo.Children.Add(new TextBlock
        {
            Text = "◆", Foreground = Theme.Accent, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0), Effect = AccentGlow(10, 1)
        });
        logo.Children.Add(Txt("NOVA", 12.5, Theme.Text, FontWeights.Bold));
        _activeName = Txt("Рабочий стол", 12.5, Theme.Muted, FontWeights.SemiBold);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
        left.Children.Add(Clickable(logo, ToggleLauncher, new Thickness(12, 5, 12, 5), 8, null, null, "Лаунчер (Ctrl+Space)"));
        left.Children.Add(BuildDeskButtons());
        left.Children.Add(new Border { Width = 1, Height = 14, Background = Theme.Border, Margin = new Thickness(4, 0, 12, 0) });
        left.Children.Add(_activeName);
        bar.Children.Add(left);

        _clock = Txt("", 13, Theme.Text, FontWeights.SemiBold);
        var clockBtn = Clickable(_clock, ToggleLauncher, new Thickness(12, 5, 12, 5));
        clockBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(clockBtn, 1);
        bar.Children.Add(clockBtn);

        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
        _cpuText = Txt("ЦП —", 11.5, Theme.Muted, FontWeights.SemiBold);
        _ramText = Txt("ОЗУ —", 11.5, Theme.Muted, FontWeights.SemiBold);
        right.Children.Add(Clickable(StatChip(_cpuText), () => Os.Open("monitor"), new Thickness(8, 5, 8, 5), 8, null, null, "Монитор системы"));
        right.Children.Add(Clickable(StatChip(_ramText), () => Os.Open("monitor"), new Thickness(8, 5, 8, 5), 8, null, null, "Монитор системы"));
        _batText = Txt("", 11.5, Theme.Muted, FontWeights.SemiBold);
        _batPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), Visibility = Visibility.Collapsed };
        _batPanel.Children.Add(Ico("", 13, Theme.Muted));
        _batPanel.Children.Add(new Border { Width = 6 });
        _batPanel.Children.Add(_batText);
        right.Children.Add(_batPanel);
        right.Children.Add(BuildStatusCluster());
        right.Children.Add(IconBtn("", "Питание", PowerMenu, 13));
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);
        return bar;
    }

    static UIElement StatChip(TextBlock tb)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new Shapes.Ellipse
        {
            Width = 6, Height = 6, Fill = Theme.Accent, Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center, Effect = AccentGlow(8, 1)
        });
        sp.Children.Add(tb);
        return sp;
    }

    void UpdateActiveName() => _activeName.Text = WM.Active?.Title ?? "Рабочий стол";

    // ---------- Виджеты рабочего стола ----------
    UIElement BuildWidgets()
    {
        var col = new StackPanel
        {
            Width = 300, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 18, 22, 0)
        };

        _wGreet = Txt("", 13, Theme.Accent, FontWeights.SemiBold);
        _wClock = new TextBlock { FontSize = 64, FontWeight = FontWeights.Light, Foreground = Theme.Text, FontFamily = Theme.Display, Margin = new Thickness(0, -4, 0, -6) };
        _wDate = Txt("", 15, Theme.Muted);
        col.Children.Add(Card(new StackPanel { Children = { _wGreet, _wClock, _wDate } }, 22));

        _ringCpu = new Ring("ЦП");
        _ringRam = new Ring("ОЗУ");
        var rings = new UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 10) };
        rings.Children.Add(_ringCpu);
        rings.Children.Add(_ringRam);
        _wUptime = Txt("", 12, Theme.Muted);
        var sys = Card(new StackPanel { Children = { Txt("СИСТЕМА", 11, Theme.Muted, FontWeights.SemiBold), rings, _wUptime } }, 22);
        sys.Cursor = Cursors.Hand;
        sys.MouseLeftButtonUp += (s, e) => Os.Open("monitor");
        col.Children.Add(sys);

        var note = _quickNote = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 104,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top,
            Text = Vfs.Read(QuickNotePath) ?? "", Margin = new Thickness(0, 10, 0, 0)
        };
        note.LostKeyboardFocus += (s, e) =>
        {
            if ((Vfs.Read(QuickNotePath) ?? "") != note.Text)
                try { Vfs.Write(QuickNotePath, note.Text); } catch { /* папку удалили */ }
        };
        col.Children.Add(Card(new StackPanel { Children = { Txt("БЫСТРАЯ ЗАМЕТКА", 11, Theme.Muted, FontWeights.SemiBold), note } }, 22));
        return col;
    }

    // ---------- Значки рабочего стола ----------
    void RenderDesktopIcons()
    {
        _desktopIcons.Children.Clear();
        _selectedIcon = null;
        AddDesktopIcon("", "Мои файлы", Theme.Accent.Color, () => Os.Open("files", "/"), null);
        foreach (var n in Vfs.List(Vfs.Desktop))
        {
            var p = Vfs.Join(Vfs.Desktop, n.Name);
            AddDesktopIcon(Vfs.GlyphFor(n), n.Name, Vfs.TintFor(n), () => Os.OpenFile(p), p);
        }
    }

    void AddDesktopIcon(string glyph, string name, Color tint, Action open, string path)
    {
        var icon = Ico(glyph, 30, B(tint));
        icon.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Color = tint, Opacity = .55 };
        var label = new TextBlock
        {
            Text = name, Foreground = Brushes.White, FontSize = 12, TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 34, TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 7, 0, 0),
            Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = .9 }
        };
        var b = new Border
        {
            Width = 92, Height = 98, Padding = new Thickness(6, 12, 6, 6), CornerRadius = new CornerRadius(12),
            Margin = new Thickness(2), Background = Brushes.Transparent, BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent, Child = new StackPanel { Children = { icon, label } }
        };
        b.MouseEnter += (s, e) => { if (b != _selectedIcon) b.Background = Theme.Hover; };
        b.MouseLeave += (s, e) => { if (b != _selectedIcon) b.Background = Brushes.Transparent; };
        b.MouseLeftButtonDown += (s, e) =>
        {
            SelectIcon(b);
            if (e.ClickCount == 2) open();
            e.Handled = true;
        };
        if (path != null)
            b.MouseRightButtonUp += (s, e) =>
            {
                SelectIcon(b);
                e.Handled = true;
                ShowMenu(Os.FileMenu(path));
            };
        _desktopIcons.Children.Add(b);
    }

    void SelectIcon(Border b)
    {
        if (_selectedIcon != null)
        {
            _selectedIcon.Background = Brushes.Transparent;
            _selectedIcon.BorderBrush = Brushes.Transparent;
        }
        _selectedIcon = b;
        if (b != null)
        {
            b.Background = Theme.AccentFaint;
            b.BorderBrush = Theme.AccentSoft;
        }
    }

    void DesktopMenu() => ShowMenu(new[]
    {
        new MenuEntry("", "Новая папка", () => Vfs.Mkdir(Vfs.Join(Vfs.Desktop, Vfs.Unique(Vfs.Desktop, "Новая папка")))),
        new MenuEntry("", "Новый текстовый файл", () =>
        {
            var p = Vfs.Join(Vfs.Desktop, Vfs.Unique(Vfs.Desktop, "Новый документ", ".txt"));
            Vfs.Write(p, "");
            Os.OpenFile(p);
        }),
        new MenuEntry("", "Импорт из Windows…", () => Os.ImportFromWindows(Vfs.Desktop)),
        null,
        new MenuEntry("", "Терминал", () => Os.Open("terminal")),
        new MenuEntry("", "Обои и оформление", () => Os.Open("settings")),
        new MenuEntry("", "Обновить", RenderDesktopIcons),
    });

    // ---------- Док ----------
    UIElement BuildDock()
    {
        _dockItems = new StackPanel { Orientation = Orientation.Horizontal };
        return _dockBorder = new Border
        {
            CornerRadius = new CornerRadius(22), Background = B(0x0A, 0x0D, 0x18, 0xD8),
            BorderBrush = Theme.Border, BorderThickness = new Thickness(1), Padding = new Thickness(10, 9, 10, 4),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 12),
            Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 0, Opacity = .6 },
            Child = _dockItems
        };
    }

    void RenderDock()
    {
        if (_dockItems == null || WM == null) return;
        _dockItems.Children.Clear();

        // Кнопка лаунчера: сетка 2×2 из «кубиков»
        var grid = new UniformGrid { Rows = 2, Columns = 2, Width = 18, Height = 18 };
        for (int i = 0; i < 4; i++)
            grid.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Brushes.White, Margin = new Thickness(1.5), Opacity = i == 1 ? .55 : 1 });
        _dockItems.Children.Add(DockItem(grid, Theme.Accent.Color, "Лаунчер  ·  Ctrl+Space", false, _launcherOpen, ToggleLauncher));
        _dockItems.Children.Add(new Border { Width = 1, Height = 32, Background = Theme.Border, Margin = new Thickness(6, 0, 6, 9) });

        var ids = AppRegistry.DockApps.ToList();
        foreach (var w in WM.Windows)
            if (!ids.Contains(w.Info.Id)) ids.Add(w.Info.Id);

        foreach (var id in ids)
        {
            var info = AppRegistry.Get(id);
            var wins = WM.Of(id).ToList();
            bool active = wins.Any(w => w == WM.Active);
            _dockItems.Children.Add(DockItem(Ico(info.Glyph, 20, Brushes.White), info.Tint, info.Name, wins.Count > 0, active, () =>
            {
                if (wins.Count == 0) Os.Open(id);
                else if (active) WM.Minimize(WM.Active);
                else WM.Activate(wins.Last());
            }));
        }
    }

    static UIElement DockItem(UIElement content, Color tint, string tip, bool running, bool active, Action click)
    {
        var scale = new ScaleTransform(1, 1);
        var tile = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(14), Background = TileBrush(tint),
            BorderBrush = B(255, 255, 255, 0x30), BorderThickness = new Thickness(1), Child = content,
            RenderTransform = scale, RenderTransformOrigin = new Point(.5, 1)
        };
        if (active) tile.Effect = new DropShadowEffect { Color = tint, BlurRadius = 18, ShadowDepth = 0, Opacity = .7 };
        var dot = new Border
        {
            Height = 4, Width = active ? 16 : 5, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 5, 0, 0),
            Background = active ? Theme.Accent : Theme.Muted, HorizontalAlignment = HorizontalAlignment.Center,
            Visibility = running || active ? Visibility.Visible : Visibility.Hidden
        };
        var sp = new StackPanel { Margin = new Thickness(4, 0, 4, 0), Background = Brushes.Transparent, ToolTip = tip, Children = { tile, dot } };
        ToolTipService.SetPlacement(sp, PlacementMode.Top);
        ToolTipService.SetInitialShowDelay(sp, 250);
        sp.MouseEnter += (s, e) =>
        {
            Anim(scale, ScaleTransform.ScaleXProperty, 1.2, 180, ease: new BackEase { Amplitude = .5, EasingMode = EasingMode.EaseOut });
            Anim(scale, ScaleTransform.ScaleYProperty, 1.2, 180, ease: new BackEase { Amplitude = .5, EasingMode = EasingMode.EaseOut });
        };
        sp.MouseLeave += (s, e) =>
        {
            Anim(scale, ScaleTransform.ScaleXProperty, 1, 180);
            Anim(scale, ScaleTransform.ScaleYProperty, 1, 180);
        };
        sp.MouseLeftButtonUp += (s, e) => click();
        return sp;
    }

    // =====================================================================
    //  Лаунчер
    // =====================================================================
    UIElement BuildLauncher()
    {
        _launcher = new Grid { Visibility = Visibility.Collapsed, Background = B(3, 5, 12, 0xA8), Opacity = 0 };
        _launcherCol = new StackPanel
        {
            Width = 780, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 90, 0, 0),
            RenderTransformOrigin = new Point(.5, 0), RenderTransform = new ScaleTransform(1, 1)
        };
        _launcher.MouseLeftButtonDown += (s, e) =>
        {
            if (e.OriginalSource == _launcher || e.OriginalSource == _launcherCol) CloseLauncher();
        };

        _launcherGreet = new TextBlock
        {
            FontSize = 30, FontWeight = FontWeights.Light, Foreground = Theme.Text, FontFamily = Theme.Display,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var sub = Txt("Что запустим?", 14, Theme.Muted);
        sub.HorizontalAlignment = HorizontalAlignment.Center;

        _search = new TextBox { FontSize = 18, Padding = new Thickness(50, 14, 16, 14), Background = B(255, 255, 255, 0x12) };
        _searchPh = new TextBlock
        {
            Text = "Приложения, файлы или пример: (2+3)*sqrt(16)", Foreground = Theme.Muted, FontSize = 17,
            Margin = new Thickness(52, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
        var sIcon = Ico("", 18, Theme.Accent);
        sIcon.HorizontalAlignment = HorizontalAlignment.Left;
        sIcon.Margin = new Thickness(18, 0, 0, 0);
        sIcon.IsHitTestVisible = false;
        _search.TextChanged += (s, e) => RenderLauncher();
        _search.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter && _launcherActions.Count > 0)
            {
                e.Handled = true;
                var act = _launcherActions[0];
                CloseLauncher();
                act();
            }
            else if (e.Key == Key.Escape) { e.Handled = true; CloseLauncher(); }
        };

        _launcherApps = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        _launcherResults = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var hint = Txt("Enter — открыть первое  ·  Esc — закрыть  ·  Ctrl+Alt+T — терминал", 12, Theme.Muted);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.Margin = new Thickness(0, 22, 0, 0);

        _launcherCol.Children.Add(_launcherGreet);
        _launcherCol.Children.Add(sub);
        _launcherCol.Children.Add(new Grid { Margin = new Thickness(0, 26, 0, 24), Children = { _search, _searchPh, sIcon } });
        _launcherCol.Children.Add(_launcherResults);
        _launcherCol.Children.Add(_launcherApps);
        _launcherCol.Children.Add(hint);
        _launcher.Children.Add(_launcherCol);
        return _launcher;
    }

    void RenderLauncher()
    {
        var q = _search.Text.Trim();
        _searchPh.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _launcherActions.Clear();
        _launcherApps.Children.Clear();
        _launcherResults.Children.Clear();

        // Вычисления прямо в строке поиска
        if (q.Any(char.IsDigit) && MathEval.TryEval(q, out var v))
        {
            var res = MathEval.Format(v);
            Action copy = () =>
            {
                try { Clipboard.SetText(res); } catch { /* буфер занят */ }
                Notify("Скопировано", $"{q} = {res}", "");
            };
            _launcherActions.Add(copy);
            _launcherResults.Children.Add(ResultRow("", "= " + res, "Enter — скопировать результат", copy, true));
        }

        // Приложения
        foreach (var a in AppRegistry.Available.Where(a =>
                     (q.Length == 0 || a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase))))
        {
            var id = a.Id;
            Action open = () => Os.Open(id);
            _launcherActions.Add(open);
            var tile = new Border
            {
                Width = 56, Height = 56, CornerRadius = new CornerRadius(17), Background = TileBrush(a.Tint),
                BorderBrush = B(255, 255, 255, 0x30), BorderThickness = new Thickness(1), Child = Ico(a.Glyph, 24, Brushes.White),
                Effect = new DropShadowEffect { Color = a.Tint, BlurRadius = 22, ShadowDepth = 0, Opacity = .45 }
            };
            var name = Txt(a.Name, 12.5, Theme.Text);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 9, 0, 0);
            var item = Clickable(new StackPanel { Children = { tile, name } }, () => { CloseLauncher(); open(); }, new Thickness(10, 14, 10, 10), 16);
            item.Width = 120;
            _launcherApps.Children.Add(item);
        }

        // Файлы
        if (q.Length > 0)
        {
            foreach (var (path, node) in Vfs.Walk().Where(x => x.Node.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Take(6))
            {
                var p = path;
                Action open = () => Os.OpenFile(p);
                _launcherActions.Add(open);
                _launcherResults.Children.Add(ResultRow(Vfs.GlyphFor(node), node.Name, path, open, false, Vfs.TintFor(node)));
            }
            // Спросить Nova
            var ask = q;
            Action nova = () => Os.Open("nova", ask);
            _launcherActions.Add(nova);
            _launcherResults.Children.Add(ResultRow("\uE734", $"Спросить Nova: «{q}»", "ИИ-ассистент · polza.ai", nova, false, Color.FromRgb(0xC0, 0x84, 0xFC)));
            // Поиск в интернете — всегда последней строкой
            var query = q;
            bool looksUrl = !q.Contains(' ') && q.Contains('.');
            Action web = () => Os.Open("browser", query);
            _launcherActions.Add(web);
            _launcherResults.Children.Add(ResultRow(looksUrl ? "\uE774" : "\uE721",
                looksUrl ? "Открыть сайт " + q : $"Найти в интернете: «{q}»",
                "Nova Browser · " + Settings.Current.SearchEngine, web, false, Color.FromRgb(0x38, 0xBD, 0xF8)));
            if (_launcherActions.Count == 0)
            {
                var none = Txt("Ничего не найдено", 14, Theme.Muted);
                none.HorizontalAlignment = HorizontalAlignment.Center;
                _launcherResults.Children.Add(none);
            }
        }
    }

    UIElement ResultRow(string glyph, string title, string sub, Action act, bool accent, Color? tint = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(Ico(glyph, 20, accent ? Theme.Accent : B(tint ?? Colors.White)));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Txt(title, accent ? 20 : 14, Theme.Text, accent ? FontWeights.SemiBold : FontWeights.Normal));
        texts.Children.Add(Txt(sub, 11.5, Theme.Muted));
        Grid.SetColumn(texts, 1);
        g.Children.Add(texts);
        var row = Clickable(g, () => { CloseLauncher(); act(); }, new Thickness(10, 8, 10, 8), 12, B(255, 255, 255, 0x0A), Theme.Hover);
        row.Margin = new Thickness(0, 0, 0, 6);
        return row;
    }

    public void ToggleLauncher()
    {
        if (_launcherOpen) CloseLauncher();
        else OpenLauncher();
    }

    void OpenLauncher()
    {
        if (_booting || _lock.Visibility == Visibility.Visible) return;
        CloseMenu();
        _launcherOpen = true;
        RaiseOverlay();
        _launcherGreet.Text = $"{Greeting()}, {Settings.Current.User}";
        _search.Text = "";
        RenderLauncher();
        _launcher.Visibility = Visibility.Visible;
        Anim(_launcher, OpacityProperty, 1, 180);
        var st = (ScaleTransform)_launcherCol.RenderTransform;
        Anim(st, ScaleTransform.ScaleXProperty, 1, 260, .95);
        Anim(st, ScaleTransform.ScaleYProperty, 1, 260, .95);
        if (Settings.Current.LauncherBlur)
        {
            _work.Effect = _blur;
            Anim(_blur, BlurEffect.RadiusProperty, 26, 260);
        }
        RenderDock();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _search.Focus()));
    }

    void CloseLauncher()
    {
        if (!_launcherOpen) return;
        _launcherOpen = false;
        RaiseOverlay();
        Anim(_launcher, OpacityProperty, 0, 150, done: () => _launcher.Visibility = Visibility.Collapsed);
        if (_work.Effect != null)
            Anim(_blur, BlurEffect.RadiusProperty, 0, 180, done: () => _work.Effect = null);
        RenderDock();
        Keyboard.ClearFocus();
    }

    // =====================================================================
    //  Меню, уведомления, диалоги
    // =====================================================================
    public void ShowMenu(IEnumerable<MenuEntry> items)
    {
        var pos = Mouse.GetPosition(Root);
        CloseMenu();
        var sp = new StackPanel();
        foreach (var it in items)
        {
            if (it == null)
            {
                sp.Children.Add(new Border { Height = 1, Background = Theme.BorderSoft, Margin = new Thickness(8, 4, 8, 4) });
                continue;
            }
            var fg = it.Danger ? B(0xFF, 0x7A, 0x8F) : Theme.Text;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Ico(it.Glyph, 13, fg);
            icon.Width = 22;
            row.Children.Add(icon);
            row.Children.Add(new Border { Width = 8 });
            row.Children.Add(Txt(it.Text, 13, fg));
            var act = it.Action;
            sp.Children.Add(Clickable(row, () => { CloseMenu(); act?.Invoke(); }, new Thickness(10, 7, 14, 7), 8));
        }
        var menu = new Border
        {
            Background = Theme.GlassStrong, BorderBrush = Theme.Border, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(5), MinWidth = 210, Child = sp,
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = .6 }, Opacity = 0
        };
        _popupLayer.Background = Brushes.Transparent;
        _popupLayer.Children.Add(menu);
        RaiseOverlay();
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(menu, Math.Max(4, Math.Min(pos.X, Root.ActualWidth - menu.DesiredSize.Width - 6)));
        Canvas.SetTop(menu, Math.Max(4, Math.Min(pos.Y, Root.ActualHeight - menu.DesiredSize.Height - 6)));
        Anim(menu, OpacityProperty, 1, 120);
    }

    public void CloseMenu()
    {
        if (_popupLayer == null) return;
        if (_popupLayer.Children.Count == 0) return;
        _popupLayer.Children.Clear();
        _popupLayer.Background = null;
        RaiseOverlay();
    }

    public void Notify(string title, string text, string glyph = null)
    {
        if (_toasts == null) return;
        if (!RecordNotification(title, text, glyph)) return;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Theme.AccentFaint,
            Child = Ico(glyph ?? "", 15, Theme.Accent), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top
        };
        g.Children.Add(icon);
        var texts = new StackPanel();
        texts.Children.Add(Txt(title, 13.5, Theme.Text, FontWeights.SemiBold));
        texts.Children.Add(Para(text, 12.5));
        Grid.SetColumn(texts, 1);
        g.Children.Add(texts);
        var tt = new TranslateTransform(380, 0);
        var card = new Border
        {
            Background = Theme.GlassStrong, BorderBrush = Theme.AccentSoft, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10),
            Child = g, RenderTransform = tt, Opacity = 0, Cursor = Cursors.Hand,
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = .55 }
        };
        _toasts.Children.Insert(0, card);
        while (_toasts.Children.Count > 4) _toasts.Children.RemoveAt(_toasts.Children.Count - 1);
        Anim(tt, TranslateTransform.XProperty, 0, 320, ease: new BackEase { Amplitude = .3, EasingMode = EasingMode.EaseOut });
        Anim(card, OpacityProperty, 1, 200);

        void Dismiss()
        {
            Anim(tt, TranslateTransform.XProperty, 380, 250, ease: new CubicEase { EasingMode = EasingMode.EaseIn });
            Anim(card, OpacityProperty, 0, 250, done: () => _toasts.Children.Remove(card));
        }
        card.MouseLeftButtonUp += (s, e) => Dismiss();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        t.Tick += (s, e) => { t.Stop(); Dismiss(); };
        t.Start();
    }

    Task<int> Dialog(string title, UIElement body, string[] buttons, int primary, bool danger = false)
    {
        _dialogTcs?.TrySetResult(-1);
        var tcs = new TaskCompletionSource<int>();
        _dialogTcs = tcs;
        RaiseOverlay();
        _dialogLayer.Children.Clear();
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, -8, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int idx = i;
            row.Children.Add(Btn(buttons[i], () => CloseDialog(idx), primary: i == primary, danger: danger && i == primary));
        }
        var scale = new ScaleTransform(.94, .94);
        var card = new Border
        {
            Width = 440, Background = Theme.GlassStrong, BorderBrush = Theme.AccentSoft, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20), Padding = new Thickness(26), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5), RenderTransform = scale,
            Effect = new DropShadowEffect { BlurRadius = 60, ShadowDepth = 0, Opacity = .7 },
            Child = new StackPanel { Children = { Txt(title, 18, Theme.Text, FontWeights.SemiBold), new Border { Height = 12 }, body, row } }
        };
        _dialogLayer.Children.Add(card);
        _dialogLayer.Visibility = Visibility.Visible;
        _dialogLayer.Opacity = 0;
        Anim(_dialogLayer, OpacityProperty, 1, 150);
        Anim(scale, ScaleTransform.ScaleXProperty, 1, 220, ease: new BackEase { Amplitude = .3, EasingMode = EasingMode.EaseOut });
        Anim(scale, ScaleTransform.ScaleYProperty, 1, 220, ease: new BackEase { Amplitude = .3, EasingMode = EasingMode.EaseOut });
        return tcs.Task;
    }

    void CloseDialog(int result)
    {
        var tcs = _dialogTcs;
        _dialogTcs = null;
        RaiseOverlay();
        Anim(_dialogLayer, OpacityProperty, 0, 120, done: () =>
        {
            if (_dialogTcs != null) return;
            _dialogLayer.Visibility = Visibility.Collapsed;
            _dialogLayer.Children.Clear();
        });
        tcs?.TrySetResult(result);
    }

    public async Task<string> Ask(string title, string label, string def = "")
    {
        var tb = new TextBox { Text = def ?? "", Margin = new Thickness(0, 10, 0, 0) };
        tb.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; CloseDialog(1); }
            else if (e.Key == Key.Escape) { e.Handled = true; CloseDialog(0); }
        };
        tb.Loaded += (s, e) =>
        {
            tb.Focus();
            int dot = tb.Text.LastIndexOf('.');
            if (dot > 0) tb.Select(0, dot); else tb.SelectAll();
        };
        int r = await Dialog(title, new StackPanel { Children = { Para(label, 13.5), tb } }, new[] { "Отмена", "OK" }, 1);
        return r == 1 && !string.IsNullOrWhiteSpace(tb.Text) ? tb.Text.Trim() : null;
    }

    public async Task<bool> Confirm(string title, string text, string ok = "OK", bool danger = false) =>
        await Dialog(title, Para(text, 13.5), new[] { "Отмена", ok }, 1, danger) == 1;

    public Task<int> Choose(string title, string text, params string[] options) =>
        Dialog(title, Para(text, 13.5), options, 0);

    // =====================================================================
    //  Загрузка, блокировка, питание
    // =====================================================================
    UIElement BuildBoot()
    {
        _boot = new Grid { Background = Brushes.Black };
        var ring = new Shapes.Ellipse
        {
            Width = 104, Height = 104, StrokeThickness = 2.5,
            Stroke = new LinearGradientBrush(Theme.Accent.Color, Colors.Transparent, 0),
            RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform()
        };
        ((RotateTransform)ring.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        var ring2 = new Shapes.Ellipse
        {
            Width = 76, Height = 76, StrokeThickness = 1.5,
            Stroke = new LinearGradientBrush(Color.FromRgb(0xA7, 0x8B, 0xFF), Colors.Transparent, 90),
            RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform()
        };
        ((RotateTransform)ring2.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(360, 0, TimeSpan.FromSeconds(1.9)) { RepeatBehavior = RepeatBehavior.Forever });
        var core = new TextBlock
        {
            Text = "◆", FontSize = 28, Foreground = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Effect = AccentGlow(24, 1)
        };
        var logo = new Grid { Width = 120, Height = 120, Children = { ring, ring2, core } };

        _bootTitle = new TextBlock
        {
            FontSize = 22, FontWeight = FontWeights.Light, Foreground = Brushes.White, FontFamily = Theme.Display,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 4)
        };
        var ver = Txt("Версия " + AppVersion.Text, 12, Theme.Muted);
        ver.HorizontalAlignment = HorizontalAlignment.Center;
        _bootBar = new Border { Width = 0, Height = 2, CornerRadius = new CornerRadius(1), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Effect = AccentGlow(10, 1) };
        var track = new Border { Width = 300, Height = 2, CornerRadius = new CornerRadius(1), Background = B(255, 255, 255, 0x18), Margin = new Thickness(0, 22, 0, 0), Child = _bootBar };
        _bootLog = new StackPanel { Width = 460, Height = 160, Margin = new Thickness(0, 22, 0, 0), ClipToBounds = true };

        _boot.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { logo, _bootTitle, ver, track, _bootLog }
        });
        return _boot;
    }

    List<string> BootLines() => new()
    {
        $"NovaOS {AppVersion.Text} — инициализация ядра…",
        "[ OK ] Планировщик задач запущен",
        $"[ OK ] Логических ядер ЦП: {Environment.ProcessorCount}",
        $"[ OK ] Оперативная память: {SysInfo.TotalRam / 1024.0 / 1024 / 1024:0.0} ГБ",
        $"[ OK ] Хост: {Environment.MachineName}",
        $"[ OK ] {RuntimeInformation.OSDescription}",
        $"[ OK ] NovaFS смонтирована: {Vfs.Walk().Count()} объектов",
        "[ OK ] Композитор окон (DirectX) готов",
        "[ OK ] Голографическая оболочка загружена",
        $"[ OK ] Профиль: {Settings.Current.User}",
        "Запуск оболочки…",
    };

    void RunBoot(Action done)
    {
        _booting = true;
        _boot.Visibility = Visibility.Visible;
        _boot.Opacity = 1;
        _bootLog.Children.Clear();
        _bootTitle.Text = "N  O  V  A     O  S";
        Stop(_bootBar, WidthProperty);
        _bootBar.Width = 0;
        var lines = BootLines();
        int i = 0;
        Anim(_bootBar, WidthProperty, 300, lines.Count * 140 + 150, ease: new QuadraticEase { EasingMode = EasingMode.EaseInOut });
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        t.Tick += (s, e) =>
        {
            if (i < lines.Count)
            {
                var line = lines[i++];
                var tb = new TextBlock { FontFamily = Theme.Mono, FontSize = 11.5, Margin = new Thickness(0, 1, 0, 1) };
                if (line.StartsWith("[ OK ]"))
                {
                    tb.Inlines.Add(new Run("[ OK ]") { Foreground = Theme.Success });
                    tb.Inlines.Add(new Run(line[6..]) { Foreground = Theme.Muted });
                }
                else tb.Inlines.Add(new Run(line) { Foreground = Theme.Text });
                _bootLog.Children.Add(tb);
                if (_bootLog.Children.Count > 8) _bootLog.Children.RemoveAt(0);
                return;
            }
            t.Stop();
            Anim(_boot, OpacityProperty, 0, 550, done: () =>
            {
                _boot.Visibility = Visibility.Collapsed;
                _booting = false;
                Sound.Play("startup");
                RaiseOverlay();
                done?.Invoke();
            });
        };
        t.Start();
    }

    UIElement BuildLock()
    {
        _lock = new Grid
        {
            Visibility = Visibility.Collapsed, RenderTransform = new TranslateTransform(),
            Background = new LinearGradientBrush(C(2, 4, 10, 0x40), C(2, 4, 10, 0xD8), 90)
        };
        _lockTime = new TextBlock
        {
            FontSize = 128, FontWeight = FontWeights.Thin, Foreground = Theme.Text, FontFamily = Theme.Display,
            HorizontalAlignment = HorizontalAlignment.Center, Effect = AccentGlow(40, .35)
        };
        _lockDate = Txt("", 22, Theme.Text, FontWeights.Light);
        _lockDate.HorizontalAlignment = HorizontalAlignment.Center;
        _lock.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 110, 0, 0),
            Children = { _lockTime, _lockDate }
        });

        _lock.Children.Add(BuildLockLogin());
        _lock.MouseLeftButtonDown += (s, e) => Unlock();
        return _lock;
    }

    public void ShowLock()
    {
        CloseLauncher();
        CloseMenu();
        var tt = (TranslateTransform)_lock.RenderTransform;
        Stop(tt, TranslateTransform.YProperty);
        tt.Y = 0;
        _lock.Opacity = 0;
        _lock.Visibility = Visibility.Visible;
        PrepareLock();
        Anim(_lock, OpacityProperty, 1, 350);
        if (!_firstUnlock) Sound.Play("lock");
        CloseControlCenter();
        CloseOverview(null);
        RaiseOverlay();
    }

    void UnlockAnimation()
    {
        if (_lock.Visibility != Visibility.Visible || _booting || _unlocking) return;
        _unlocking = true;
        Sound.Play("unlock");
        var tt = (TranslateTransform)_lock.RenderTransform;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        Anim(tt, TranslateTransform.YProperty, -ActualHeight, 480, ease: ease);
        Anim(_lock, OpacityProperty, 0, 480, ease: ease, done: () =>
        {
            _lock.Visibility = Visibility.Collapsed;
            _unlocking = false;
            RaiseOverlay();
            if (_firstUnlock)
            {
                _firstUnlock = false;
                AfterLogin();
                Notify($"{Greeting()}, {Settings.Current.User}!", "Ctrl+Space — лаунчер, F11 — оконный режим. Добро пожаловать в NovaOS.", "");
            }
        });
    }

    void PowerMenu() => ShowMenu(new[]
    {
        new MenuEntry("", "Заблокировать   Ctrl+Alt+L", ShowLock),
        new MenuEntry("\uE748", "Сменить пользователя", ShowLock),
        new MenuEntry("", _fullscreen ? "Оконный режим   F11" : "Полный экран   F11", ToggleFullscreen),
        null,
        new MenuEntry("", "Перезагрузить", Restart),
        new MenuEntry("", "Выключить", PowerOff, true),
    });

    public void Restart()
    {
        CloseControlCenter();
        CloseOverview(null);
        CloseLauncher();
        CloseMenu();
        Vfs.Save();
        Settings.Save();
        _booting = true;
        _boot.Opacity = 0;
        _boot.Visibility = Visibility.Visible;
        _bootLog.Children.Clear();
        Anim(_boot, OpacityProperty, 1, 400, done: () =>
        {
            WM.CloseAll();
            RunBoot(ShowLock);
        });
    }

    public void PowerOff()
    {
        if (_allowClose) return;
        CloseLauncher();
        CloseMenu();
        Vfs.Save();
        Settings.Save();
        _booting = true;
        _bootLog.Children.Clear();
        _bootTitle.Text = "Завершение работы…";
        Sound.Play("shutdown");
        CloseControlCenter();
        CloseOverview(null);
        _boot.Opacity = 0;
        _boot.Visibility = Visibility.Visible;
        Anim(_boot, OpacityProperty, 1, 450, done: () =>
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                _allowClose = true;
                Application.Current.Shutdown();
            };
            t.Start();
        });
    }

    public void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        if (_fullscreen)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            Width = Math.Min(1366, SystemParameters.WorkArea.Width - 80);
            Height = Math.Min(820, SystemParameters.WorkArea.Height - 80);
            Left = (SystemParameters.WorkArea.Width - Width) / 2;
            Top = (SystemParameters.WorkArea.Height - Height) / 2;
        }
    }

    // =====================================================================
    //  Клавиатура, часы, датчики
    // =====================================================================
    void OnKey(object sender, KeyEventArgs e)
    {
        if (_booting) { e.Handled = true; return; }
        if (_lock.Visibility == Visibility.Visible) { if (LockKey(e)) e.Handled = true; return; }

        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.F11) { ToggleFullscreen(); e.Handled = true; }
        else if (key == Key.Space && mods == ModifierKeys.Control) { ToggleLauncher(); e.Handled = true; }
        else if (key == Key.T && mods == (ModifierKeys.Control | ModifierKeys.Alt)) { CloseLauncher(); Os.Open("terminal"); e.Handled = true; }
        else if (key == Key.L && mods == (ModifierKeys.Control | ModifierKeys.Alt)) { ShowLock(); e.Handled = true; }
        else if (key == Key.F4 && mods == ModifierKeys.Alt)
        {
            e.Handled = true;
            _altF4At = DateTime.Now;
            if (_dialogTcs != null) CloseDialog(-1);
            else if (WM.Active != null) _ = WM.Active.CloseAsync();
            else PowerOff();
        }
        else if (HandleFeatureKeys(key, mods)) e.Handled = true;
        else if (key == Key.Escape)
        {
            if (_dialogTcs != null) { CloseDialog(-1); e.Handled = true; }
            else if (_popupLayer.Children.Count > 0) { CloseMenu(); e.Handled = true; }
            else if (_launcherOpen) { CloseLauncher(); e.Handled = true; }
            else if (_ccOpen) { CloseControlCenter(); e.Handled = true; }
            else if (_ovOpen) { CloseOverview(null); e.Handled = true; }
        }
    }

    static string Greeting()
    {
        int h = DateTime.Now.Hour;
        return h < 5 ? "Доброй ночи" : h < 12 ? "Доброе утро" : h < 18 ? "Добрый день" : "Добрый вечер";
    }

    void Tick()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH:mm", Ru) + "   " + now.ToString("ddd, d MMM", Ru);
        _wClock.Text = now.ToString("HH:mm", Ru);
        _wDate.Text = now.ToString("dddd, d MMMM", Ru);
        _wGreet.Text = Greeting() + ", " + Settings.Current.User;
        _wUptime.Text = "Время работы ПК: " + SysInfo.UptimeText;
        _lockTime.Text = now.ToString("HH:mm", Ru);
        _lockDate.Text = now.ToString("dddd, d MMMM", Ru);
    }

    void OnSysUpdate()
    {
        _cpuText.Text = $"ЦП {SysInfo.Cpu:0}%";
        _ramText.Text = $"ОЗУ {SysInfo.Ram:0}%";
        _ringCpu.Set(SysInfo.Cpu);
        _ringRam.Set(SysInfo.Ram);
        if (SysInfo.Battery is int b)
        {
            _batPanel.Visibility = Visibility.Visible;
            _batText.Text = $"{b}%" + (SysInfo.Charging ? " ⚡" : "");
        }
        else _batPanel.Visibility = Visibility.Collapsed;
    }
}
