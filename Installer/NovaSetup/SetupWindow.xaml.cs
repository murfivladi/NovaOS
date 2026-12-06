using System.IO;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using NovaOS.Core;
using static NovaOS.Core.Ui;
using Shapes = System.Windows.Shapes;

namespace NovaSetup;

/// <summary>Анимированный установщик NovaOS: приветствие → установка → готово.</summary>
public partial class SetupWindow : Window
{
    readonly string _version;
    string _dir;
    bool _desktop = true, _launch = true;
    readonly Grid _page = new() { Margin = new Thickness(44, 40, 44, 34) };
    Shapes.Path _ringArc;
    TextBlock _pct, _status, _file;
    double _shownProgress;

    public SetupWindow()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(3, 0, 0);
        _version = $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        _dir = InstallInfo.InstalledDir() ?? InstallInfo.DefaultDir;
        Build();
        Welcome();
    }

    // =====================================================================
    //  Каркас: стеклянная карточка, живой фон, логотип слева
    // =====================================================================
    void Build()
    {
        var card = new Border
        {
            Margin = new Thickness(20), CornerRadius = new CornerRadius(26), BorderThickness = new Thickness(1),
            BorderBrush = B(255, 255, 255, 0x2A), ClipToBounds = true,
            Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 0, Opacity = .75 }
        };
        var g = new Grid();
        g.SizeChanged += (s, e) => g.Clip = new RectangleGeometry(new Rect(g.RenderSize), 25, 25);
        g.Children.Add(new Border { Background = new LinearGradientBrush(Theme.Parse("#05060F"), Theme.Parse("#0E0B2A"), 60) });
        g.Children.Add(Blob("#00D2FF", HorizontalAlignment.Left, VerticalAlignment.Top, 17));
        g.Children.Add(Blob("#7B2FF7", HorizontalAlignment.Right, VerticalAlignment.Bottom, 23));

        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
        cols.ColumnDefinitions.Add(new ColumnDefinition());
        cols.Children.Add(Side());
        Grid.SetColumn(_page, 1);
        cols.Children.Add(_page);
        g.Children.Add(cols);

        var close = IconBtn("", "Закрыть", () => { if (CanClose) Close(); }, 11);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = new Thickness(0, 12, 12, 0);
        g.Children.Add(close);

        card.Child = g;
        card.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Root.Children.Add(card);

        Opacity = 0;
        Loaded += (s, e) => Anim(this, OpacityProperty, 1, 400);
    }

    bool CanClose = true;

    static Shapes.Ellipse Blob(string color, HorizontalAlignment h, VerticalAlignment v, double seconds)
    {
        var c = Theme.Parse(color);
        var tt = new TranslateTransform();
        var e = new Shapes.Ellipse
        {
            Width = 620, Height = 520, Margin = new Thickness(-260), HorizontalAlignment = h, VerticalAlignment = v, RenderTransform = tt,
            Fill = new RadialGradientBrush { GradientStops = { new GradientStop(WithAlpha(c, 0x70), 0), new GradientStop(WithAlpha(c, 0), 1) } }
        };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-90, 90, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(70, -70, TimeSpan.FromSeconds(seconds * .8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        return e;
    }

    UIElement Side()
    {
        var logo = new Grid { Width = 170, Height = 170 };
        logo.Children.Add(Ring(170, 2.5, "#5BE7FF", 4, 0));
        logo.Children.Add(Ring(132, 1.5, "#A78BFA", 6.5, 90, reverse: true));
        logo.Children.Add(Ring(100, 1, "#5BE7FF", 9, 45));
        var core = new TextBlock
        {
            Text = "◆", FontSize = 52, Foreground = B(Theme.Parse("#5BE7FF")), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { Color = Theme.Parse("#5BE7FF"), BlurRadius = 40, ShadowDepth = 0, Opacity = 1 },
            RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform()
        };
        var st = (ScaleTransform)core.RenderTransform;
        var pulse = new DoubleAnimation(1, 1.12, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
        logo.Children.Add(core);

        var name = new TextBlock { Text = "N O V A   O S", FontSize = 24, FontWeight = FontWeights.Light, FontFamily = Theme.Display, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 4) };
        var ver = Txt("Версия " + _version, 13, Theme.Muted);
        ver.HorizontalAlignment = HorizontalAlignment.Center;
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { logo, name, ver } };
        return new Border { Child = sp, BorderBrush = B(255, 255, 255, 0x14), BorderThickness = new Thickness(0, 0, 1, 0) };
    }

    static Shapes.Ellipse Ring(double size, double thick, string color, double seconds, double start, bool reverse = false)
    {
        var rt = new RotateTransform(start);
        var e = new Shapes.Ellipse
        {
            Width = size, Height = size, StrokeThickness = thick, RenderTransformOrigin = new Point(.5, .5), RenderTransform = rt,
            Stroke = new LinearGradientBrush(Theme.Parse(color), Colors.Transparent, 0)
        };
        rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(start, start + (reverse ? -360 : 360), TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever });
        return e;
    }

    void ShowPage(UIElement content)
    {
        _page.Children.Clear();
        var tt = new TranslateTransform(30, 0);
        var host = new Grid { RenderTransform = tt, Opacity = 0, Children = { content } };
        _page.Children.Add(host);
        Anim(host, OpacityProperty, 1, 350);
        Anim(tt, TranslateTransform.XProperty, 0, 420);
    }

    static TextBlock H1(string t) => new() { Text = t, FontSize = 30, FontFamily = Theme.Display, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, TextWrapping = TextWrapping.Wrap };

    static StackPanel Buttons(params UIElement[] b)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -8, 0) };
        foreach (var x in b) sp.Children.Add(x);
        return sp;
    }

    // =====================================================================
    //  1. Приветствие
    // =====================================================================
    void Welcome()
    {
        var existing = InstallInfo.InstalledVersion();
        var sp = new StackPanel();
        sp.Children.Add(H1(existing != null ? $"Обновление NovaOS до {_version}" : "Установка NovaOS"));
        var sub = Para(existing != null
            ? $"Найдена установленная версия {existing}. Она будет обновлена — ваши файлы, пользователи и настройки сохранятся."
            : "Футуристичная операционная система внутри приложения для Windows 11.", 14);
        sub.Margin = new Thickness(0, 8, 0, 22);
        sp.Children.Add(sub);

        (string g, string t)[] features =
        {
            ("", "Окна, рабочие столы, обзор и живые обои"),
            ("", "ИИ-ассистент Nova на polza.ai"),
            ("", "Браузер, файлы, терминал, магазин приложений"),
            ("", "Обновления из GitHub Releases, как в Windows Update"),
        };
        foreach (var (g, t) in features)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Background = Theme.AccentFaint, Child = Ico(g, 14, Theme.Accent) });
            row.Children.Add(new TextBlock { Text = t, FontSize = 14, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            sp.Children.Add(row);
        }

        var path = Txt(_dir, 12.5, Theme.Muted);
        var pathRow = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition());
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pathRow.Children.Add(new StackPanel { Children = { Txt("ПАПКА УСТАНОВКИ", 11, Theme.Muted, FontWeights.SemiBold), path } });
        if (existing == null)
        {
            var change = Btn("Изменить…", () =>
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Куда установить NovaOS" };
                if (dlg.ShowDialog() == true) { _dir = System.IO.Path.Combine(dlg.FolderName, "NovaOS"); path.Text = _dir; }
            });
            Grid.SetColumn(change, 1);
            pathRow.Children.Add(change);
        }
        sp.Children.Add(pathRow);

        sp.Children.Add(ToggleRow("Ярлык на рабочем столе", true, v => _desktop = v));
        sp.Children.Add(ToggleRow("Запустить NovaOS после установки", true, v => _launch = v));

        var layout = new Grid();
        layout.Children.Add(sp);
        layout.Children.Add(Buttons(Btn("Отмена", Close), Btn(existing != null ? "Обновить" : "Установить", () => _ = Install(), "", primary: true)));
        ShowPage(layout);
    }

    static UIElement ToggleRow(string text, bool on, Action<bool> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(Toggle(on, changed));
        row.Children.Add(new TextBlock { Text = text, FontSize = 13.5, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        return row;
    }

    // =====================================================================
    //  2. Установка
    // =====================================================================
    void InstallingPage()
    {
        const double S = 190, T = 9;
        var ring = new Grid { Width = S, Height = S, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 26) };
        ring.Children.Add(new Shapes.Ellipse { Stroke = B(255, 255, 255, 0x14), StrokeThickness = T });
        _ringArc = new Shapes.Path
        {
            Stroke = new LinearGradientBrush(Theme.Parse("#5BE7FF"), Theme.Parse("#A78BFA"), 45), StrokeThickness = T,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Effect = new DropShadowEffect { Color = Theme.Parse("#5BE7FF"), BlurRadius = 22, ShadowDepth = 0, Opacity = .9 }
        };
        ring.Children.Add(_ringArc);
        _pct = new TextBlock { FontSize = 40, FontWeight = FontWeights.Light, FontFamily = Theme.Display, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Text = "0%" };
        ring.Children.Add(_pct);
        _status = Txt("Подготовка…", 16, Theme.Text, FontWeights.SemiBold);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _file = Txt("", 12, Theme.Muted);
        _file.HorizontalAlignment = HorizontalAlignment.Center;
        _file.MaxWidth = 460;
        _shownProgress = 0;
        ShowPage(new StackPanel { Children = { H1("Установка…"), ring, _status, _file } });
    }

    void SetProgress(double p, string status = null, string file = null)
    {
        if (status != null) _status.Text = status;
        if (file != null) _file.Text = file;
        _shownProgress = Math.Max(_shownProgress, Math.Clamp(p, 0, 1));
        _ringArc.Data = Arc(190, 9, _shownProgress);
        _pct.Text = $"{_shownProgress * 100:0}%";
    }

    async Task Install()
    {
        var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");
        if (payload == null)
        {
            Error("Этот установщик собран без файлов NovaOS (payload.zip). Соберите его через GitHub Actions или скрипт build-installer.ps1.");
            return;
        }
        // NovaOS из этой папки не должна быть запущена — её файлы заняты
        var running = Process.GetProcessesByName("NovaOS").Where(p =>
        {
            try { return p.MainModule?.FileName?.StartsWith(_dir, StringComparison.OrdinalIgnoreCase) == true; } catch { return false; }
        }).ToList();
        if (running.Count > 0)
        {
            Error("NovaOS сейчас запущена. Выключите её (кнопка питания → «Выключить») и нажмите «Повторить».", retry: true);
            return;
        }

        CanClose = false;
        InstallingPage();
        try
        {
            var dir = _dir;
            await Task.Run(() =>
            {
                Directory.CreateDirectory(dir);
                using var zip = new ZipArchive(payload, ZipArchiveMode.Read);
                var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    var target = System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, e.FullName));
                    if (!target.StartsWith(System.IO.Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) continue; // защита от «../»
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
                    e.ExtractToFile(target, true);
                    double p = .9 * (i + 1) / entries.Count;
                    var name = e.FullName;
                    if (i % 4 == 0 || i == entries.Count - 1)
                        Dispatcher.Invoke(() => SetProgress(p, "Копирование файлов…", name));
                }
            });

            SetProgress(.93, "Регистрация в системе…", "Запись в «Приложения и возможности»");
            var exe = System.IO.Path.Combine(dir, InstallInfo.ExeName);
            File.WriteAllText(System.IO.Path.Combine(dir, InstallInfo.Marker), "installed");
            InstallInfo.WriteRegistry(dir, _version, InstallInfo.DirSize(dir));
            await Task.Delay(250);

            SetProgress(.97, "Создание ярлыков…", "Меню «Пуск»" + (_desktop ? " и рабочий стол" : ""));
            try
            {
                InstallInfo.CreateShortcut(InstallInfo.StartMenuShortcut, exe, "NovaOS — операционная система будущего");
                if (_desktop) InstallInfo.CreateShortcut(InstallInfo.DesktopShortcut, exe, "NovaOS — операционная система будущего");
            }
            catch { /* ярлыки не критичны */ }
            await Task.Delay(250);
            SetProgress(1, "Готово", "");
            await Task.Delay(500);
            Done(exe);
        }
        catch (Exception e)
        {
            Error("Не удалось установить NovaOS: " + e.Message, retry: true);
        }
        finally { CanClose = true; }
    }

    // =====================================================================
    //  3. Готово / ошибка
    // =====================================================================
    void Done(string exe)
    {
        var check = new Grid { Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Left, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(.3, .3) };
        check.Children.Add(new Shapes.Ellipse { Fill = new LinearGradientBrush(Theme.Parse("#22C55E"), Theme.Parse("#5BE7FF"), 45), Effect = new DropShadowEffect { Color = Theme.Parse("#4ADE80"), BlurRadius = 34, ShadowDepth = 0, Opacity = .8 } });
        check.Children.Add(Ico("", 42, Brushes.White));
        var st = (ScaleTransform)check.RenderTransform;
        var back = new BackEase { Amplitude = .5, EasingMode = EasingMode.EaseOut };
        Anim(st, ScaleTransform.ScaleXProperty, 1, 500, ease: back);
        Anim(st, ScaleTransform.ScaleYProperty, 1, 500, ease: back);

        var sp = new StackPanel { Children = { check } };
        var h = H1("NovaOS установлена");
        h.Margin = new Thickness(0, 22, 0, 8);
        sp.Children.Add(h);
        sp.Children.Add(Para("Ярлык NovaOS — в меню «Пуск»" + (_desktop ? " и на рабочем столе" : "") + ". Удалить программу можно в «Параметры Windows → Приложения». Обновления приходят прямо в NovaOS: Параметры → Обновление.", 14));
        var layout = new Grid { Children = { sp } };
        void Finish(bool run)
        {
            if (run) try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = _dir }); } catch { }
            Anim(this, OpacityProperty, 0, 300, done: Close);
        }
        layout.Children.Add(Buttons(Btn("Закрыть", () => Finish(false)), Btn("Запустить NovaOS", () => Finish(true), "", primary: true)));
        ShowPage(layout);
        if (_launch)
        {
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            t.Tick += (s, e) => { t.Stop(); if (IsVisible) Finish(true); };
            t.Start();
        }
    }

    void Error(string text, bool retry = false)
    {
        var sp = new StackPanel();
        var ic = Ico("", 46, B(Theme.Parse("#F87171")));
        ic.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(ic);
        var h = H1("Не получилось");
        h.Margin = new Thickness(0, 16, 0, 8);
        sp.Children.Add(h);
        sp.Children.Add(Para(text, 14));
        var layout = new Grid { Children = { sp } };
        layout.Children.Add(retry ? Buttons(Btn("Закрыть", Close), Btn("Повторить", Welcome, "", primary: true)) : Buttons(Btn("Закрыть", Close, primary: true)));
        ShowPage(layout);
    }
}
