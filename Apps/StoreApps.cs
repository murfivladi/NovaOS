using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Магазин приложений: каталог и модули (.dll).</summary>
public class StoreApp : AppBase
{
    readonly StackPanel _root = new() { Margin = new Thickness(24) };
    public override double PrefWidth => 920;
    public override double PrefHeight => 640;

    public StoreApp()
    {
        Children.Add(new ScrollViewer { Content = _root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        AppRegistry.Changed += Render;
        Render();
    }

    public override void OnClosed() => AppRegistry.Changed -= Render;

    void Render()
    {
        _root.Children.Clear();
        var hero = new Border
        {
            CornerRadius = new CornerRadius(20), Padding = new Thickness(28, 24, 28, 24), Margin = new Thickness(0, 0, 0, 22),
            Background = new LinearGradientBrush(Theme.Parse("#0E7490"), Theme.Parse("#6D28D9"), 20),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Магазин NovaOS", FontSize = 30, FontFamily = Theme.Display, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
                    Para("Приложения из каталога и модули сторонних разработчиков. Установка мгновенная, удалить можно в любой момент.", 14, B(255, 255, 255, 0xD0))
                }
            }
        };
        _root.Children.Add(hero);

        _root.Children.Add(Section("Приложения"));
        var grid = new WrapPanel();
        foreach (var a in AppRegistry.All.Where(x => x.Store)) grid.Children.Add(AppCard(a));
        _root.Children.Add(grid);

        _root.Children.Add(Section("Модули"));
        _root.Children.Add(Para("Модуль — это .dll с классом, унаследованным от AppBase и помеченным атрибутом [NovaApp]. Пример: папка Modules/HelloModule в исходниках.", 13));
        var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 12) };
        acts.Children.Add(Btn("Установить модуль…", AddModule, "", primary: true));
        acts.Children.Add(Btn("Папка модулей", () =>
        {
            Directory.CreateDirectory(AppRegistry.ModulesDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppRegistry.ModulesDir}\"") { UseShellExecute = true });
        }, ""));
        acts.Children.Add(Btn("Обновить", AppRegistry.LoadModules, ""));
        _root.Children.Add(acts);
        if (AppRegistry.Modules.Count == 0) _root.Children.Add(Txt("Модули не установлены", 13, Theme.Muted));
        foreach (var m in AppRegistry.Modules)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ico(m.Ok ? "" : "", 15, m.Ok ? Theme.Success : Theme.Danger));
            var t = new StackPanel { Children = { Txt(m.File, 14, Theme.Text, FontWeights.SemiBold), Txt(m.Status, 12, Theme.Muted) } };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            _root.Children.Add(Card(g, 14, new Thickness(14, 10, 14, 10)));
        }
    }

    static TextBlock Section(string t)
    {
        var tb = Txt(t, 20, Theme.Text, FontWeights.SemiBold);
        tb.Margin = new Thickness(0, 8, 0, 12);
        return tb;
    }

    Border AppCard(AppInfo a)
    {
        bool inst = AppRegistry.IsInstalled(a);
        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(new Border
        {
            Width = 56, Height = 56, CornerRadius = new CornerRadius(16), Background = TileBrush(a.Tint), Child = Ico(a.Glyph, 24, Brushes.White),
            Effect = new DropShadowEffect { Color = a.Tint, BlurRadius = 20, ShadowDepth = 0, Opacity = .45 }
        });
        top.Children.Add(new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Txt(a.Name, 16, Theme.Text, FontWeights.SemiBold), Txt(a.Category, 12, Theme.Muted) } });
        sp.Children.Add(top);
        var d = Para(a.Description, 12.5);
        d.Margin = new Thickness(0, 12, 0, 14);
        d.Height = 52;
        sp.Children.Add(d);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (!inst)
        {
            var bar = new Border { Height = 4, Width = 0, CornerRadius = new CornerRadius(2), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left };
            Border btn = null;
            btn = Btn("Установить", () =>
            {
                btn.IsHitTestVisible = false;
                ((TextBlock)((StackPanel)btn.Child).Children[^1]).Text = "Установка…";
                sp.Children.Add(bar);
                Anim(bar, WidthProperty, 230, 900, 0, done: () =>
                {
                    AppRegistry.Install(a.Id);
                    Sound.Play("notify");
                    Os.Notify("Установлено", $"«{a.Name}» теперь в доке и лаунчере", a.Glyph);
                });
            }, "", primary: true);
            row.Children.Add(btn);
        }
        else
        {
            row.Children.Add(Btn("Открыть", () => Os.Open(a.Id), "", primary: true));
            row.Children.Add(Btn("Удалить", () => AppRegistry.Uninstall(a.Id), ""));
        }
        sp.Children.Add(row);
        var card = Card(sp, 18);
        card.Width = 270;
        card.Margin = new Thickness(0, 0, 14, 14);
        return card;
    }

    void AddModule()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Модули NovaOS|*.dll", Title = "Установить модуль" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            Directory.CreateDirectory(AppRegistry.ModulesDir);
            File.Copy(dlg.FileName, System.IO.Path.Combine(AppRegistry.ModulesDir, System.IO.Path.GetFileName(dlg.FileName)), true);
            AppRegistry.LoadModules();
            Os.Notify("Модуль установлен", System.IO.Path.GetFileName(dlg.FileName), "");
        }
        catch (Exception e) { Os.Notify("Не удалось установить модуль", e.Message); }
    }
}

