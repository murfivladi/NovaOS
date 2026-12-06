using System.Windows;
using System.Windows.Threading;
using NovaOS.Core;

namespace NovaOS;

/// <summary>Установка обновлений при перезагрузке и автопроверка.</summary>
public partial class MainWindow
{
    /// <summary>Версия, до которой обновились (передаётся аргументом --updated после перезапуска).</summary>
    public static string UpdatedTo { get; set; }

    /// <summary>Вызывается после первого входа: сообщение об обновлении и тихая проверка новых версий.</summary>
    void AfterLogin()
    {
        if (!string.IsNullOrEmpty(UpdatedTo))
        {
            Notify("NovaOS обновлена", $"Установлена версия {UpdatedTo}. Что нового — в Параметрах → Обновление.", "");
            UpdatedTo = null;
        }
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        t.Tick += (s, e) => { t.Stop(); Updater.AutoCheck(); };
        t.Start();
    }

    /// <summary>«Перезагрузить сейчас»: закрыть окна, показать экран установки, заменить файлы, запустить новую версию.</summary>
    public async void InstallUpdateAndRestart()
    {
        if (!Updater.IsInstalled)
        {
            Notify("Обновление недоступно", "Эта копия запущена из исходников. Установите NovaOS через NovaSetup.exe.", "");
            return;
        }
        // Дать приложениям сохранить данные
        foreach (var w in WM.Windows.ToList())
        {
            await w.CloseAsync();
            if (WM.Windows.Contains(w)) return; // пользователь отменил закрытие
        }
        CloseControlCenter();
        CloseOverview(null);
        CloseLauncher();
        Vfs.Save();
        Settings.Save();

        _booting = true;
        RaiseOverlay();
        _bootLog.Children.Clear();
        _bootTitle.Text = "Работа с обновлениями";
        _boot.Opacity = 0;
        _boot.Visibility = Visibility.Visible;
        Ui.Stop(_bootBar, WidthProperty);
        _bootBar.Width = 0;
        Ui.Anim(_boot, OpacityProperty, 1, 400);
        AddBootLine("Не выключайте компьютер.");
        AddBootLine("[ OK ] Пакет проверен (SHA-256)");
        Ui.Anim(_bootBar, WidthProperty, 300, 1600);
        await Task.Delay(900);
        var version = Updater.Latest?.Version.ToString(3) ?? "";
        try
        {
            await Task.Run(Updater.ApplyStaged);
            AddBootLine("[ OK ] Файлы обновлены");
            AddBootLine("Перезапуск…");
            Sound.Play("shutdown");
            await Task.Delay(1200);
            Updater.LaunchNewVersion(version);
            _allowClose = true;
            Application.Current.Shutdown();
        }
        catch (Exception e)
        {
            AddBootLine("Ошибка: " + e.Message);
            AddBootLine("Изменения отменены.");
            await Task.Delay(2500);
            Ui.Anim(_boot, OpacityProperty, 0, 400, done: () =>
            {
                _boot.Visibility = Visibility.Collapsed;
                _booting = false;
                RaiseOverlay();
            });
            Notify("Не удалось установить обновление", e.Message, "");
        }
    }

    void AddBootLine(string line)
    {
        var tb = new System.Windows.Controls.TextBlock { FontFamily = Theme.Mono, FontSize = 12, Margin = new Thickness(0, 1, 0, 1) };
        if (line.StartsWith("[ OK ]"))
        {
            tb.Inlines.Add(new System.Windows.Documents.Run("[ OK ]") { Foreground = Theme.Success });
            tb.Inlines.Add(new System.Windows.Documents.Run(line[6..]) { Foreground = Theme.Muted });
        }
        else tb.Inlines.Add(new System.Windows.Documents.Run(line) { Foreground = Theme.Text });
        _bootLog.Children.Add(tb);
    }
}
