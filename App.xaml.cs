using System.Text;
using System.Windows;
using NovaOS.Core;

namespace NovaOS;

public partial class App : Application
{
    /// <summary>Оболочка полностью запустилась (после этого ошибки показываются уведомлениями).</summary>
    public static bool Started { get; set; }

    public static string LogPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NovaOS", "crash.log");

    public static void Trace(string msg)
    {
        try { Console.WriteLine("[NovaOS] " + msg); } catch { /* нет консоли */ }
    }

    public static void Log(Exception ex, string where)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}\n{ex}\n\n");
        }
        catch { /* ignore */ }
    }

    /// <summary>Понятный текст ошибки: цепочка сообщений + стек самой внутренней.</summary>
    static string Describe(Exception ex)
    {
        var sb = new StringBuilder();
        var e = ex;
        Exception inner = ex;
        while (e != null)
        {
            sb.AppendLine($"• {e.GetType().Name}: {e.Message}");
            inner = e;
            e = e.InnerException;
        }
        sb.AppendLine();
        sb.AppendLine(inner.StackTrace);
        return sb.ToString();
    }

    static void ShowFatal(Exception ex, string where)
    {
        Log(ex, where);
        var text = Describe(ex);
        try { Console.Error.WriteLine("[NovaOS] ОШИБКА ЗАПУСКА (" + where + "):\n" + text); } catch { }
        MessageBox.Show(
            "NovaOS не смог запуститься.\n\n" + text + "\n\nПолный отчёт сохранён в:\n" + LogPath +
            "\n\n(Ctrl+C копирует текст этого окна)",
            "NovaOS — ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        Trace("запуск…");

        AppDomain.CurrentDomain.UnhandledException += (s, a) =>
        {
            if (a.ExceptionObject is Exception ex) ShowFatal(ex, "AppDomain");
        };
        TaskScheduler.UnobservedTaskException += (s, a) =>
        {
            Log(a.Exception, "Task");
            a.SetObserved();
        };
        DispatcherUnhandledException += (s, a) =>
        {
            a.Handled = true;
            if (!Started)
            {
                // Ошибка до появления оболочки: показываем и выходим, а не висим без окна
                ShowFatal(a.Exception, "Startup");
                Shutdown(1);
                return;
            }
            Log(a.Exception, "Runtime");
            Sound.Play("error");
            try { NovaOS.MainWindow.Shell?.Notify("Ошибка в приложении", a.Exception.Message, ""); }
            catch { /* ignore */ }
        };

        try
        {
            // В ресурсы приложения кладём отдельную копию: WPF замораживает кисти в ресурсах,
            // а Theme.Accent должна оставаться изменяемой
            Resources["AccentBrush"] = new System.Windows.Media.SolidColorBrush(Theme.Accent.Color);
        }
        catch (Exception ex)
        {
            ShowFatal(ex, "Theme");
            Shutdown(1);
            return;
        }
        base.OnStartup(e);

        var args = e.Args;
        Updater.CleanupOld();
        if (args.Contains("--uninstall"))
        {
            Profiles.Load();
            Settings.Load();
            new UninstallWindow().Show();
            return;
        }
        int u = Array.IndexOf(args, "--updated");
        if (u >= 0 && u + 1 < args.Length) NovaOS.MainWindow.UpdatedTo = args[u + 1];
        try
        {
            var w = new NovaOS.MainWindow();
            MainWindow = w;
            w.Show();
        }
        catch (Exception ex)
        {
            ShowFatal(ex, "Startup");
            Shutdown(1);
        }
    }
}
