using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using NovaOS.Core;
using static NovaOS.Core.Ui;
using Shapes = System.Windows.Shapes;

namespace NovaOS.Apps;

/// <summary>Nova — ИИ-ассистент NovaOS на polza.ai. Умеет не только отвечать, но и управлять системой.</summary>
public class AssistantApp : AppBase
{
    readonly JsonArray _history = new();
    readonly StackPanel _feed;
    readonly ScrollViewer _scroll;
    readonly TextBox _input;
    readonly TextBlock _ph, _model, _sendIcon;
    readonly Border _send;
    readonly Grid _orb;
    readonly ScaleTransform _orbScale = new(1, 1);
    readonly RotateTransform _ringRotate = new();
    readonly Shapes.Ellipse _ring;
    readonly string _initial;
    CancellationTokenSource _cts;
    bool _busy;

    public override double PrefWidth => 640;
    public override double PrefHeight => 720;

    static readonly string[] Suggestions =
    {
        "Какая сейчас загрузка компьютера?",
        "Создай заметку со списком покупок на выходные",
        "Какая погода в Риме на неделю?",
        "Включи ночной свет и поставь фиолетовый акцент",
        "Найди в интернете новости про космос",
        "Что лежит у меня в Документах?",
    };

    public AssistantApp(string initial)
    {
        _initial = initial;
        Background = new LinearGradientBrush(C(0x0A, 0x08, 0x1A, 0xF2), C(0x05, 0x08, 0x12, 0xF6), 90);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // ----- Шапка с «живой» сферой -----
        _ring = new Shapes.Ellipse
        {
            Width = 40, Height = 40, StrokeThickness = 2,
            Stroke = new LinearGradientBrush(Color.FromRgb(0xC0, 0x84, 0xFC), Colors.Transparent, 0),
            RenderTransformOrigin = new Point(.5, .5), RenderTransform = _ringRotate, Opacity = 0
        };
        _orb = Orb(30, _orbScale);
        var orbHost = new Grid { Width = 40, Height = 40, Children = { _ring, _orb } };
        var head = new Grid { Margin = new Thickness(16, 12, 12, 12) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(orbHost);
        _model = Txt("", 11.5, Theme.Muted);
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { Txt("Nova", 16, Theme.Text, FontWeights.SemiBold), _model } };
        Grid.SetColumn(title, 1);
        head.Children.Add(title);
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(IconBtn("", "Новый разговор", NewChat));
        tools.Children.Add(IconBtn("", "Настройки Nova", () => Os.Open("settings", "nova")));
        Grid.SetColumn(tools, 2);
        head.Children.Add(tools);
        Children.Add(new Border { Child = head, BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 0, 0, 1) });

        // ----- Лента -----
        _feed = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
        _scroll = new ScrollViewer { Content = _feed, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(_scroll, 1);
        Children.Add(_scroll);

        // ----- Ввод -----
        _input = new TextBox
        {
            AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MaxHeight = 140, MinHeight = 46, FontSize = 14,
            Padding = new Thickness(14, 11, 56, 11), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Center, Background = B(255, 255, 255, 0x10)
        };
        _ph = new TextBlock { Text = "Спросите Nova или попросите что-то сделать…", Foreground = Theme.Muted, FontSize = 14, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _input.TextChanged += (s, e) => _ph.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _input.PreviewKeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                int i = _input.CaretIndex;
                _input.Text = _input.Text.Insert(i, "\n");
                _input.CaretIndex = i + 1;
            }
            else SendOrStop();
        };
        _sendIcon = Ico("", 15, Theme.OnAccent);
        _send = Clickable(_sendIcon, SendOrStop, new Thickness(0), 18, Theme.Accent, null, "Отправить  ·  Enter");
        _send.Width = 36; _send.Height = 36;
        _send.HorizontalAlignment = HorizontalAlignment.Right;
        _send.VerticalAlignment = VerticalAlignment.Bottom;
        _send.Margin = new Thickness(0, 0, 6, 5);
        _send.Effect = AccentGlow(14, .5);
        var inputHost = new Grid { Margin = new Thickness(14, 6, 14, 14), Children = { _input, _ph, _send } };
        Grid.SetRow(inputHost, 2);
        Children.Add(inputHost);

