using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Монитор системы: живые графики ЦП и памяти реального компьютера.</summary>
public class MonitorApp : AppBase
{
    readonly Chart _cpuChart, _ramChart;
    readonly TextBlock _cpuVal, _ramVal, _ramSub;
    readonly Dictionary<string, TextBlock> _info = new();
    int _tick;

    public override double PrefWidth => 820;
    public override double PrefHeight => 560;

    public MonitorApp()
    {
        var root = new StackPanel { Margin = new Thickness(18) };

        var charts = new Grid();
        charts.ColumnDefinitions.Add(new ColumnDefinition());
        charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        charts.ColumnDefinitions.Add(new ColumnDefinition());

        _cpuVal = BigValue();
        _cpuChart = new Chart(Theme.Parse("#5BE7FF")) { Height = 120, Margin = new Thickness(0, 10, 0, 0) };
        var cpuCard = Card(new StackPanel { Children = { Txt("ПРОЦЕССОР", 11, Theme.Muted, FontWeights.SemiBold), _cpuVal, Txt($"{Environment.ProcessorCount} логических ядер", 12, Theme.Muted), _cpuChart } });
        charts.Children.Add(cpuCard);

        _ramVal = BigValue();
        _ramSub = Txt("", 12, Theme.Muted);
        _ramChart = new Chart(Theme.Parse("#F472B6")) { Height = 120, Margin = new Thickness(0, 10, 0, 0) };
        var ramCard = Card(new StackPanel { Children = { Txt("ПАМЯТЬ", 11, Theme.Muted, FontWeights.SemiBold), _ramVal, _ramSub, _ramChart } });
        Grid.SetColumn(ramCard, 2);
        charts.Children.Add(ramCard);
        root.Children.Add(charts);

        var info = new Grid();
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        info.ColumnDefinitions.Add(new ColumnDefinition());
        string[] keys = { "Компьютер", "Windows", "Платформа", "Время работы ПК", "Батарея", "Процессов в Windows", "NovaOS: окна", "NovaOS: файлы" };
        for (int i = 0; i < keys.Length; i++)
        {
            info.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            var k = Txt(keys[i], 13, Theme.Muted);
            var v = Txt("—", 13, Theme.Text);
            Grid.SetRow(k, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            info.Children.Add(k);
            info.Children.Add(v);
            _info[keys[i]] = v;
        }
        root.Children.Add(Card(new StackPanel { Children = { Txt("СВЕДЕНИЯ", 11, Theme.Muted, FontWeights.SemiBold), new Border { Height = 8 }, info } }));

        Children.Add(new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        _info["Компьютер"].Text = Environment.MachineName;
        _info["Windows"].Text = RuntimeInformation.OSDescription;
        _info["Платформа"].Text = $".NET {Environment.Version} · {RuntimeInformation.OSArchitecture}";
        SysInfo.Updated += Update;
        Update();
    }

    static TextBlock BigValue() => new() { FontSize = 38, FontWeight = FontWeights.Light, FontFamily = Theme.Display, Foreground = Theme.Text, Margin = new Thickness(0, 2, 0, 0) };

    public override void OnClosed() => SysInfo.Updated -= Update;

    void Update()
    {
        _cpuVal.Text = $"{SysInfo.Cpu:0}%";
        _ramVal.Text = $"{SysInfo.Ram:0}%";
        double used = (SysInfo.TotalRam - SysInfo.AvailRam) / 1024.0 / 1024 / 1024, total = SysInfo.TotalRam / 1024.0 / 1024 / 1024;
        _ramSub.Text = $"{used:0.0} из {total:0.0} ГБ";
        _cpuChart.SetData(SysInfo.CpuHistory);
        _ramChart.SetData(SysInfo.RamHistory);
        _info["Время работы ПК"].Text = SysInfo.UptimeText;
        _info["Батарея"].Text = SysInfo.Battery is int b ? $"{b}%{(SysInfo.Charging ? " · заряжается" : "")}" : "нет (стационарное питание)";
        _info["NovaOS: окна"].Text = Os.Shell.WM.Windows.Count.ToString();
        if (_tick++ % 3 == 0)
        {
            try { _info["Процессов в Windows"].Text = Process.GetProcesses().Length.ToString(); } catch { }
            _info["NovaOS: файлы"].Text = $"{Vfs.Walk().Count()} объектов · {Vfs.FormatBytes(Vfs.SizeOf(Vfs.Root))}";
        }
    }
}
