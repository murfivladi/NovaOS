using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS;

/// <summary>Окно удаления NovaOS (NovaOS.exe --uninstall — так её вызывает «Приложения и возможности» Windows).</summary>
public class UninstallWindow : Window
{
    readonly StackPanel _body = new() { Margin = new Thickness(34, 30, 34, 28) };
    bool _removeData;

    public UninstallWindow()
    {
        Title = "Удаление NovaOS";
        Width = 540; Height = 380;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        var card = new Border
        {
            Margin = new Thickness(20), CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(1), BorderBrush = B(255, 255, 255, 0x30),
            Background = new LinearGradientBrush(Theme.Parse("#140B2E"), Theme.Parse("#05070F"), 60),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = .7 }, Child = _body
        };
        card.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Content = card;
        Ask();
    }

    void Ask()
    {
        _body.Children.Clear();
        var logo = new TextBlock { Text = "◆", FontSize = 40, Foreground = Theme.Accent, Effect = AccentGlow(26, 1) };
        _body.Children.Add(logo);
        _body.Children.Add(new TextBlock { Text = "Удалить NovaOS?", FontSize = 26, FontFamily = Theme.Display, Foreground = Theme.Text, Margin = new Thickness(0, 8, 0, 6) });
        var dir = Updater.InstallDir;
        _body.Children.Add(Para($"Программа будет удалена из {dir}, вместе с ярлыками и записью в списке приложений.", 13));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
        row.Children.Add(Toggle(false, v => _removeData = v));
        row.Children.Add(new TextBlock { Text = "Также удалить мои файлы, пользователей и настройки", Foreground = Theme.Text, FontSize = 13, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        _body.Children.Add(row);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 30, -8, 0) };
        btns.Children.Add(Btn("Отмена", Close));
        btns.Children.Add(Btn("Удалить", Remove, "", primary: true, danger: true));
        _body.Children.Add(btns);
    }

    async void Remove()
    {
        _body.Children.Clear();
        _body.Children.Add(new TextBlock { Text = "Удаление…", FontSize = 26, FontFamily = Theme.Display, Foreground = Theme.Text, Margin = new Thickness(0, 30, 0, 20) });
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Hover };
        var bar = new Border { Height = 4, Width = 0, CornerRadius = new CornerRadius(2), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Effect = AccentGlow(10, 1) };
        _body.Children.Add(new Grid { Children = { track, bar } });
        var status = Txt("", 13, Theme.Muted);
        status.Margin = new Thickness(0, 12, 0, 0);
        _body.Children.Add(status);

        async Task Step(string text, double to, Action act)
        {
            status.Text = text;
            Anim(bar, WidthProperty, 420 * to, 400);
            try { act(); } catch { /* продолжаем */ }
            await Task.Delay(450);
        }

        var dir = Updater.InstallDir;
        await Step("Удаление ярлыков…", .25, InstallInfo.RemoveShortcuts);
        await Step("Удаление записи из списка приложений…", .5, InstallInfo.RemoveRegistry);
        if (_removeData)
            await Step("Удаление файлов и настроек пользователей…", .75, () => Directory.Delete(Profiles.Root, true));
        await Step("Удаление файлов программы…", 1, () =>
        {
            // Запущенный NovaOS.exe не может удалить сам себя — поручаем это cmd после выхода
            if (File.Exists(System.IO.Path.Combine(dir, InstallInfo.Marker)))
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{dir}\"")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = System.IO.Path.GetTempPath() });
        });
        _body.Children.Clear();
        var ok = Ico("", 46, Theme.Success);
        ok.HorizontalAlignment = HorizontalAlignment.Left;
        ok.Margin = new Thickness(0, 30, 0, 0);
        _body.Children.Add(ok);
        _body.Children.Add(new TextBlock { Text = "NovaOS удалена", FontSize = 26, FontFamily = Theme.Display, Foreground = Theme.Text, Margin = new Thickness(0, 12, 0, 6) });
        _body.Children.Add(Para("Спасибо, что попробовали!", 13));
        await Task.Delay(1800);
        Application.Current.Shutdown();
    }
}
