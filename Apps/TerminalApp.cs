using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Терминал NovaOS: команды для работы с NovaFS и системой.</summary>
public class TerminalApp : AppBase
{
    string _cwd = "/";
    readonly TextBox _out, _in;
    readonly TextBlock _prompt;
    readonly List<string> _history = new();
    int _hi;

    public override double PrefWidth => 780;
    public override double PrefHeight => 470;

    const string Help =
@"Файлы:    ls [путь]  cd <путь>  pwd  cat <файл>  tree [путь]  find <текст>
          mkdir <имя>  touch <файл>  rm <путь>  mv <откуда> <куда>
          echo <текст> [> файл | >> файл]
Система:  open <файл|приложение>  apps  neofetch  date  whoami  history  clear
          calc <выражение>  accent <#цвет>  notify <текст>
          lock  reboot  shutdown  exit
Подсказки: пути с пробелами — в кавычках (cd ""Рабочий стол""),
           Tab — автодополнение, ↑/↓ — история, Ctrl+L — очистить.";

    public TerminalApp()
    {
        Background = B(0x02, 0x05, 0x0B, 0xEC);
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var fg = B(0xA7, 0xF3, 0xD0);
        _out = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top, FontFamily = Theme.Mono, FontSize = 13, Foreground = fg,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(14, 12, 14, 2)
        };
        Children.Add(_out);

        var row = new Grid { Margin = new Thickness(16, 0, 14, 12) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        _prompt = new TextBlock { FontFamily = Theme.Mono, FontSize = 13, Foreground = Theme.Accent, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_prompt);
        _in = new TextBox
        {
            FontFamily = Theme.Mono, FontSize = 13, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(4, 0, 0, 0), Foreground = Theme.Text
        };
        _in.PreviewKeyDown += OnKey;
        Grid.SetColumn(_in, 1);
        row.Children.Add(_in);
        Grid.SetRow(row, 1);
        Children.Add(row);

        MouseLeftButtonUp += (s, e) => { if (_out.SelectionLength == 0) _in.Focus(); };

        Print("◆ NovaOS Terminal " + AppVersion.Text);
        Print("Введите help, чтобы увидеть команды.\n");
        UpdatePrompt();
    }

    public override void FocusDefault() => _in.Focus();

    void UpdatePrompt() => _prompt.Text = $"{Settings.Current.User.ToLower().Replace(' ', '_')}@nova:{_cwd}$ ";

    void Print(string s)
    {
        _out.AppendText(s + "\n");
        _out.ScrollToEnd();
    }

    void Err(string s) => Print("✖ " + s);

    string Abs(string p) => Vfs.Resolve(_cwd, p);