/// <summary>Погода (Open-Meteo).</summary>
public class WeatherApp : AppBase
{
    readonly StackPanel _body = new() { Margin = new Thickness(24, 10, 24, 24) };
    readonly TextBox _city;
    static readonly CultureInfo Ru = new("ru-RU");
    public override double PrefWidth => 640;
    public override double PrefHeight => 600;

    public WeatherApp(string city)
    {
        Background = new LinearGradientBrush(C(0x08, 0x2F, 0x49, 0xF0), C(0x05, 0x08, 0x14, 0xF4), 90);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        _city = new TextBox { Text = city ?? Settings.Current.WeatherCity, Margin = new Thickness(24, 16, 24, 6) };
        _city.KeyDown += (s, e) => { if (e.Key == Key.Enter) _ = Load(); };
        Children.Add(_city);
        var sv = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(sv, 1);
        Children.Add(sv);
        _ = Load();
    }

    async Task Load()
    {
        _body.Children.Clear();
        _body.Children.Add(Txt("Загрузка…", 14, Theme.Muted));
        try
        {
            var p = await Weather.Find(_city.Text);
            if (p == null) { _body.Children.Clear(); _body.Children.Add(Txt("Город не найден", 14, Theme.Muted)); return; }
            var r = await Weather.Get(p);
            Settings.Current.WeatherCity = _city.Text;
            Settings.Save();
            SetTitle($"{p.Name} — Погода");
            _body.Children.Clear();
            var now = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 24) };
            var ic = Ico(Weather.Glyph(r.Code, r.IsDay), 64, Brushes.White);
            ic.Effect = AccentGlow(30, .7);
            now.Children.Add(ic);
            now.Children.Add(new TextBlock { Text = $"{r.Temp:0}°", FontSize = 86, FontWeight = FontWeights.Thin, FontFamily = Theme.Display, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center });
            foreach (var line in new[] { $"{p.Name}, {p.Country}", Weather.Describe(r.Code), $"Ощущается {r.Feels:0}° · ветер {r.Wind:0} м/с · влажность {r.Humidity}%" })
            {
                var t = Txt(line, 15, Theme.Muted);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                now.Children.Add(t);
            }
            _body.Children.Add(now);
            foreach (var d in r.Days)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(Txt(d.Date.Date == DateTime.Today ? "Сегодня" : d.Date.ToString("ddd, d MMM", Ru), 14, Theme.Text));
                var i = Ico(Weather.Glyph(d.Code), 16, Theme.Accent); Grid.SetColumn(i, 1); g.Children.Add(i);
                var ds = Txt(Weather.Describe(d.Code), 13, Theme.Muted); Grid.SetColumn(ds, 2); g.Children.Add(ds);
                var tt = Txt($"{d.Min:0}° … {d.Max:0}°", 14, Theme.Text, FontWeights.SemiBold); Grid.SetColumn(tt, 3); g.Children.Add(tt);
                _body.Children.Add(Card(g, 14, new Thickness(16, 12, 16, 12)));
            }
        }
        catch (Exception e)
        {
            _body.Children.Clear();
            _body.Children.Add(Para("Не удалось получить погоду: " + e.Message, 14));
        }
    }
}

