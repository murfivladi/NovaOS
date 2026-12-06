using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Просмотр изображений из NovaFS.</summary>
public class ViewerApp : AppBase
{
    readonly string _path;
    public override double PrefWidth => 760;
    public override double PrefHeight => 540;

    public ViewerApp(string path)
    {
        _path = path;
        Background = B(0x02, 0x04, 0x09, 0xF0);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        var n = Vfs.Get(path ?? "");
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        bar.Children.Add(Btn("Экспорт в Windows…", () => Os.ExportToWindows(_path), ""));
        bar.Children.Add(Btn("Показать в папке", () => Os.Open("files", Vfs.Parent(_path)), ""));
        bar.Children.Add(Btn("Удалить", () => { Os.Delete(_path); }, ""));
        Children.Add(ToolbarBorder(bar));

        UIElement content;
        var img = n != null && Vfs.IsImage(n) ? ImageFromData(n.Content) : null;
        if (img != null)
            content = new Image { Source = img, Stretch = Stretch.Uniform, Margin = new Thickness(16), StretchDirection = StretchDirection.DownOnly };
        else
            content = Txt("Не удалось открыть изображение", 14, Theme.Muted);
        ((FrameworkElement)content).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)content).VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(content, 1);
        Children.Add(content);
        Vfs.Changed += CloseIfDeleted;
    }

    public override void OnAttached() => SetTitle(Vfs.NameOf(_path ?? "") + " — Фото");

    public override void OnClosed() => Vfs.Changed -= CloseIfDeleted;

    void CloseIfDeleted()
    {
        if (Vfs.Get(_path ?? "") == null) _ = Window?.CloseAsync(true);
    }
}