    static List<string> ParseArgs(string line) =>
        Regex.Matches(line, "\"([^\"]*)\"|(\\S+)").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            var line = _in.Text;
            _in.Clear();
            Run(line);
        }
        else if (e.Key == Key.Up && _history.Count > 0)
        {
            e.Handled = true;
            _hi = Math.Max(0, _hi - 1);
            _in.Text = _history[_hi];
            _in.CaretIndex = _in.Text.Length;
        }
        else if (e.Key == Key.Down && _history.Count > 0)
        {
            e.Handled = true;
            _hi = Math.Min(_history.Count, _hi + 1);
            _in.Text = _hi < _history.Count ? _history[_hi] : "";
            _in.CaretIndex = _in.Text.Length;
        }
        else if (e.Key == Key.Tab)
        {
            e.Handled = true;
            Complete();
        }
        else if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            _out.Clear();
        }
    }

    void Complete()
    {
        var text = _in.Text;
        int sp = text.LastIndexOf(' ');
        var word = text[(sp + 1)..].Trim('"');
        var dir = word.Contains('/') ? Vfs.Resolve(_cwd, word[..(word.LastIndexOf('/') + 1)]) : _cwd;
        var prefix = word.Contains('/') ? word[(word.LastIndexOf('/') + 1)..] : word;
        var head = word.Contains('/') ? word[..(word.LastIndexOf('/') + 1)] : "";
        var matches = Vfs.List(dir).Where(n => n.Name.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (sp < 0) // дополняем команду
        {
            var cmds = new[] { "ls", "cd", "pwd", "cat", "tree", "find", "mkdir", "touch", "rm", "mv", "echo", "open", "apps", "neofetch", "date", "whoami", "history", "clear", "calc", "accent", "notify", "lock", "reboot", "shutdown", "exit", "help" };
            var c = cmds.Where(x => x.StartsWith(word)).ToList();
            if (c.Count == 1) { _in.Text = c[0] + " "; _in.CaretIndex = _in.Text.Length; }
            else if (c.Count > 1) Print(string.Join("  ", c));
            return;
        }
        if (matches.Count == 1)
        {
            var n = matches[0];
            var full = head + n.Name + (n.Dir ? "/" : "");
            if (full.Contains(' ')) full = "\"" + full + "\"";
            _in.Text = text[..(sp + 1)] + full;
            _in.CaretIndex = _in.Text.Length;
        }
        else if (matches.Count > 1) Print(string.Join("   ", matches.Select(m => m.Dir ? m.Name + "/" : m.Name)));
    }

    void Run(string line)
    {
        Print(_prompt.Text + line);
        if (string.IsNullOrWhiteSpace(line)) return;
        _history.Add(line);
        _hi = _history.Count;
        var args = ParseArgs(line);
        var cmd = args[0].ToLowerInvariant();
        var a = args.Skip(1).ToList();
        var trimmed = line.Trim();
        var rest = trimmed.Length > args[0].Length ? trimmed[args[0].Length..].Trim() : "";

        try
        {
            switch (cmd)
            {
                case "help": Print(Help); break;
                case "ls":
                case "dir":
                {
                    var p = Abs(a.FirstOrDefault());
                    if (Vfs.Get(p) is not { Dir: true }) { Err("ls: нет такой папки: " + p); break; }
                    var list = Vfs.List(p).ToList();
                    if (list.Count == 0) Print("(пусто)");
                    foreach (var n in list)
                        Print(n.Dir ? $"  {"<папка>",9}  {n.Name}/" : $"  {Vfs.SizeText(n),9}  {n.Name}");
                    break;
                }
                case "cd":
                {
                    var p = Abs(a.FirstOrDefault() ?? "/");
                    if (Vfs.Get(p) is not { Dir: true }) { Err("cd: нет такой папки: " + p); break; }
                    _cwd = p;
                    break;
                }
                case "pwd": Print(_cwd); break;
                case "cat":
                    if (a.Count == 0) { Err("cat: укажите файл"); break; }
                    foreach (var f in a)
                    {
                        var n = Vfs.Get(Abs(f));
                        if (n == null || n.Dir) Err("cat: файл не найден: " + f);
                        else Print(Vfs.IsImage(n) ? $"[изображение, {Vfs.SizeText(n)}] — откройте: open \"{f}\"" : n.Content);
                    }
                    break;
                case "tree": Print(Vfs.NameOf(Abs(a.FirstOrDefault())) is var r && r.Length > 0 ? r : "/"); Tree(Abs(a.FirstOrDefault()), ""); break;
                case "find":
                    if (a.Count == 0) { Err("find: что искать?"); break; }
                    int found = 0;
                    foreach (var (p, _) in Vfs.Walk().Where(x => x.Node.Name.Contains(rest, StringComparison.CurrentCultureIgnoreCase)))
                    {
                        Print("  " + p);
                        found++;
                    }
                    if (found == 0) Print("Ничего не найдено");
                    break;
                case "mkdir":
                    if (a.Count == 0) { Err("mkdir: укажите имя"); break; }
                    foreach (var x in a) Vfs.Mkdir(Abs(x));
                    break;
                case "touch":
                    if (a.Count == 0) { Err("touch: укажите имя"); break; }
                    foreach (var x in a) if (Vfs.Get(Abs(x)) == null) Vfs.Write(Abs(x), "");
                    break;
                case "rm":
                    if (a.Count == 0) { Err("rm: укажите путь"); break; }
                    foreach (var x in a) if (!Vfs.Delete(Abs(x))) Err("rm: не найдено: " + x);
                    break;
                case "mv":
                    if (a.Count < 2) { Err("mv: укажите откуда и куда"); break; }
                    Vfs.Move(Abs(a[0]), Abs(a[1]));
                    break;
                case "echo": Echo(rest); break;
                case "open":
                    if (a.Count == 0) { Err("open: что открыть?"); break; }
                    if (a[0].StartsWith("http://") || a[0].StartsWith("https://") || a[0].StartsWith("www.")) Os.Open("browser", a[0]);
                    else if (AppRegistry.Get(a[0]) != null) Os.Open(a[0]);
                    else if (Vfs.Get(Abs(a[0])) != null) Os.OpenFile(Abs(a[0]));
                    else Err("open: не найдено: " + a[0]);
                    break;
                case "apps":
                    foreach (var app in AppRegistry.Available) Print($"  {app.Id,-10} {app.Name}");
                    break;
                case "clear":
                case "cls": _out.Clear(); break;
                case "date": Print(DateTime.Now.ToString("F", new CultureInfo("ru-RU"))); break;
                case "whoami": Print(Settings.Current.User); break;
                case "history":
                    for (int i = 0; i < _history.Count; i++) Print($"  {i + 1,3}  {_history[i]}");
                    break;
                case "neofetch":
                case "sys": Print(Neofetch()); break;
                case "calc":
                    if (MathEval.TryEval(rest, out var v)) Print("= " + MathEval.Format(v));
                    else Err("calc: не удалось вычислить. Пример: calc (2+3)^2 / sqrt(16)");
                    break;
                case "accent":
                    if (a.Count == 0 || !Theme.TryParse(a[0], out _)) { Err("accent: пример — accent #FF2E97"); break; }
                    Settings.Current.Accent = a[0];
                    Os.Shell.ApplySettings();
                    Print("Акцентный цвет изменён");
                    break;
                case "notify": Os.Notify("Терминал", rest.Length > 0 ? rest : "Привет!", ""); break;
                case "lock": Os.Shell.ShowLock(); break;
                case "reboot": Os.Shell.Restart(); break;
                case "shutdown": Os.Shell.PowerOff(); break;
                case "exit": _ = Window.CloseAsync(); break;
                default: Err($"{cmd}: команда не найдена. Введите help"); break;
            }
        }
        catch (Exception ex) { Err(cmd + ": " + ex.Message); }
        UpdatePrompt();
    }

    void Echo(string rest)
    {
        int gt = rest.LastIndexOf('>');
        if (gt < 0) { Print(rest.Trim('"')); return; }
        bool append = gt > 0 && rest[gt - 1] == '>';
        var text = rest[..(append ? gt - 1 : gt)].Trim().Trim('"');
        var file = Abs(rest[(gt + 1)..].Trim().Trim('"'));
        var old = append ? Vfs.Read(file) ?? "" : "";
        Vfs.Write(file, old + text + "\n");
    }

    void Tree(string path, string indent)
    {
        var list = Vfs.List(path).ToList();
        for (int i = 0; i < list.Count; i++)
        {
            bool last = i == list.Count - 1;
            Print(indent + (last ? "└── " : "├── ") + list[i].Name + (list[i].Dir ? "/" : ""));
            if (list[i].Dir) Tree(Vfs.Join(path, list[i].Name), indent + (last ? "    " : "│   "));
        }
    }

    string Neofetch()
    {
        var user = Settings.Current.User.ToLower().Replace(' ', '_');
        string[] art =
        {
            "        ◆        ",
            "       ◆◆◆       ",
            "     ◆◆◆◆◆◆◆     ",
            "   ◆◆◆◆   ◆◆◆◆   ",
            "     ◆◆◆◆◆◆◆     ",
            "       ◆◆◆       ",
            "        ◆        ",
            "                 ",
            "                 ",
        };
        double usedGb = (SysInfo.TotalRam - SysInfo.AvailRam) / 1024.0 / 1024 / 1024;
        double totalGb = SysInfo.TotalRam / 1024.0 / 1024 / 1024;
        string[] info =
        {
            $"{user}@nova",
            new string('─', user.Length + 5),
            $"ОС:       NovaOS {AppVersion.Text}",
            $"Хост:     {Environment.MachineName}",
            $"Windows:  {RuntimeInformation.OSDescription}",
            $"ЦП:       {Environment.ProcessorCount} лог. ядер · загрузка {SysInfo.Cpu:0}%",
            $"Память:   {usedGb:0.0} / {totalGb:0.0} ГБ ({SysInfo.Ram:0}%)",
            $"Аптайм:   {SysInfo.UptimeText}",
            $"NovaFS:   {Vfs.Walk().Count()} объектов · окон открыто: {Os.Shell.WM.Windows.Count}",
        };
        var sb = new StringBuilder();
        for (int i = 0; i < art.Length; i++) sb.AppendLine(art[i] + "  " + info[i]);
        return sb.ToString();
    }
}
