using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Текстовый редактор с сохранением в NovaFS.</summary>
public class NotesApp : AppBase
{
    public string FilePath { get; private set; }
    bool _dirty, _loading;
    readonly TextBox _tb;
    readonly TextBlock _status;

    public override double PrefWidth => 740;
    public override double PrefHeight => 520;

    public NotesApp(string path)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(Btn("Новая", () => _ = New(), ""));
        tools.Children.Add(Btn("Открыть", () => Os.Open("files", Vfs.Docs), ""));
        tools.Children.Add(Btn("Сохранить", () => _ = Save(false), "", primary: true));
        tools.Children.Add(Btn("Сохранить как…", () => _ = Save(true)));
        Children.Add(ToolbarBorder(tools));

        _tb = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top,
            FontFamily = Theme.Mono, FontSize = 14.5, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(20, 16, 20, 16)
        };
        _tb.TextChanged += (s, e) =>
        {
            if (_loading) return;
            if (!_dirty) { _dirty = true; UpdateTitle(); }
            UpdateStatus();
        };
        _tb.PreviewKeyDown += (s, e) =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && e.Key == Key.S)
            {
                e.Handled = true;
                _ = Save(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            }
        };
        // Ctrl + колесо мыши — масштаб текста
        _tb.PreviewMouseWheel += (s, e) =>
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            e.Handled = true;
            _tb.FontSize = Math.Clamp(_tb.FontSize + (e.Delta > 0 ? 1 : -1), 9, 40);
        };
        Grid.SetRow(_tb, 1);
        Children.Add(_tb);

        _status = Txt("", 11.5, Theme.Muted);
        var sb = new Border { Child = _status, Padding = new Thickness(14, 6, 14, 7), BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 1, 0, 0) };
        Grid.SetRow(sb, 2);
        Children.Add(sb);

        if (path != null && Vfs.Read(path) != null) Load(path);
        UpdateStatus();
    }

    public override void OnAttached() => UpdateTitle();
    public override void FocusDefault() => _tb.Focus();

    void Load(string p)
    {
        _loading = true;
        _tb.Text = Vfs.Read(p) ?? "";
        _loading = false;
        FilePath = p;
        _dirty = false;
        UpdateTitle();
        UpdateStatus();
    }

    string DocName => FilePath == null ? "Без названия" : Vfs.NameOf(FilePath);

    void UpdateTitle() => SetTitle((_dirty ? "● " : "") + DocName + " — Заметки");

    void UpdateStatus()
    {
        int lines = _tb.LineCount < 0 ? _tb.Text.Split('\n').Length : _tb.LineCount;
        int words = _tb.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
        _status.Text = $"{FilePath ?? "не сохранено"}   ·   строк: {lines}   слов: {words}   символов: {_tb.Text.Length}   ·   Ctrl+S — сохранить, Ctrl+колесо — масштаб";
    }

    async Task New()
    {
        if (_dirty && !await CanCloseAsync()) return;
        _loading = true;
        _tb.Text = "";
        _loading = false;
        FilePath = null;
        _dirty = false;
        UpdateTitle();
        UpdateStatus();
    }

    async Task<bool> Save(bool saveAs)
    {
        var p = FilePath;
        if (p == null || saveAs)
        {
            var name = await Os.Ask("Сохранить как", "Имя файла (сохранится в «Документы»; можно указать полный путь, например /Рабочий стол/план.txt):",
                p == null ? Vfs.Unique(Vfs.Docs, "Заметка", ".txt") : Vfs.NameOf(p));
            if (name == null) return false;
            if (!System.IO.Path.HasExtension(name)) name += ".txt";
            p = name.StartsWith("/") ? Vfs.Normalize(name) : Vfs.Join(Vfs.Docs, name);
        }
        try
        {
            Vfs.Write(p, _tb.Text);
            FilePath = p;
            _dirty = false;
            UpdateTitle();
            UpdateStatus();
            Os.Notify("Сохранено", p, "");
            return true;
        }
        catch (Exception e)
        {
            Os.Notify("Не удалось сохранить", e.Message);
            return false;
        }
    }

    public override async Task<bool> CanCloseAsync()
    {
        if (!_dirty) return true;
        int r = await Os.Choose("Несохранённые изменения", $"Сохранить «{DocName}» перед закрытием?", "Сохранить", "Не сохранять", "Отмена");
        if (r == 0) return await Save(false);
        return r == 1;
    }
}
