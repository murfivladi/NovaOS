using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Параметры: обои, акцент, эффекты, учётная запись, система.</summary>
public class SettingsApp : AppBase
{
    readonly StackPanel _nav;
    readonly ScrollViewer _page;
    readonly (string Glyph, string Name, Func<UIElement> Build)[] _pages;
    int _current;

    public override double PrefWidth => 860;
    public override double PrefHeight => 580;

    static readonly string[] Accents = { "#5BE7FF", "#A78BFA", "#F472B6", "#FB923C", "#FACC15", "#4ADE80", "#60A5FA", "#F87171", "#E2E8F0" };

    public SettingsApp(string page = null)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        ColumnDefinitions.Add(new ColumnDefinition());
        _pages = new (string, string, Func<UIElement>)[]
        {
            ("", "Оформление", Appearance),
            ("", "Учётные записи", Account),
            ("\uE734", "Nova (ИИ)", NovaPage),
            ("", "Система", SystemPage),
            ("\uE895", "Обновление", UpdatePage),
            ("", "О NovaOS", About),
        };
        _nav = new StackPanel { Margin = new Thickness(10, 14, 10, 10) };
        Children.Add(new Border { Child = _nav, BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 0, 1, 0) });
        _page = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(_page, 1);
        Children.Add(_page);
        Show(PageIndex(page));
        Updater.Changed += RefreshUpdatePage;
    }

    int PageIndex(string page) => page switch
    {
        "nova" => 2, "update" => 4, "account" => 1, "system" => 3, _ => 0
    };

    public override void OnArgument(string arg) => Show(PageIndex(arg));

    public override void OnClosed() => Updater.Changed -= RefreshUpdatePage;

    void RefreshUpdatePage()
    {
        if (_pages[_current].Build == UpdatePage) _page.Content = UpdatePage();
    }

    UIElement NovaPage()
    {
        var sp = Page("Nova", "ИИ-ассистент на polza.ai");
        sp.Children.Add(Section("API-ключ polza.ai"));
        sp.Children.Add(Para("Ключ хранится зашифрованным средствами Windows (DPAPI) и расшифровывается только под вашей учётной записью Windows. Сейчас: " + NovaAI.MaskedKey, 13));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var key = new PasswordBox { Width = 320, Margin = new Thickness(0, 0, 10, 0) };
        row.Children.Add(key);
        row.Children.Add(Btn("Сохранить", () =>
        {
            if (string.IsNullOrWhiteSpace(key.Password)) return;
            NovaAI.Key = key.Password;
            Os.Notify("Ключ сохранён", "Nova готова к работе", "\uE734");
            Show(_current);
        }, "\uE74E", primary: true));
        if (NovaAI.HasKey) row.Children.Add(Btn("Удалить ключ", () => { NovaAI.Key = null; Show(_current); }, "\uE74D"));
        sp.Children.Add(row);
        var get = Btn("Получить ключ на polza.ai", () => Os.Open("browser", "https://polza.ai"), "\uE774");
        get.HorizontalAlignment = HorizontalAlignment.Left;
        get.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(get);

        sp.Children.Add(Section("Модель"));
        sp.Children.Add(Para("Идентификатор модели polza.ai, например openai/gpt-4o или anthropic/claude-sonnet-4-5-20250929. Список моделей можно загрузить по ключу.", 13));
        var mrow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var model = new TextBox { Width = 320, Text = Settings.Current.AiModel, FontFamily = Theme.Mono, Margin = new Thickness(0, 0, 10, 0) };
        mrow.Children.Add(model);
        mrow.Children.Add(Btn("Применить", () => { Settings.Current.AiModel = model.Text.Trim(); Settings.Save(); Os.Notify("Модель", Settings.Current.AiModel, "\uE734"); }));
        var list = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        mrow.Children.Add(Btn("Загрузить список", async () =>
        {
            list.Children.Clear();
            list.Children.Add(Txt("Загрузка…", 12, Theme.Muted));
            try
            {
                var models = await NovaAI.Models();
                list.Children.Clear();
                var pref = new[] { "gpt", "claude", "gemini", "deepseek", "qwen", "grok", "llama", "mistral" };
                foreach (var m in models.Where(x => pref.Any(p => x.Contains(p, StringComparison.OrdinalIgnoreCase))).Take(60))
                {
                    var id = m;
                    var chip = Clickable(Txt(m, 12, Theme.Text), () => { model.Text = id; Settings.Current.AiModel = id; Settings.Save(); }, new Thickness(10, 5, 10, 5), 10, Theme.Card, Theme.Hover);
                    chip.Margin = new Thickness(0, 0, 6, 6);
                    list.Children.Add(chip);
                }
                if (list.Children.Count == 0) list.Children.Add(Txt("Модели не найдены — проверьте ключ", 12, Theme.Muted));
            }
            catch (Exception e) { list.Children.Clear(); list.Children.Add(Txt("Ошибка: " + e.Message, 12, Theme.Muted)); }
        }, "\uE896"));
        sp.Children.Add(mrow);
        sp.Children.Add(list);

        sp.Children.Add(Section("Возможности"));
        sp.Children.Add(Row("Управление системой", "Nova может открывать приложения, создавать файлы, менять настройки, узнавать погоду. Удаление всегда подтверждается вами.",
            Toggle(Settings.Current.AiTools, v => { Settings.Current.AiTools = v; Settings.Save(); })));
        var open = Btn("Открыть Nova", () => Os.Open("nova"), "\uE734", primary: true);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(open);
        return sp;
    }

    UIElement UpdatePage()
    {
        var sp = Page("Обновление NovaOS", $"Установлена версия {AppVersion.Text}");
        var st = Updater.Status;
        string glyph = st switch
        {
            Updater.State.Available => "\uE896", Updater.State.Ready => "\uE777", Updater.State.Error => "\uE783",
            Updater.State.UpToDate => "\uE73E", _ => "\uE895"
        };
        var icon = Ico(glyph, 38, st == Updater.State.Error ? Theme.Danger : Theme.Accent);
        icon.Effect = AccentGlow(24, .7);
        if (st is Updater.State.Checking or Updater.State.Downloading)
        {
            var rt = new RotateTransform();
            icon.RenderTransformOrigin = new Point(.5, .5);
            icon.RenderTransform = rt;
            rt.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        }
        var title = st switch
        {
            Updater.State.Idle => "Проверьте наличие обновлений",
            Updater.State.Checking => "Проверка обновлений…",
            Updater.State.UpToDate => "У вас последняя версия",
            Updater.State.Available => $"Доступно обновление: NovaOS {Updater.Latest?.Version}",
            Updater.State.Downloading => "Загрузка обновления",
            Updater.State.Ready => "Требуется перезагрузка",
            Updater.State.Installing => "Установка обновления…",
            _ => "Не удалось выполнить проверку"
        };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(icon);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Txt(title, 18, Theme.Text, FontWeights.SemiBold));
        var sub = Settings.Current.LastUpdateCheck == default ? "Проверок ещё не было" : "Последняя проверка: " + Settings.Current.LastUpdateCheck.ToString("d MMMM, HH:mm", new System.Globalization.CultureInfo("ru-RU"));
        texts.Children.Add(Para(string.IsNullOrEmpty(Updater.Message) || st == Updater.State.Idle ? sub : Updater.Message, 13));
        if (st == Updater.State.Downloading)
        {
            var track = new Grid { Height = 6, Margin = new Thickness(0, 10, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Theme.Hover });
            var fill = new Border { CornerRadius = new CornerRadius(3), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Effect = AccentGlow(8, .8) };
            track.Children.Add(fill);
            track.SizeChanged += (o, e) => fill.Width = track.ActualWidth * Updater.Progress;
            texts.Children.Add(track);
        }
        Grid.SetColumn(texts, 1);
        g.Children.Add(texts);
        sp.Children.Add(Card(g, 18, new Thickness(20)));

        var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        switch (st)
        {
            case Updater.State.Available:
                acts.Children.Add(Btn("Скачать и установить", () => _ = Updater.Download(), "\uE896", primary: true));
                break;
            case Updater.State.Downloading:
                acts.Children.Add(Btn("Отмена", Updater.CancelDownload));
                break;
            case Updater.State.Ready:
                acts.Children.Add(Btn("Перезагрузить сейчас", Os.Shell.InstallUpdateAndRestart, "\uE777", primary: true));
                break;
            case Updater.State.Checking:
            case Updater.State.Installing:
                break;
            default:
                acts.Children.Add(Btn("Проверить наличие обновлений", () => _ = Updater.Check(), "\uE895", primary: true));
                break;
        }
        sp.Children.Add(acts);

        if (Updater.Latest != null && st is Updater.State.Available or Updater.State.Downloading or Updater.State.Ready)
        {
            sp.Children.Add(Section("Что нового"));
            var notes = Para(string.IsNullOrWhiteSpace(Updater.Latest.Notes) ? "Описание не указано." : Updater.Latest.Notes.Replace("**", "").Replace("## ", "").Replace("* ", "• "), 13);
            sp.Children.Add(Card(notes, 14));
        }

        if (!Updater.IsInstalled)
            sp.Children.Add(Card(Para("Сейчас NovaOS запущена из исходников (dotnet run). Проверять обновления можно, а устанавливать — только в версии, поставленной через NovaSetup.exe.", 12.5), 14));

        sp.Children.Add(Section("Параметры"));
        sp.Children.Add(Row("Проверять автоматически", "Раз в несколько часов NovaOS проверит GitHub Releases и сообщит о новой версии.",
            Toggle(Settings.Current.AutoUpdateCheck, v => { Settings.Current.AutoUpdateCheck = v; Settings.Save(); })));
        var rrow = new StackPanel { Orientation = Orientation.Horizontal };
        var repo = new TextBox { Width = 300, Text = Updater.Repo, FontFamily = Theme.Mono, Margin = new Thickness(0, 0, 10, 0) };
        rrow.Children.Add(repo);
        rrow.Children.Add(Btn("Сохранить", () => { Settings.Current.UpdateRepo = repo.Text.Trim(); Settings.Save(); Os.Notify("Источник обновлений", Updater.Repo, "\uE895"); }));
        sp.Children.Add(Row("Источник обновлений", "Репозиторий GitHub (owner/repo). В сборках из GitHub Actions указывается автоматически.", rrow));
        return sp;
    }

    void Show(int i)
    {
        _current = i;
        _nav.Children.Clear();
        for (int k = 0; k < _pages.Length; k++)
        {
            bool on = k == i;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ico(_pages[k].Glyph, 15, on ? Theme.Accent : Theme.Muted);
            ic.Width = 24;
            row.Children.Add(ic);
            row.Children.Add(new Border { Width = 10 });
            row.Children.Add(Txt(_pages[k].Name, 13.5, on ? Theme.Text : Theme.Muted, on ? FontWeights.SemiBold : FontWeights.Normal));
            int idx = k;
            var item = Clickable(row, () => Show(idx), new Thickness(12, 10, 12, 10), 10, on ? Theme.AccentFaint : null, on ? Theme.AccentFaint : null);
            item.Margin = new Thickness(0, 0, 0, 3);
            _nav.Children.Add(item);
        }
        _page.Content = _pages[i].Build();
    }

    static StackPanel Page(string title, string sub)
    {
        var sp = new StackPanel { Margin = new Thickness(28, 22, 28, 28) };
        sp.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = Theme.Display, Foreground = Theme.Text });
        var s = Txt(sub, 13, Theme.Muted);
        s.Margin = new Thickness(0, 2, 0, 18);
        sp.Children.Add(s);
        return sp;
    }

    static TextBlock Section(string t)
    {
        var tb = Txt(t.ToUpper(), 11, Theme.Muted, FontWeights.SemiBold);
        tb.Margin = new Thickness(0, 8, 0, 10);
        return tb;
    }

    static Border Row(string title, string desc, UIElement control)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(new StackPanel { Children = { Txt(title, 14, Theme.Text, FontWeights.SemiBold), Para(desc, 12.5) }, Margin = new Thickness(0, 0, 16, 0) });
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        return Card(g, 14, new Thickness(16, 14, 16, 14));
    }

    static void Apply() => Os.Shell.ApplySettings();

    UIElement Appearance()
    {
        var sp = Page("Оформление", "Живые обои, акцентный цвет и эффекты интерфейса");
        var s = Settings.Current;

        sp.Children.Add(Section("Обои"));
        var walls = new WrapPanel();
        for (int i = 0; i < Theme.Palettes.Length; i++)
        {
            var p = Theme.Palettes[i];
            bool on = s.Wallpaper == i;
            var preview = new Grid { Width = 150, Height = 88 };
            preview.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(p.Bg1, p.Bg2, 60) });
            preview.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new RadialGradientBrush(WithAlpha(p.A1, 0xC0), Colors.Transparent) { Center = new Point(.25, .3), GradientOrigin = new Point(.25, .3), RadiusX = .7, RadiusY = .9 }
            });
            preview.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new RadialGradientBrush(WithAlpha(p.A2, 0xA0), Colors.Transparent) { Center = new Point(.85, .85), GradientOrigin = new Point(.85, .85), RadiusX = .6, RadiusY = .8 }
            });
            preview.Children.Add(new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(on ? 2 : 1), BorderBrush = on ? Theme.Accent : Theme.Border });
            var name = Txt(p.Name, 12.5, on ? Theme.Text : Theme.Muted, on ? FontWeights.SemiBold : FontWeights.Normal);
            name.Margin = new Thickness(2, 7, 0, 0);
            int idx = i;
            var tile = Clickable(new StackPanel { Children = { preview, name } }, () => { Settings.Current.Wallpaper = idx; Apply(); Show(_current); }, new Thickness(4), 14);
            tile.Margin = new Thickness(0, 0, 8, 8);
            walls.Children.Add(tile);
        }
        sp.Children.Add(walls);

        sp.Children.Add(Section("Акцентный цвет"));
        var accents = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var hex in Accents)
        {
            var c = Theme.Parse(hex);
            bool on = string.Equals(s.Accent, hex, StringComparison.OrdinalIgnoreCase);
            var dot = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = B(c), Margin = new Thickness(0, 0, 10, 10),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(on ? 3 : 0), Cursor = System.Windows.Input.Cursors.Hand,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = on ? 18 : 8, ShadowDepth = 0, Opacity = .7 }
            };
            var h = hex;
            dot.MouseLeftButtonUp += (o, e) => { Settings.Current.Accent = h; Apply(); Show(_current); };
            accents.Children.Add(dot);
        }
        sp.Children.Add(accents);
        var custom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
        var hexBox = new TextBox { Width = 130, Text = s.Accent, FontFamily = Theme.Mono, Margin = new Thickness(0, 0, 10, 0) };
        custom.Children.Add(hexBox);
        custom.Children.Add(Btn("Свой цвет", () =>
        {
            if (!Theme.TryParse(hexBox.Text, out _)) { Os.Notify("Неверный цвет", "Пример: #FF2E97"); return; }
            Settings.Current.Accent = hexBox.Text.Trim();
            Apply();
            Show(_current);
        }));
        sp.Children.Add(custom);

        sp.Children.Add(Section("Эффекты"));
        sp.Children.Add(Row("Анимированный фон", "Плывущие туманности и мерцающие звёзды. Выключите на слабом компьютере.",
            Toggle(s.AnimatedBg, v => { Settings.Current.AnimatedBg = v; Apply(); })));
        sp.Children.Add(Row("Размытие под лаунчером", "Рабочий стол мягко размывается, когда открыт лаунчер.",
            Toggle(s.LauncherBlur, v => { Settings.Current.LauncherBlur = v; Settings.Save(); })));
        sp.Children.Add(Row("Системные звуки", "Мелодия загрузки, звуки уведомлений, блокировки и выключения.",
            Toggle(s.Sounds, v => { Settings.Current.Sounds = v; Settings.Save(); if (v) Sound.Play("notify"); })));
        sp.Children.Add(Row("Ночной свет", "Тёплый оттенок экрана для работы вечером.",
            Toggle(s.NightLight, v => { Settings.Current.NightLight = v; Apply(); })));
        return sp;
    }

    UIElement Account()
    {
        var sp = Page("Учётные записи", "Пользователи NovaOS: у каждого свои файлы, настройки и браузер");
        var me = Profiles.Current;

        // ----- Текущий пользователь -----
        var c = Theme.Parse(me.Color);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        head.Children.Add(new Border
        {
            Width = 76, Height = 76, CornerRadius = new CornerRadius(38),
            Background = new LinearGradientBrush(c, Color.FromRgb(0x7B, 0x2F, 0xF7), 45),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = 26, ShadowDepth = 0, Opacity = .6 },
            Child = new TextBlock { Text = me.Initial, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
        info.Children.Add(Txt(me.Name, 20, Theme.Text, FontWeights.SemiBold));
        info.Children.Add(Txt(me.HasPassword ? "Вход по паролю" : "Вход без пароля", 13, Theme.Muted));
        head.Children.Add(info);
        sp.Children.Add(head);

        sp.Children.Add(Section("Имя"));
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        var box = new TextBox { Text = me.Name, Width = 260, Margin = new Thickness(0, 0, 10, 0) };
        nameRow.Children.Add(box);
        nameRow.Children.Add(Btn("Сохранить", () =>
        {
            var v = box.Text.Trim();
            if (v.Length == 0) { Os.Notify("Имя не может быть пустым", "Введите хотя бы один символ"); return; }
            Profiles.Rename(me, v);
            Settings.Current.User = v;
            Apply();
            Show(_current);
        }, "", primary: true));
        sp.Children.Add(nameRow);

        sp.Children.Add(Section("Цвет аватара"));
        var colors = new WrapPanel();
        foreach (var hex in Accents)
        {
            var cc = Theme.Parse(hex);
            bool on = string.Equals(me.Color, hex, StringComparison.OrdinalIgnoreCase);
            var dot = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = B(cc), Margin = new Thickness(0, 0, 9, 0),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(on ? 3 : 0), Cursor = System.Windows.Input.Cursors.Hand
            };
            var h = hex;
            dot.MouseLeftButtonUp += (o, e) => { Profiles.SetColor(me, h); Apply(); Show(_current); };
            colors.Children.Add(dot);
        }
        sp.Children.Add(colors);

        sp.Children.Add(Section("Пароль"));
        var pw = new StackPanel { Orientation = Orientation.Horizontal };
        pw.Children.Add(Btn(me.HasPassword ? "Сменить пароль" : "Задать пароль", async () =>
        {
            if (me.HasPassword)
            {
                var old = await Os.AskPassword("Смена пароля", "Текущий пароль:");
                if (old == null) return;
                if (!Profiles.Verify(me, old)) { Sound.Play("error"); Os.Notify("Неверный пароль", "Пароль не изменён", ""); return; }
            }
            var p = await Os.AskPassword("Новый пароль", "Придумайте пароль (не короче 4 символов):", confirm: true);
            if (p == null) return;
            if (p.Length < 4) { Os.Notify("Слишком короткий пароль", "Нужно хотя бы 4 символа", ""); return; }
            Profiles.SetPassword(me, p);
            Os.Notify("Пароль сохранён", "Теперь вход по паролю", "");
            Show(_current);
        }, "", primary: !me.HasPassword));
        if (me.HasPassword)
            pw.Children.Add(Btn("Убрать пароль", async () =>
            {
                var old = await Os.AskPassword("Убрать пароль", "Введите текущий пароль:");
                if (old == null) return;
                if (!Profiles.Verify(me, old)) { Sound.Play("error"); Os.Notify("Неверный пароль", "Пароль не убран", ""); return; }
                Profiles.SetPassword(me, null);
                Show(_current);
            }));
        sp.Children.Add(pw);

        // ----- Остальные пользователи -----
        sp.Children.Add(Section("Другие пользователи"));
        foreach (var u in Profiles.Users.Where(x => x != me).ToList())
        {
            var uc = Theme.Parse(u.Color);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Margin = new Thickness(0, 0, 12, 0),
                Background = new LinearGradientBrush(uc, Color.FromRgb(0x7B, 0x2F, 0xF7), 45),
                Child = new TextBlock { Text = u.Initial, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Txt(u.Name, 14, Theme.Text, FontWeights.SemiBold), Txt(u.HasPassword ? "С паролем" : "Без пароля", 12, Theme.Muted) } };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            var acts = new StackPanel { Orientation = Orientation.Horizontal };
            var user = u;
            acts.Children.Add(Btn("Войти", () => Os.Shell.ShowLock(), ""));
            acts.Children.Add(Btn("Удалить", async () =>
            {
                if (!await Os.Confirm("Удаление пользователя", $"Удалить «{user.Name}» и все его файлы и настройки? Это нельзя отменить.", "Удалить", true)) return;
                Profiles.Remove(user);
                Show(_current);
            }, ""));
            Grid.SetColumn(acts, 2);
            g.Children.Add(acts);
            sp.Children.Add(Card(g, 14, new Thickness(14, 12, 6, 12)));
        }
        var add = Btn("Добавить пользователя", async () =>
        {
            var name = await Os.Ask("Новый пользователь", "Имя:", "");
            if (name == null) return;
            if (Profiles.Users.Any(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase)))
            { Os.Notify("Такой пользователь уже есть", name); return; }
            var p = await Os.AskPassword("Пароль для «" + name + "»", "Пароль (можно оставить пустым — вход без пароля):", confirm: true);
            if (p == null) return;
            Profiles.Add(name, p);
            Os.Notify("Пользователь создан", $"«{name}» появится на экране блокировки", "");
            Show(_current);
        }, "", primary: true);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(add);
        return sp;
    }

    UIElement SystemPage()
    {
        var sp = Page("Система", "Данные, режим окна и горячие клавиши");
        sp.Children.Add(Section("Данные"));
        sp.Children.Add(Row("Папка данных NovaOS", Vfs.DataDir,
            Btn("Открыть в Windows", () =>
            {
                try
                {
                    Directory.CreateDirectory(Vfs.DataDir);
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Vfs.DataDir}\"") { UseShellExecute = true });
                }
                catch (Exception e) { Os.Notify("Не удалось открыть", e.Message); }
            }, "")));
        sp.Children.Add(Row("Сбросить файлы", "Вернуть NovaFS к исходному состоянию. Все ваши файлы будут удалены.",
            Btn("Сбросить", async () =>
            {
                if (!await Os.Confirm("Сброс файлов", "Удалить все файлы NovaOS и вернуть стандартные? Отменить будет нельзя.", "Сбросить", true)) return;
                Vfs.Reset();
                Os.Notify("Готово", "Файловая система сброшена");
            }, "", primary: true, danger: true)));
        sp.Children.Add(Row("Сбросить настройки", "Обои, акцентный цвет, эффекты и имя по умолчанию.",
            Btn("Сбросить", async () =>
            {
                if (!await Os.Confirm("Сброс настроек", "Вернуть все настройки по умолчанию?", "Сбросить", true)) return;
                Settings.Current = new Settings();
                Apply();
                Show(_current);
            }, "")));

        sp.Children.Add(Section("Экран"));
        sp.Children.Add(Row("Полноэкранный режим", "NovaOS занимает весь экран или работает в обычном окне Windows (F11).",
            Btn("Переключить", Os.Shell.ToggleFullscreen, "")));

        sp.Children.Add(Section("Горячие клавиши"));
        var keys = new Grid();
        keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        keys.ColumnDefinitions.Add(new ColumnDefinition());
        (string K, string D)[] list =
        {
            ("Ctrl + Space", "Лаунчер: приложения, файлы, вычисления"),
            ("F3  /  Ctrl+Alt+↑", "Обзор окон и рабочих столов"),
            ("Ctrl + Alt + ← →", "Переключить рабочий стол"),
            ("+ Shift", "…и перенести туда активное окно"),
            ("Ctrl + Alt + A", "Центр управления и уведомления"),
            ("Ctrl + Alt + T", "Терминал"),
            ("Ctrl + Alt + L", "Заблокировать"),
            ("Alt + F4", "Закрыть активное окно"),
            ("F11", "Полный экран / окно"),
            ("Esc", "Закрыть лаунчер, меню или диалог"),
        };
        for (int i = 0; i < list.Length; i++)
        {
            keys.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            var k = new Border
            {
                Child = Txt(list[i].K, 12, Theme.Accent, FontWeights.SemiBold), Background = Theme.AccentFaint, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
            };
            var d = Txt(list[i].D, 13, Theme.Text);
            Grid.SetRow(k, i);
            Grid.SetRow(d, i);
            Grid.SetColumn(d, 1);
            keys.Children.Add(k);
            keys.Children.Add(d);
        }
        sp.Children.Add(Card(keys, 14));
        return sp;
    }

    UIElement About()
    {
        var sp = new StackPanel { Margin = new Thickness(28, 40, 28, 28), HorizontalAlignment = HorizontalAlignment.Center };
        var logo = new TextBlock { Text = "◆", FontSize = 72, Foreground = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Center, Effect = AccentGlow(40, 1) };
        sp.Children.Add(logo);
        var name = new TextBlock { Text = "NovaOS", FontSize = 34, FontWeight = FontWeights.SemiBold, FontFamily = Theme.Display, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(name);
        var ver = Txt("Версия " + AppVersion.Text, 14, Theme.Muted);
        ver.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(ver);
        var desc = Para("Операционная система внутри приложения: собственный оконный менеджер, док, лаунчер, файловая система NovaFS и набор встроенных программ. Работает поверх Windows как обычное приложение.", 13.5);
        desc.TextAlignment = TextAlignment.Center;
        desc.MaxWidth = 460;
        desc.Margin = new Thickness(0, 18, 0, 18);
        sp.Children.Add(desc);
        var tech = Txt($".NET {Environment.Version} · WPF · {RuntimeInformation.OSDescription}", 12, Theme.Muted);
        tech.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(tech);
        return sp;
    }
}
