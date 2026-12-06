using System.Windows;

namespace NovaSetup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (s, a) =>
        {
            a.Handled = true;
            MessageBox.Show(a.Exception.ToString(), "Установщик NovaOS — ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        };
        base.OnStartup(e);
    }
}
