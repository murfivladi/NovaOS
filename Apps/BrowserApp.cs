using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>
/// Nova Browser — браузер с вкладками на движке WebView2 (Chromium, встроен в Windows 11).
///
/// Особенность WPF: WebView2 — отдельное нативное окно, которое рисуется поверх всего
/// и не умеет прозрачность и масштаб. Поэтому, когда окно браузера неактивно или
/// открыт лаунчер/меню/обзор, страница подменяется её снимком (как это делают
/// композиторы настоящих ОС), а «живой» становится снова при активации.
/// </summary>
public class BrowserApp : AppBase
{
    static Task<CoreWebView2Environment> _env;

    static Task<CoreWebView2Environment> Env()
    {
        if (_env != null) return _env;
        // Тёмный фон до загрузки страницы — без белой вспышки
        Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "FF070A14");
        return _env = CoreWebView2Environment.CreateAsync(null, System.IO.Path.Combine(Vfs.DataDir, "Browser"));
    }

    /// <summary>Сбросить движок при смене пользователя (у каждого свои куки и кэш).</summary>
    public static void ResetEnvironment() => _env = null;

    sealed class Tab
    {
        public WebView2 View;
        public string Title = "Новая вкладка";
        public string Url;
        public bool Loading;
        public string Error;
    }

    readonly List<Tab> _tabs = new();
    Tab _cur;
    readonly StackPanel _tabStrip;
    readonly TextBox _addr;
    readonly TextBlock _addrIcon, _reloadIcon;
    readonly Border _back, _fwd;
    readonly Grid _content;
    readonly Image _snap;
    readonly Border _progress;
    readonly Grid _start;
    readonly TextBox _startSearch;
    readonly StackPanel _recent, _engines;
    readonly TextBlock _errorText;
    readonly string _initialUrl;
    bool _ready, _live, _closed;

    public override double PrefWidth => 1120;
    public override double PrefHeight => 720;

    static readonly (string Name, string Url, string Color)[] QuickLinks =
    {
        ("YouTube", "https://www.youtube.com", "#F87171"),
        ("Википедия", "https://ru.wikipedia.org", "#E2E8F0"),
        ("GitHub", "https://github.com", "#A78BFA"),
        ("Новости", "https://news.google.com", "#60A5FA"),
        ("Карты", "https://www.google.com/maps", "#4ADE80"),
        ("Переводчик", "https://translate.google.com", "#FBBF24"),
    };

    static readonly string[] Engines = { "Google", "Яндекс", "Bing", "DuckDuckGo" };

    public BrowserApp(string url)
    {
        _initialUrl = url;
        Background = B(0x07, 0x0A, 0x14, 0xF4);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        // ----- Вкладки -----
        var tabsRow = new Grid { Margin = new Thickness(8, 6, 8, 0) };
        tabsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tabsRow.ColumnDefinitions.Add(new ColumnDefinition());
        _tabStrip = new StackPanel { Orientation = Orientation.Horizontal };
        tabsRow.Children.Add(_tabStrip);
        var plus = IconBtn("", "Новая вкладка  ·  Ctrl+T", () => NewTab(null), 12);
        plus.HorizontalAlignment = HorizontalAlignment.Left;
        plus.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(plus, 1);
        tabsRow.Children.Add(plus);
        Children.Add(tabsRow);

        // ----- Навигация -----
        var nav = new Grid { Margin = new Thickness(8, 6, 8, 8) };
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nav.ColumnDefinitions.Add(new ColumnDefinition());
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        _back = IconBtn("", "Назад  ·  Alt+←", () => _cur?.View?.CoreWebView2?.GoBack());
        _fwd = IconBtn("", "Вперёд  ·  Alt+→", () => _cur?.View?.CoreWebView2?.GoForward());
        _reloadIcon = Ico("", 14);
        left.Children.Add(_back);
        left.Children.Add(_fwd);
        left.Children.Add(Clickable(_reloadIcon, ReloadOrStop, new Thickness(9, 7, 9, 7), 8, null, null, "Обновить  ·  F5"));
        left.Children.Add(IconBtn("", "Домашняя страница", GoHome));
        nav.Children.Add(left);

        _addrIcon = Ico("", 13, Theme.Muted);
        _addrIcon.HorizontalAlignment = HorizontalAlignment.Left;
        _addrIcon.Margin = new Thickness(14, 0, 0, 0);
        _addrIcon.IsHitTestVisible = false;
        _addr = new TextBox { Padding = new Thickness(36, 7, 12, 7), FontSize = 13.5, Background = B(255, 255, 255, 0x10) };
        _addr.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            Navigate(_addr.Text);
            e.Handled = true;
        };
        _addr.GotKeyboardFocus += (s, e) => Dispatcher.BeginInvoke(new Action(_addr.SelectAll), DispatcherPriority.Input);
        var addrHost = new Grid { Margin = new Thickness(8, 0, 8, 0), Children = { _addr, _addrIcon } };
        Grid.SetColumn(addrHost, 1);
        nav.Children.Add(addrHost);

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(IconBtn("", "Снимок страницы в «Изображения»", SaveScreenshot));
        right.Children.Add(IconBtn("", "Открыть в браузере Windows", OpenExternal));
        Grid.SetColumn(right, 2);
        nav.Children.Add(right);
        Grid.SetRow(nav, 1);
        Children.Add(nav);

        // ----- Содержимое -----
        _content = new Grid { ClipToBounds = true, Background = B(0x07, 0x0A, 0x14) };
        _snap = new Image { Stretch = Stretch.Fill, Visibility = Visibility.Collapsed };
        _progress = new Border
        {
            Height = 2, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = Theme.Accent, Effect = AccentGlow(8, 1), Visibility = Visibility.Collapsed
        };
        _errorText = new TextBlock
        {
            FontSize = 14, Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        _startSearch = new TextBox { FontSize = 17, Padding = new Thickness(46, 13, 16, 13), Background = B(255, 255, 255, 0x12) };
        _recent = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        _engines = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        _start = BuildStartPage();
        _content.Children.Add(_start);
        _content.Children.Add(_errorText);
        _content.Children.Add(_snap);
        _content.Children.Add(_progress);
        var contentFrame = new Border { Child = _content, BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 1, 0, 0) };
        Grid.SetRow(contentFrame, 2);
        Children.Add(contentFrame);

        PreviewKeyDown += OnKey;
        Os.Shell.OverlayChanged += UpdateLive;
        Os.Shell.WM.Changed += UpdateLive;
        Os.Shell.WM.DesktopsChanged += UpdateLive;

        NewTab(null);
    }

    public override void OnAttached()
    {
        UpdateTitle();
        // «Оживаем» после анимации открытия окна (нативное окно не умеет масштабироваться)
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        t.Tick += (s, e) =>
        {
            t.Stop();
            _ready = true;
            if (!string.IsNullOrWhiteSpace(_initialUrl)) Navigate(_initialUrl);
            UpdateLive();
        };
        t.Start();
    }

    public override void FocusDefault()
    {
        if (_cur?.Url == null) _startSearch.Focus();
        else if (_live) _cur.View?.Focus();
    }

    public override void OnClosed()
    {
        _closed = true;
        Os.Shell.OverlayChanged -= UpdateLive;
        Os.Shell.WM.Changed -= UpdateLive;
        Os.Shell.WM.DesktopsChanged -= UpdateLive;
        foreach (var t in _tabs)
        {
            try { t.View?.Dispose(); } catch { /* ignore */ }
        }
        _tabs.Clear();
    }

    // =====================================================================
    //  Живая страница / снимок
    // =====================================================================
    bool ShouldBeLive => _ready && !_closed && Window != null && !Window.IsClosing && Window.OnScreen
                         && Window == Os.Shell.WM.Active && !Os.Shell.OverlayOpen
                         && _cur?.View?.CoreWebView2 != null && _cur.Url != null && _cur.Error == null;

    async void UpdateLive()
    {
        if (_closed) return;
        foreach (var t in _tabs)
            if (t != _cur && t.View != null) t.View.Visibility = Visibility.Hidden;

        if (ShouldBeLive)
        {
            _cur.View.Visibility = Visibility.Visible;
            _snap.Visibility = Visibility.Collapsed;
            _live = true;
            return;
        }

        bool wasLive = _live;
        _live = false;
        var view = _cur?.View;
        if (view == null) { _snap.Visibility = Visibility.Collapsed; return; }

        // Окно ещё на экране (просто потеряло фокус или открылся оверлей): делаем снимок,
        // затем прячем нативное окно. Если окно сворачивается или уезжает — прячем сразу.
        if (wasLive && view.Visibility == Visibility.Visible && Window != null && Window.OnScreen && view.CoreWebView2 != null)
        {
            try
            {
                var img = await Capture(view);
                if (img != null) _snap.Source = img;
            }
            catch { /* страница ещё грузится */ }
            if (_live || _closed) return; // пока снимали, окно снова стало активным
        }
        view.Visibility = Visibility.Hidden;
        _snap.Visibility = _cur.Url != null && _cur.Error == null && _snap.Source != null ? Visibility.Visible : Visibility.Collapsed;
    }

    static async Task<BitmapSource> Capture(WebView2 v)
    {
        using var ms = new MemoryStream();
        await v.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
        ms.Position = 0;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    // =====================================================================
    //  Вкладки
    // =====================================================================
    void NewTab(string url)
    {
        var t = new Tab();
        _tabs.Add(t);
        SelectTab(t);
        if (!string.IsNullOrWhiteSpace(url)) Navigate(url, t);
        else Dispatcher.BeginInvoke(new Action(() => _startSearch.Focus()), DispatcherPriority.Input);
    }

    void SelectTab(Tab t)
    {
        _cur = t;
        _snap.Source = null;
        _snap.Visibility = Visibility.Collapsed;
        ShowState();
        RenderTabs();
        UpdateNav();
        UpdateTitle();
        UpdateLive();
    }

    void CloseTab(Tab t)
    {
        int i = _tabs.IndexOf(t);
        if (i < 0) return;
        try
        {
            if (t.View != null)
            {
                _content.Children.Remove(t.View);
                t.View.Dispose();
            }
        }
        catch { /* ignore */ }
        _tabs.Remove(t);
        if (_tabs.Count == 0)
        {
            _ = Window?.CloseAsync();
            return;
        }
        if (t == _cur) SelectTab(_tabs[Math.Min(i, _tabs.Count - 1)]);
        else RenderTabs();
    }

    void RenderTabs()
    {
        _tabStrip.Children.Clear();
        double maxW = Math.Clamp(900.0 / Math.Max(1, _tabs.Count), 110, 220);
        foreach (var t in _tabs)
        {
            bool on = t == _cur;
            var g = new Grid { Width = maxW };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = t.Loading ? Spinner() : Ico(t.Url == null ? "" : "", 12, on ? Theme.Accent : Theme.Muted);
            g.Children.Add(icon);
            var title = Txt(t.Title, 12.5, on ? Theme.Text : Theme.Muted, on ? FontWeights.SemiBold : FontWeights.Normal);
            title.Margin = new Thickness(8, 0, 6, 0);
            Grid.SetColumn(title, 1);
            g.Children.Add(title);
            var tab = t;
            var x = Clickable(Ico("", 8, Theme.Muted), () => CloseTab(tab), new Thickness(6), 6, null, null, "Закрыть вкладку  ·  Ctrl+W");
            Grid.SetColumn(x, 2);
            g.Children.Add(x);

            var b = Clickable(g, () => SelectTab(tab), new Thickness(12, 7, 6, 7), 10, on ? B(255, 255, 255, 0x14) : null, on ? B(255, 255, 255, 0x14) : null, t.Url ?? "Новая вкладка");
            b.Margin = new Thickness(0, 0, 4, 0);
            b.BorderThickness = new Thickness(0, 0, 0, 2);
            b.BorderBrush = on ? Theme.Accent : Brushes.Transparent;
            b.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(tab); };
            _tabStrip.Children.Add(b);
        }
    }

    static FrameworkElement Spinner()
    {
        var rt = new RotateTransform();
        var arc = new System.Windows.Shapes.Ellipse
        {
            Width = 12, Height = 12, StrokeThickness = 2,
            Stroke = new LinearGradientBrush(Theme.Accent.Color, Colors.Transparent, 0),
            RenderTransformOrigin = new Point(.5, .5), RenderTransform = rt, VerticalAlignment = VerticalAlignment.Center
        };
        rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(.8)) { RepeatBehavior = RepeatBehavior.Forever });
        return arc;
    }

    // =====================================================================
    //  Навигация
    // =====================================================================
    static string SearchUrl(string q)
    {
        string prefix = Settings.Current.SearchEngine switch
        {
            "Яндекс" => "https://yandex.ru/search/?text=",
            "Bing" => "https://www.bing.com/search?q=",
            "DuckDuckGo" => "https://duckduckgo.com/?q=",
            _ => "https://www.google.com/search?q="
        };
        return prefix + Uri.EscapeDataString(q);
    }

    /// <summary>Адрес или поисковый запрос → URL.</summary>
    public static string ToUrl(string s)
    {
        s = s.Trim();
        if (Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme is "http" or "https" or "file")) return s;
        if (s.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)) return "http://" + s;
        if (!s.Contains(' ') && s.Contains('.') && !s.EndsWith(".") && !s.StartsWith(".")) return "https://" + s;
        return SearchUrl(s);
    }

    async void Navigate(string input, Tab t = null)
    {
        t ??= _cur;
        if (t == null || string.IsNullOrWhiteSpace(input)) return;
        var url = ToUrl(input);
        t.Url = url;
        t.Title = url;
        t.Error = null;
        if (t == _cur)
        {
            _addr.Text = url;
            ShowState();
            RenderTabs();
        }
        if (!await EnsureView(t)) return;
        try { t.View.CoreWebView2.Navigate(url); }
        catch (Exception e) { t.Error = "Не удалось открыть адрес: " + e.Message; }
        if (t == _cur) { ShowState(); UpdateLive(); }
    }

    async Task<bool> EnsureView(Tab t)
    {
        if (t.View?.CoreWebView2 != null) return true;
        if (t.View == null)
        {
            t.View = new WebView2 { Visibility = Visibility.Hidden };
            _content.Children.Insert(0, t.View);
        }
        try
        {
            await t.View.EnsureCoreWebView2Async(await Env());
        }
        catch (Exception e)
        {
            t.Error = "Не удалось запустить движок WebView2.\n\n" + e.Message +
                      "\n\nВ Windows 11 он встроен; если его удалили, установите «Microsoft Edge WebView2 Runtime» с сайта Microsoft.";
            if (t == _cur) ShowState();
            return false;
        }
        if (_closed) return false;

        var c = t.View.CoreWebView2;
        c.DocumentTitleChanged += (s, e) =>
        {
            t.Title = string.IsNullOrWhiteSpace(c.DocumentTitle) ? t.Url : c.DocumentTitle;
            RenderTabs();
            if (t == _cur) UpdateTitle();
        };
        c.SourceChanged += (s, e) =>
        {
            t.Url = c.Source;
            if (t == _cur && !_addr.IsKeyboardFocused) _addr.Text = c.Source;
            if (t == _cur) UpdateNav();
        };
        c.HistoryChanged += (s, e) => { if (t == _cur) UpdateNav(); };
        c.NavigationStarting += (s, e) =>
        {
            t.Loading = true;
            if (t == _cur) { StartProgress(); UpdateNav(); }
            RenderTabs();
        };
        c.NavigationCompleted += (s, e) =>
        {
            t.Loading = false;
            if (t == _cur) { EndProgress(); UpdateNav(); }
            RenderTabs();
            if (e.IsSuccess) AddHistory(c.DocumentTitle, c.Source);
        };
        // Ссылки «в новом окне» открываются новой вкладкой
        c.NewWindowRequested += (s, e) =>
        {
            e.Handled = true;
            NewTab(e.Uri);
        };
        c.ContainsFullScreenElementChanged += (s, e) =>
        {
            // Полноэкранное видео — разворачиваем окно браузера
            if (c.ContainsFullScreenElement && Window is { IsMaximized: false }) Window.Maximize();
        };
        return true;
    }

    void ShowState()
    {
        bool startPage = _cur?.Url == null;
        _start.Visibility = startPage ? Visibility.Visible : Visibility.Collapsed;
        _errorText.Visibility = _cur?.Error != null ? Visibility.Visible : Visibility.Collapsed;
        _errorText.Text = _cur?.Error ?? "";
        if (startPage)
        {
            _addr.Text = "";
            RenderStartExtras();
        }
    }

    void UpdateNav()
    {
        var c = _cur?.View?.CoreWebView2;
        _back.Opacity = c?.CanGoBack == true ? 1 : .35;
        _fwd.Opacity = c?.CanGoForward == true ? 1 : .35;
        _reloadIcon.Text = _cur?.Loading == true ? "" : "";
        var url = _cur?.Url ?? "";
        _addrIcon.Text = url.StartsWith("https://") ? "" : "";
        _addrIcon.Foreground = url.StartsWith("https://") ? Theme.Success : Theme.Muted;
    }

    void UpdateTitle() => SetTitle((_cur?.Title ?? "Новая вкладка") + " — Браузер");

    void ReloadOrStop()
    {
        var c = _cur?.View?.CoreWebView2;
        if (c == null) return;
        if (_cur.Loading) c.Stop();
        else c.Reload();
    }

    void GoHome()
    {
        if (_cur == null) return;
        if (_cur.View != null)
        {
            _content.Children.Remove(_cur.View);
            try { _cur.View.Dispose(); } catch { }
            _cur.View = null;
        }
        _cur.Url = null;
        _cur.Error = null;
        _cur.Loading = false;
        _cur.Title = "Новая вкладка";
        SelectTab(_cur);
        _startSearch.Focus();
    }

    void OpenExternal()
    {
        var url = _cur?.Url;
        if (url == null) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) { Os.Notify("Не удалось открыть", e.Message); }
    }

    async void SaveScreenshot()
    {
        var v = _cur?.View;
        if (v?.CoreWebView2 == null) { Os.Notify("Нечего снимать", "Сначала откройте страницу"); return; }
        try
        {
            using var ms = new MemoryStream();
            await v.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
            var name = Vfs.Unique(Vfs.Pics, "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm"), ".png");
            Vfs.Write(Vfs.Join(Vfs.Pics, name), "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()));
            Os.Notify("Снимок сохранён", "Изображения / " + name, "");
        }
        catch (Exception e) { Os.Notify("Не удалось сделать снимок", e.Message); }
    }

    void StartProgress()
    {
        _progress.Visibility = Visibility.Visible;
        _progress.Opacity = 1;
        Anim(_progress, WidthProperty, Math.Max(10, _content.ActualWidth * .8), 2500, 0, new CubicEase { EasingMode = EasingMode.EaseOut });
    }

    void EndProgress()
    {
        Anim(_progress, WidthProperty, _content.ActualWidth, 200, done: () =>
            Anim(_progress, OpacityProperty, 0, 250, done: () => _progress.Visibility = Visibility.Collapsed));
    }

    static void AddHistory(string title, string url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith("about:")) return;
        var h = Settings.Current.BrowserHistory;
        h.RemoveAll(x => x.EndsWith("\t" + url));
        h.Insert(0, (string.IsNullOrWhiteSpace(title) ? url : title.Replace('\t', ' ')) + "\t" + url);
        if (h.Count > 40) h.RemoveRange(40, h.Count - 40);
        Settings.Save();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (ctrl && key == Key.T) { NewTab(null); e.Handled = true; }
        else if (ctrl && key == Key.W) { if (_cur != null) CloseTab(_cur); e.Handled = true; }
        else if (ctrl && key == Key.L) { _addr.Focus(); e.Handled = true; }
        else if (key == Key.F5) { ReloadOrStop(); e.Handled = true; }
        else if (ctrl && key == Key.Tab && _tabs.Count > 1)
        {
            SelectTab(_tabs[(_tabs.IndexOf(_cur) + 1) % _tabs.Count]);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Left) { _cur?.View?.CoreWebView2?.GoBack(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Right) { _cur?.View?.CoreWebView2?.GoForward(); e.Handled = true; }
    }

    // =====================================================================
    //  Стартовая страница
    // =====================================================================
    Grid BuildStartPage()
    {
        var col = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -30, 0, 0) };
        var logo = new TextBlock { Text = "◆", FontSize = 46, Foreground = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Center, Effect = AccentGlow(30, 1) };
        col.Children.Add(logo);
        var name = new TextBlock { Text = "Nova Browser", FontSize = 28, FontWeight = FontWeights.Light, FontFamily = Theme.Display, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 22) };
        col.Children.Add(name);

        var icon = Ico("", 17, Theme.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(17, 0, 0, 0);
        icon.IsHitTestVisible = false;
        var ph = new TextBlock { Foreground = Theme.Muted, FontSize = 16, Margin = new Thickness(48, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _startSearch.TextChanged += (s, e) => ph.Visibility = _startSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _startSearch.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(_startSearch.Text)) return;
            var q = _startSearch.Text;
            _startSearch.Clear();
            Navigate(q);
            e.Handled = true;
        };
        _startSearch.Tag = ph;
        col.Children.Add(new Grid { Children = { _startSearch, ph, icon } });
        col.Children.Add(_engines);

        var tiles = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0) };
        foreach (var (n, url, color) in QuickLinks)
        {
            var c = Theme.Parse(color);
            var circle = new Border
            {
                Width = 52, Height = 52, CornerRadius = new CornerRadius(16), Background = TileBrush(c),
                BorderBrush = B(255, 255, 255, 0x30), BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = 18, ShadowDepth = 0, Opacity = .4 },
                Child = new TextBlock { Text = n[..1], FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var label = Txt(n, 12, Theme.Text);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 8, 0, 0);
            var u = url;
            var tile = Clickable(new StackPanel { Children = { circle, label } }, () => Navigate(u), new Thickness(10, 12, 10, 10), 14);
            tile.Width = 100;
            tiles.Children.Add(tile);
        }
        col.Children.Add(tiles);
        col.Children.Add(_recent);

        return new Grid { Children = { new ScrollViewer { Content = col, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } } };
    }

    void RenderStartExtras()
    {
        if (_startSearch.Tag is TextBlock ph) ph.Text = $"Поиск в {Settings.Current.SearchEngine} или адрес сайта";

        _engines.Children.Clear();
        _engines.Children.Add(Txt("Поиск:", 12, Theme.Muted));
        foreach (var en in Engines)
        {
            bool on = en == Settings.Current.SearchEngine;
            var e = en;
            var chip = Clickable(Txt(en, 12, on ? Theme.OnAccent : Theme.Text, on ? FontWeights.SemiBold : FontWeights.Normal),
                () => { Settings.Current.SearchEngine = e; Settings.Save(); RenderStartExtras(); },
                new Thickness(10, 4, 10, 4), 12, on ? Theme.Accent : Theme.Card, on ? null : Theme.Hover);
            chip.Margin = new Thickness(6, 0, 0, 0);
            _engines.Children.Add(chip);
        }

        _recent.Children.Clear();
        var hist = Settings.Current.BrowserHistory.Take(6).ToList();
        if (hist.Count == 0) return;
        var head = Txt("НЕДАВНИЕ", 11, Theme.Muted, FontWeights.SemiBold);
        head.Margin = new Thickness(4, 22, 0, 6);
        _recent.Children.Add(head);
        foreach (var h in hist)
        {
            var parts = h.Split('\t');
            if (parts.Length < 2) continue;
            var url = parts[1];
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            row.Children.Add(Ico("", 13, Theme.Muted));
            var t = Txt(parts[0], 13, Theme.Text);
            Grid.SetColumn(t, 1);
            row.Children.Add(t);
            string host = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url;
            var hs = Txt(host, 12, Theme.Muted);
            hs.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(hs, 2);
            row.Children.Add(hs);
            _recent.Children.Add(Clickable(row, () => Navigate(url), new Thickness(8, 7, 10, 7), 9));
        }
    }
}
