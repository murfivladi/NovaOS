using System.Windows;
using System.Windows.Controls;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace HelloModule;

/// <summary>Минимальное приложение-модуль: появится в доке и лаунчере после установки.</summary>
[NovaApp("hello", "Привет", Glyph = "", Color = "#F472B6", Description = "Пример модуля NovaOS")]
public class HelloApp : AppBase
{
    public override double PrefWidth => 420;
    public override double PrefHeight => 260;

    public HelloApp()
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(Txt("Привет из модуля!", 22, Theme.Text, FontWeights.SemiBold));
        var b = Btn("Показать уведомление", () => Os.Notify("Модуль", "HelloModule работает", ""), primary: true);
        b.Margin = new Thickness(0, 16, 0, 0);
        sp.Children.Add(b);
        Children.Add(sp);
    }
}