/// <summary>Часы: таймер, секундомер, мировое время.</summary>
public class ClockApp : AppBase
{
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly Stopwatch _sw = new();
    readonly TextBlock _swText, _timerText, _world;
    readonly StackPanel _laps = new();
    DateTime? _timerEnd;
    TimeSpan _timerLeft = TimeSpan.FromMinutes(5);
    public override double PrefWidth => 560;
    public override double PrefHeight => 640;

    public ClockApp()
    {
        var sp = new StackPanel { Margin = new Thickness(24) };
        sp.Children.Add(Txt("ТАЙМЕР", 11, Theme.Muted, FontWeights.SemiBold));
        _timerText = Big();
        sp.Children.Add(_timerText);
        var tr = new WrapPanel();
        foreach (var m in new[] { 1, 5, 10, 25 }) { int mm = m; tr.Children.Add(Btn($"{m} мин", () => { _timerEnd = null; _timerLeft = TimeSpan.FromMinutes(mm); })); }
        tr.Children.Add(Btn("Старт / пауза", () =>
        {
            if (_timerEnd == null) _timerEnd = DateTime.Now + _timerLeft;
            else { _timerLeft = _timerEnd.Value - DateTime.Now; _timerEnd = null; }
        }, "", primary: true));
        sp.Children.Add(tr);

        sp.Children.Add(Gap(Txt("СЕКУНДОМЕР", 11, Theme.Muted, FontWeights.SemiBold)));
        _swText = Big();
        sp.Children.Add(_swText);
        var sr = new WrapPanel();
        sr.Children.Add(Btn("Старт / стоп", () => { if (_sw.IsRunning) _sw.Stop(); else _sw.Start(); }, "", primary: true));
        sr.Children.Add(Btn("Круг", () => { if (_sw.IsRunning) _laps.Children.Insert(0, Txt($"Круг {_laps.Children.Count + 1}:  {Fmt(_sw.Elapsed)}", 13, Theme.Muted)); }));
        sr.Children.Add(Btn("Сброс", () => { _sw.Reset(); _laps.Children.Clear(); }));
        sp.Children.Add(sr);
        sp.Children.Add(_laps);

        sp.Children.Add(Gap(Txt("МИРОВОЕ ВРЕМЯ", 11, Theme.Muted, FontWeights.SemiBold)));
        _world = new TextBlock { FontSize = 14, Foreground = Theme.Text, LineHeight = 24, Margin = new Thickness(0, 6, 0, 0) };
        sp.Children.Add(_world);
        Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _t.Tick += (s, e) => Tick();
        _t.Start();
    }

