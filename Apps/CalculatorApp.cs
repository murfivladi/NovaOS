using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS.Apps;

/// <summary>Калькулятор с живым предпросмотром результата и вводом с клавиатуры.</summary>
public class CalculatorApp : AppBase
{
    string _expr = "";
    bool _justEvaluated;
    readonly TextBlock _exprText, _result;

    public override double PrefWidth => 360;
    public override double PrefHeight => 570;

    static readonly string[,] Keys =
    {
        { "√", "^", "π", "⌫" },
        { "C", "(", ")", "÷" },
        { "7", "8", "9", "×" },
        { "4", "5", "6", "−" },
        { "1", "2", "3", "+" },
        { "%", "0", ".", "=" },
    };

    public CalculatorApp()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Background = Brushes.Transparent;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        _exprText = new TextBlock { FontSize = 16, Foreground = Theme.Muted, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, MinHeight = 22 };
        _result = new TextBlock
        {
            Text = "0", FontSize = 48, FontWeight = FontWeights.Light, FontFamily = Theme.Display, Foreground = Theme.Text,
            TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis
        };
        Children.Add(new StackPanel { Margin = new Thickness(22, 18, 22, 8), Children = { _exprText, _result } });

        var grid = new Grid { Margin = new Thickness(12, 4, 12, 12) };
        for (int c = 0; c < 4; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < Keys.GetLength(0); r++) grid.RowDefinitions.Add(new RowDefinition());
        for (int r = 0; r < Keys.GetLength(0); r++)
            for (int c = 0; c < 4; c++)
            {
                var k = Keys[r, c];
                bool isDigit = char.IsDigit(k[0]) || k == ".";
                bool isEq = k == "=";
                bool isOp = "÷×−+^√π()%".Contains(k);
                var fg = isEq ? Theme.OnAccent : k == "C" ? B(0xFF, 0x7A, 0x8F) : isOp ? Theme.Accent : Theme.Text;
                Brush bg = isEq ? Theme.Accent : isDigit ? B(255, 255, 255, 0x12) : B(255, 255, 255, 0x08);
                var label = new TextBlock
                {
                    Text = k, FontSize = isDigit ? 21 : 18, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, FontWeight = isEq ? FontWeights.SemiBold : FontWeights.Normal
                };
                var key = k;
                var btn = Clickable(label, () => Press(key), new Thickness(0), 14, bg, isEq ? null : Theme.Hover);
                btn.Margin = new Thickness(4);
                if (isEq) btn.Effect = AccentGlow(18, .6);
                Grid.SetRow(btn, r);
                Grid.SetColumn(btn, c);
                grid.Children.Add(btn);
            }
        Grid.SetRow(grid, 1);
        Children.Add(grid);

        PreviewKeyDown += (s, e) =>
        {
            string k = e.Key switch
            {
                Key.Enter => "=", Key.Back => "⌫", Key.Escape or Key.Delete => "C", _ => null
            };
            if (k == null) return;
            e.Handled = true;
            Press(k);
        };
        PreviewTextInput += (s, e) =>
        {
            var t = e.Text;
            if (t.Length != 1) return;
            string k = t switch
            {
                "*" => "×", "/" => "÷", "-" => "−", "," => ".", "=" => "=",
                _ => "0123456789.+()^%".Contains(t) ? t : null
            };
            if (k == null) return;
            e.Handled = true;
            Press(k);
        };
        MouseDown += (s, e) => Focus();
    }

    static string Pretty(string e) => e.Replace("sqrt(", "√(").Replace("pi", "π").Replace("*", "×").Replace("/", "÷").Replace("-", "−");

    void Press(string k)
    {
        switch (k)
        {
            case "C":
                _expr = "";
                _result.Text = "0";
                _exprText.Text = "";
                _justEvaluated = false;
                return;
            case "⌫":
                if (_expr.EndsWith("sqrt(")) _expr = _expr[..^5];
                else if (_expr.EndsWith("pi")) _expr = _expr[..^2];
                else if (_expr.Length > 0) _expr = _expr[..^1];
                break;
            case "=":
                if (MathEval.TryEval(_expr, out var v))
                {
                    _exprText.Text = Pretty(_expr) + " =";
                    _expr = MathEval.Format(v);
                    _result.Text = _expr;
                    _justEvaluated = true;
                }
                else if (_expr.Length > 0) _result.Text = "Ошибка";
                return;
            default:
                var token = k switch { "÷" => "/", "×" => "*", "−" => "-", "√" => "sqrt(", "π" => "pi", _ => k };
                if (_justEvaluated && (char.IsDigit(token[0]) || token == "sqrt(" || token == "pi" || token == "(")) _expr = "";
                _expr += token;
                break;
        }
        _justEvaluated = false;
        _exprText.Text = Pretty(_expr);
        if (_expr.Length == 0) _result.Text = "0";
        else if (MathEval.TryEval(_expr, out var preview)) _result.Text = MathEval.Format(preview);
    }
}
