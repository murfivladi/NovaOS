using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Файловый менеджер NovaFS.</summary>
public class FilesApp : AppBase
{
    string _path;
    readonly Stack<string> _back = new();
    readonly TextBox _addr;
    readonly WrapPanel _items;
    readonly StackPanel _side;
    readonly TextBlock _status;
    Border _selected;

    public override double PrefWidth => 880;
    public override double PrefHeight => 540;

    static readonly (string Glyph, string Name, string Path)[] Places =
    {
        ("", "Главная", "/"),
        ("", "Рабочий стол", Vfs.Desktop),
        ("", "Документы", Vfs.Docs),
        ("", "Изображения", Vfs.Pics),
        ("", "Загрузки", Vfs.Downloads),
    };

    public FilesApp(string start)
    {
        _path = Vfs.Get(start ?? "/") is { Dir: true } ? Vfs.Normalize(start ?? "/") : "/";
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Панель инструментов
        var tb = new Grid();
        tb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tb.ColumnDefinitions.Add(new ColumnDefinition());
        tb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var nav = new StackPanel { Orientation = Orientation.Horizontal };
        nav.Children.Add(IconBtn("", "Назад", Back));
        nav.Children.Add(IconBtn("", "Вверх", () => Go(Vfs.Parent(_path))));
        nav.Children.Add(IconBtn("", "Обновить", Render));
        tb.Children.Add(nav);
        _addr = new TextBox { Margin = new Thickness(8, 0, 8, 0), Padding = new Thickness(10, 6, 10, 6), FontFamily = Theme.Mono, FontSize = 12.5 };
        _addr.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(Vfs.Normalize(_addr.Text)); };
        Grid.SetColumn(_addr, 1);
        tb.Children.Add(_addr);
        var acts = new StackPanel { Orientation = Orientation.Horizontal };
        acts.Children.Add(IconBtn("", "Новая папка", NewFolder));
        acts.Children.Add(IconBtn("", "Новый текстовый файл", NewFile));
        acts.Children.Add(IconBtn("", "Импорт из Windows…", () => Os.ImportFromWindows(_path)));
        Grid.SetColumn(acts, 2);
        tb.Children.Add(acts);
        Children.Add(ToolbarBorder(tb));