    static TextBlock Big() => new() { FontSize = 54, FontWeight = FontWeights.Light, FontFamily = Theme.Display, Foreground = Theme.Text, Margin = new Thickness(0, 0, 0, 8) };
    static FrameworkElement Gap(FrameworkElement e) { e.Margin = new Thickness(0, 26, 0, 0); return e; }
    static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds / 10:00}";

    public override void OnClosed() => _t.Stop();

    void Tick()
    {
        _swText.Text = Fmt(_sw.Elapsed);
        var left = _timerEnd is DateTime end ? end - DateTime.Now : _timerLeft;
        if (_timerEnd != null && left <= TimeSpan.Zero)
        {
            _timerEnd = null;
            _timerLeft = TimeSpan.FromMinutes(5);
            Sound.Play("startup");
            Os.Notify("Таймер", "Время вышло!", "");
            left = TimeSpan.Zero;
        }
        _timerText.Text = $"{(int)left.TotalMinutes:00}:{Math.Max(0, left.Seconds):00}";
        var zones = new (string, string)[] { ("Москва", "Russian Standard Time"), ("Рим", "W. Europe Standard Time"), ("Лондон", "GMT Standard Time"), ("Нью-Йорк", "Eastern Standard Time"), ("Токио", "Tokyo Standard Time") };
        _world.Text = string.Join("\n", zones.Select(z =>
        {
            try { return $"{z.Item1,-10}  {TimeZoneInfo.ConvertTime(DateTime.Now, TimeZoneInfo.FindSystemTimeZoneById(z.Item2)):HH:mm}"; }
            catch { return z.Item1; }
        }));
    }
}

/// <summary>Неоновый синтезатор: клавиши мышью или с клавиатуры (A S D F G H J K, W E T Y U).</summary>
public class SynthApp : AppBase
{
    static readonly (string Key, Key K, double F, bool Black)[] Notes =
    {
        ("C", Key.A, 261.6, false), ("C#", Key.W, 277.2, true), ("D", Key.S, 293.7, false), ("D#", Key.E, 311.1, true),
        ("E", Key.D, 329.6, false), ("F", Key.F, 349.2, false), ("F#", Key.T, 370.0, true), ("G", Key.G, 392.0, false),
        ("G#", Key.Y, 415.3, true), ("A", Key.H, 440.0, false), ("A#", Key.U, 466.2, true), ("B", Key.J, 493.9, false), ("C²", Key.K, 523.3, false)
    };
    readonly Dictionary<Key, Border> _keys = new();
    public override double PrefWidth => 760;
    public override double PrefHeight => 420;

    public SynthApp()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Background = B(0x05, 0x06, 0x10, 0xF4);
        var hint = Txt("Играйте мышью или клавишами A S D F G H J K (чёрные — W E T Y U)", 13, Theme.Muted);
        hint.Margin = new Thickness(20, 16, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(hint);
        var white = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 30, 0, 0) };
        var black = new Canvas { Width = 8 * 76, Height = 230, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 30, 0, 0) };
        int wi = 0;
        foreach (var n in Notes)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(0, 0, 10, 10), BorderBrush = Theme.Accent, BorderThickness = new Thickness(1),
                Background = n.Black ? B(0x10, 0x12, 0x20) : B(0xE8, 0xEC, 0xF8), Cursor = Cursors.Hand,
                Child = new TextBlock { Text = $"{n.Key}\n{n.K}", TextAlignment = TextAlignment.Center, FontSize = 11, Foreground = n.Black ? Theme.Muted : B(0x40, 0x44, 0x55), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10) }
            };
            var note = n;
            b.MouseLeftButtonDown += (s, e) => { Play(note.K); e.Handled = true; };
            if (n.Black)
            {
                b.Width = 46; b.Height = 140;
                Canvas.SetLeft(b, wi * 76 - 23);
                black.Children.Add(b);
            }
            else
            {
                b.Width = 72; b.Height = 230; b.Margin = new Thickness(2, 0, 2, 0);
                white.Children.Add(b);
                wi++;
            }
            _keys[n.K] = b;
        }
        Children.Add(white);
        Children.Add(black);
        PreviewKeyDown += (s, e) => { if (_keys.ContainsKey(e.Key) && !e.IsRepeat) { Play(e.Key); e.Handled = true; } };
        MouseDown += (s, e) => Focus();
    }

    void Play(Key k)
    {
        var n = Notes.First(x => x.K == k);
        Sound.PlayNote(n.F);
        var b = _keys[k];
        b.Effect = AccentGlow(30, 1);
        var bg = b.Background;
        b.Background = Theme.Accent;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        t.Tick += (s, e) => { t.Stop(); b.Background = bg; b.Effect = null; };
        t.Start();
    }
}