        IdleAnimation();
        Render();
    }

    public override void OnAttached()
    {
        if (!string.IsNullOrWhiteSpace(_initial) && NovaAI.HasKey)
            Dispatcher.BeginInvoke(new Action(() => _ = Ask(_initial)), DispatcherPriority.Background);
    }

    public override void FocusDefault() => _input.Focus();

    public override void OnClosed() => _cts?.Cancel();

    /// <summary>Отправить вопрос извне (из лаунчера при уже открытом окне).</summary>
    public override void OnArgument(string q) => AskExternal(q);

    public void AskExternal(string q)
    {
        if (!string.IsNullOrWhiteSpace(q) && !_busy) _ = Ask(q);
    }

    // =====================================================================
    //  Сфера Nova
    // =====================================================================
    static Grid Orb(double size, ScaleTransform scale = null)
    {
        var g = new Grid { Width = size, Height = size, RenderTransformOrigin = new Point(.5, .5) };
        if (scale != null) g.RenderTransform = scale;
        g.Children.Add(new Shapes.Ellipse
        {
            Fill = new RadialGradientBrush
            {
                GradientOrigin = new Point(.35, .3), Center = new Point(.45, .4), RadiusX = .7, RadiusY = .7,
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0),
                    new GradientStop(Color.FromRgb(0x8B, 0xE9, 0xFF), .25),
                    new GradientStop(Color.FromRgb(0xA7, 0x5B, 0xFA), .7),
                    new GradientStop(Color.FromRgb(0x3B, 0x0A, 0x7A), 1)
                }
            },
            Effect = new DropShadowEffect { Color = Color.FromRgb(0xC0, 0x84, 0xFC), BlurRadius = size * .9, ShadowDepth = 0, Opacity = .9 }
        });
        return g;
    }

    void IdleAnimation()
    {
        var pulse = new DoubleAnimation(1, 1.08, TimeSpan.FromSeconds(1.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        _orbScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        _orbScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        _sendIcon.Text = busy ? "" : "";
        _send.ToolTip = busy ? "Остановить" : "Отправить  ·  Enter";
        if (busy)
        {
            _ring.Opacity = 1;
            _ringRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else
        {
            _ring.Opacity = 0;
            _ringRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }

    // =====================================================================
    //  Лента сообщений
    // =====================================================================
    void Render()
    {
        _model.Text = "polza.ai · " + Settings.Current.AiModel;
        if (!NovaAI.HasKey) { ShowConnect(); return; }
        if (_feed.Children.Count == 0) ShowWelcome();
    }

    void NewChat()
    {
        _cts?.Cancel();
        _history.Clear();
        _feed.Children.Clear();
        Render();
        _input.Focus();
    }

    void ShowWelcome()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 0), Tag = "welcome" };
        var big = Orb(84, new ScaleTransform(1, 1));
        var bs = (ScaleTransform)big.RenderTransform;
        var pulse = new DoubleAnimation(1, 1.06, TimeSpan.FromSeconds(2.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        bs.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        bs.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
        sp.Children.Add(big);
        var hi = new TextBlock { Text = $"Привет, {Settings.Current.User}! Я Nova.", FontSize = 22, FontFamily = Theme.Display, FontWeight = FontWeights.Light, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 4) };
        sp.Children.Add(hi);
        var sub = Para(Settings.Current.AiTools
            ? "Отвечаю на вопросы и управляю системой: открываю приложения, создаю файлы, меняю настройки, узнаю погоду."
            : "Отвечаю на вопросы. Управление системой выключено в настройках Nova.", 13);
        sub.TextAlignment = TextAlignment.Center;
        sub.MaxWidth = 440;
        sp.Children.Add(sub);
        var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 0), MaxWidth = 560 };
        foreach (var q in Suggestions)
        {
            var text = q;
            var chip = Clickable(Txt(q, 12.5, Theme.Text), () => _ = Ask(text), new Thickness(12, 8, 12, 8), 16, Theme.Card, Theme.Hover);
            chip.Margin = new Thickness(4);
            chip.BorderBrush = Theme.BorderSoft;
            chip.BorderThickness = new Thickness(1);
            chips.Children.Add(chip);
        }
        sp.Children.Add(chips);
        _feed.Children.Add(sp);
    }

    void ShowConnect()
    {
        _feed.Children.Clear();
        var sp = new StackPanel { Margin = new Thickness(10, 30, 10, 0), MaxWidth = 460 };
        var orb = Orb(64);
        orb.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(orb);
        var t = new TextBlock { Text = "Подключите Nova", FontSize = 22, FontFamily = Theme.Display, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 8) };
        sp.Children.Add(t);
        var p = Para("Nova работает через polza.ai — сервис доступа к нейросетям (GPT, Claude, Gemini, DeepSeek и другие) с оплатой в рублях. Вставьте свой API-ключ — он будет храниться зашифрованным (Windows DPAPI) только на этом компьютере.", 13);
        p.TextAlignment = TextAlignment.Center;
        sp.Children.Add(p);
        var key = new PasswordBox { Margin = new Thickness(0, 18, 0, 10) };
        sp.Children.Add(key);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(Btn("Сохранить ключ", () =>
        {
            if (string.IsNullOrWhiteSpace(key.Password)) return;
            NovaAI.Key = key.Password;
            _feed.Children.Clear();
            Render();
            Os.Notify("Nova подключена", "Можно задавать вопросы", "");
            _input.Focus();
        }, "", primary: true));
        row.Children.Add(Btn("Получить ключ на polza.ai", () => Os.Open("browser", "https://polza.ai"), ""));
        sp.Children.Add(row);
        key.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(key.Password)) return;
            NovaAI.Key = key.Password;
            _feed.Children.Clear();
            Render();
        };
        _feed.Children.Add(sp);
    }

    void ClearWelcome()
    {
        var w = _feed.Children.OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "welcome");
        if (w != null) _feed.Children.Remove(w);
    }

    void ScrollDown() => Dispatcher.BeginInvoke(new Action(_scroll.ScrollToEnd), DispatcherPriority.Background);

    void AddUser(string text)
    {
        var b = new Border
        {
            Background = Theme.AccentFaint, BorderBrush = Theme.AccentSoft, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16, 16, 4, 16), Padding = new Thickness(14, 10, 14, 10),
            HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 460, Margin = new Thickness(60, 6, 0, 6),
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text, FontSize = 14 }
        };
        Appear(b);
        _feed.Children.Add(b);
        ScrollDown();
    }

    Border AddAssistant(UIElement content, bool error = false)
    {
        var g = new Grid { Margin = new Thickness(0, 6, 40, 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var mini = Orb(22);
        mini.VerticalAlignment = VerticalAlignment.Top;
        mini.Margin = new Thickness(0, 6, 10, 0);
        g.Children.Add(mini);
        var bubble = new Border
        {
            Background = error ? B(0xE8, 0x3E, 0x5A, 0x22) : Theme.Card,
            BorderBrush = error ? B(0xE8, 0x3E, 0x5A, 0x70) : Theme.BorderSoft, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16, 16, 16, 4), Padding = new Thickness(14, 10, 14, 10),
            HorizontalAlignment = HorizontalAlignment.Left, Child = content
        };
        Grid.SetColumn(bubble, 1);
        g.Children.Add(bubble);
        Appear(g);
        _feed.Children.Add(g);
        ScrollDown();
        return bubble;
    }

    void AddToolChip(string glyph, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Ico(glyph, 11, Theme.Accent));
        sp.Children.Add(new Border { Width = 7 });
        sp.Children.Add(Txt(text, 12, Theme.Muted));
        var chip = new Border
        {
            Child = sp, Background = B(255, 255, 255, 0x08), BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(32, 2, 0, 2),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Appear(chip);
        _feed.Children.Add(chip);
        ScrollDown();
    }

    static void Appear(FrameworkElement e)
    {
        var tt = new TranslateTransform(0, 10);
        e.RenderTransform = tt;
        e.Opacity = 0;
        Anim(e, OpacityProperty, 1, 250);
        Anim(tt, TranslateTransform.YProperty, 0, 300);
    }

    /// <summary>Простой Markdown: **жирный**, `код`, строки-списки.</summary>
    static TextBlock Rich(string text)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text, FontSize = 14, LineHeight = 21 };
        text = Regex.Replace(text.Trim(), @"^#+\s*", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"^\s*[-*]\s+", "• ", RegexOptions.Multiline);
        foreach (Match m in Regex.Matches(text, @"\*\*(.+?)\*\*|`([^`]+)`|[^*`]+|[*`]", RegexOptions.Singleline))
        {
            if (m.Groups[1].Success) tb.Inlines.Add(new Run(m.Groups[1].Value) { FontWeight = FontWeights.SemiBold });
            else if (m.Groups[2].Success) tb.Inlines.Add(new Run(m.Groups[2].Value) { FontFamily = Theme.Mono, Foreground = Theme.Accent });
            else tb.Inlines.Add(new Run(m.Value));
        }
        return tb;
    }

    static UIElement Thinking()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Height = 18 };
        for (int i = 0; i < 3; i++)
        {
            var d = new Shapes.Ellipse { Width = 7, Height = 7, Fill = Theme.Accent, Margin = new Thickness(2, 0, 2, 0), Opacity = .3 };
            d.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(450))
            { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 150) });
            sp.Children.Add(d);
        }
        return sp;
    }

    // =====================================================================
    //  Разговор с моделью
    // =====================================================================
    void SendOrStop()
    {
        if (_busy) { _cts?.Cancel(); return; }
        var q = _input.Text.Trim();
        if (q.Length == 0) return;
        _input.Clear();
        _ = Ask(q);
    }

    async Task Ask(string q)
    {
        if (_busy) return;
        if (!NovaAI.HasKey) { ShowConnect(); return; }
        ClearWelcome();
        AddUser(q);
        _history.Add(new JsonObject { ["role"] = "user", ["content"] = q });
        TrimHistory();

        SetBusy(true);
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var thinking = AddAssistant(Thinking());
        var thinkingRow = (FrameworkElement)thinking.Parent;
        try
        {
            string final = null;
            for (int round = 0; round < 8 && final == null; round++)
            {
                var messages = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = NovaAI.SystemPrompt() } };
                foreach (var m in _history) messages.Add(m.DeepClone());
                var resp = await NovaAI.Complete(messages, Settings.Current.AiTools, ct);
                if (resp["choices"]?[0]?["message"] is not JsonObject msg) throw new NovaAIException("Пустой ответ модели.");

                var calls = msg["tool_calls"] as JsonArray;
                var stored = new JsonObject { ["role"] = "assistant", ["content"] = msg["content"]?.DeepClone() };
                if (calls is { Count: > 0 }) stored["tool_calls"] = calls.DeepClone();
                _history.Add(stored);

                if (calls is not { Count: > 0 })
                {
                    final = NovaAI.TextOf(msg["content"]);
                    break;
                }
                foreach (var call in calls)
                {
                    ct.ThrowIfCancellationRequested();
                    var id = (string)call?["id"];
                    var name = (string)call?["function"]?["name"] ?? "";
                    JsonObject args;
                    try { args = JsonNode.Parse((string)call?["function"]?["arguments"] ?? "{}") as JsonObject ?? new JsonObject(); }
                    catch { args = new JsonObject(); }
                    AddToolChip(NovaTools.Glyph(name), NovaTools.Describe(name, args));
                    string result;
                    try { result = await NovaTools.Run(name, args); }
                    catch (Exception e) { result = "Ошибка: " + e.Message; }
                    _history.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = id, ["content"] = result });
                }
                // поднять «думаю…» в конец ленты
                _feed.Children.Remove(thinkingRow);
                _feed.Children.Add(thinkingRow);
            }
            _feed.Children.Remove(thinkingRow);
            AddAssistant(Rich(string.IsNullOrWhiteSpace(final) ? "Готово." : final));
            if (!(Window?.IsKeyboardFocusWithin ?? false) || Window != Os.Shell.WM.Active)
                Os.Notify("Nova ответила", Short(final), "");
        }
        catch (OperationCanceledException)
        {
            _feed.Children.Remove(thinkingRow);
            AddToolChip("", "Остановлено");
        }
        catch (Exception e)
        {
            _feed.Children.Remove(thinkingRow);
            AddAssistant(new TextBlock { Text = e.Message, TextWrapping = TextWrapping.Wrap, Foreground = B(0xFF, 0x9A, 0xAA), FontSize = 13.5 }, true);
            Sound.Play("error");
            // если упали посреди вызова инструментов, история могла остаться незавершённой — откатываемся к последнему вопросу
            while (_history.Count > 0 && (string)_history[^1]?["role"] != "user") _history.RemoveAt(_history.Count - 1);
            if (_history.Count > 0) _history.RemoveAt(_history.Count - 1);
        }
        finally
        {
            SetBusy(false);
            _model.Text = "polza.ai · " + Settings.Current.AiModel;
        }
    }

    static string Short(string s)
    {
        s = (s ?? "").Replace("**", "").Replace("\n", " ");
        return s.Length > 140 ? s[..140] + "…" : s;
    }

    /// <summary>Держим историю разумной длины, обрезая по границе вопроса пользователя.</summary>
    void TrimHistory()
    {
        while (_history.Count > 40)
        {
            _history.RemoveAt(0);
            while (_history.Count > 0 && (string)_history[0]?["role"] != "user") _history.RemoveAt(0);
        }
    }
}