        // Боковая панель + содержимое
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        _side = new StackPanel { Margin = new Thickness(8) };
        body.Children.Add(new Border { Child = _side, BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 0, 1, 0) });

        _items = new WrapPanel { Margin = new Thickness(10) };
        var area = new Border
        {
            Background = Brushes.Transparent,
            Child = new ScrollViewer { Content = _items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        area.MouseLeftButtonDown += (s, e) => Select(null);
        area.MouseRightButtonUp += (s, e) =>
        {
            if (e.Handled) return;
            e.Handled = true;
            Os.Shell.ShowMenu(new[]
            {
                new MenuEntry("", "Новая папка", NewFolder),
                new MenuEntry("", "Новый текстовый файл", NewFile),
                new MenuEntry("", "Импорт из Windows…", () => Os.ImportFromWindows(_path)),
                null,
                new MenuEntry("", "Обновить", Render),
            });
        };
        Grid.SetColumn(area, 1);
        body.Children.Add(area);
        Grid.SetRow(body, 1);
        Children.Add(body);

        _status = Txt("", 11.5, Theme.Muted);
        var status = new Border { Child = _status, Padding = new Thickness(14, 6, 14, 7), BorderBrush = Theme.BorderSoft, BorderThickness = new Thickness(0, 1, 0, 0) };
        Grid.SetRow(status, 2);
        Children.Add(status);

        Vfs.Changed += Render;
    }

    public override void OnAttached() => Render();
    public override void OnClosed() => Vfs.Changed -= Render;

    void Go(string p)
    {
        if (Vfs.Get(p) is not { Dir: true })
        {
            Os.Notify("Файлы", "Папка не найдена: " + p);
            _addr.Text = _path;
            return;
        }
        if (p != _path) _back.Push(_path);
        _path = p;
        Render();
    }

    void Back()
    {
        while (_back.Count > 0)
        {
            var p = _back.Pop();
            if (Vfs.Get(p) is { Dir: true }) { _path = p; Render(); return; }
        }
    }

    async void NewFolder()
    {
        var name = await Os.Ask("Новая папка", "Имя папки:", Vfs.Unique(_path, "Новая папка"));
        if (name == null) return;
        try { Vfs.Mkdir(Vfs.Join(_path, name)); }
        catch (Exception e) { Os.Notify("Не удалось создать папку", e.Message); }
    }

    async void NewFile()
    {
        var name = await Os.Ask("Новый файл", "Имя файла:", Vfs.Unique(_path, "Новый документ", ".txt"));
        if (name == null) return;
        var p = Vfs.Join(_path, name);
        try
        {
            if (Vfs.Get(p) != null) throw new IOException("Такой файл уже есть");
            Vfs.Write(p, "");
            Os.OpenFile(p);
        }
        catch (Exception e) { Os.Notify("Не удалось создать файл", e.Message); }
    }

    void Render()
    {
        if (Vfs.Get(_path) is not { Dir: true }) _path = "/";
        _addr.Text = _path;
        SetTitle((_path == "/" ? "Главная" : Vfs.NameOf(_path)) + " — Файлы");

        _side.Children.Clear();
        foreach (var (glyph, name, path) in Places)
        {
            bool on = path == _path;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ico(glyph, 14, on ? Theme.Accent : Theme.Muted);
            ic.Width = 22;
            row.Children.Add(ic);
            row.Children.Add(new Border { Width = 8 });
            row.Children.Add(Txt(name, 13, on ? Theme.Text : Theme.Muted, on ? FontWeights.SemiBold : FontWeights.Normal));
            var p = path;
            var item = Clickable(row, () => Go(p), new Thickness(10, 8, 10, 8), 9, on ? Theme.AccentFaint : null, on ? Theme.AccentFaint : null);
            item.Margin = new Thickness(0, 0, 0, 2);
            _side.Children.Add(item);
        }

        _items.Children.Clear();
        _selected = null;
        var list = Vfs.List(_path).ToList();
        if (list.Count == 0)
        {
            var empty = new StackPanel { Margin = new Thickness(40, 60, 40, 0), HorizontalAlignment = HorizontalAlignment.Center };
            empty.Children.Add(Ico("", 46, Theme.BorderSoft));
            var t = Txt("Папка пуста. Правый щелчок — создать файл или папку.", 13, Theme.Muted);
            t.Margin = new Thickness(0, 12, 0, 0);
            empty.Children.Add(t);
            _items.Children.Add(empty);
        }
        foreach (var n in list) _items.Children.Add(Tile(n));
        long size = list.Sum(Vfs.SizeOf);
        _status.Text = $"Элементов: {list.Count}  ·  {Vfs.FormatBytes(size)}  ·  {_path}";
    }

    Border Tile(VNode n)
    {
        string p = Vfs.Join(_path, n.Name);
        FrameworkElement icon;
        var img = Vfs.IsImage(n) ? ImageFromData(n.Content, 160) : null;
        if (img != null)
            icon = new Border
            {
                Width = 60, Height = 44, CornerRadius = new CornerRadius(7), BorderBrush = Theme.Border, BorderThickness = new Thickness(1),
                Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }, HorizontalAlignment = HorizontalAlignment.Center
            };
        else
        {
            var tint = Vfs.TintFor(n);
            icon = Ico(Vfs.GlyphFor(n), 34, B(tint));
            icon.Effect = new DropShadowEffect { Color = tint, BlurRadius = 14, ShadowDepth = 0, Opacity = .35 };
            icon.Height = 44;
        }
        var name = new TextBlock
        {
            Text = n.Name, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center, MaxHeight = 36, FontSize = 12, Foreground = Theme.Text, Margin = new Thickness(0, 7, 0, 0)
        };
        var b = new Border
        {
            Width = 108, Height = 104, Padding = new Thickness(6, 10, 6, 6), Margin = new Thickness(3),
            CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent, Child = new StackPanel { Children = { icon, name } },
            ToolTip = $"{n.Name}\n{(n.Dir ? "Папка" : "Файл")} · {Vfs.SizeText(n)} · {n.Modified:g}"
        };
        b.MouseEnter += (s, e) => { if (b != _selected) b.Background = Theme.Hover; };
        b.MouseLeave += (s, e) => { if (b != _selected) b.Background = Brushes.Transparent; };
        b.MouseLeftButtonDown += (s, e) =>
        {
            Select(b);
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                if (n.Dir) Go(p);
                else Os.OpenFile(p);
            }
        };
        b.MouseRightButtonUp += (s, e) =>
        {
            Select(b);
            e.Handled = true;
            Os.Shell.ShowMenu(Os.FileMenu(p));
        };
        return b;
    }

    void Select(Border b)
    {
        if (_selected != null)
        {
            _selected.Background = Brushes.Transparent;
            _selected.BorderBrush = Brushes.Transparent;
        }
        _selected = b;
        if (b != null)
        {
            b.Background = Theme.AccentFaint;
            b.BorderBrush = Theme.AccentSoft;
        }
    }
}
