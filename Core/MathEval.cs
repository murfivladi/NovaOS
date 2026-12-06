using System.Globalization;

namespace NovaOS.Core;

/// <summary>
/// Небольшой безопасный вычислитель выражений: + - * / ^ %, скобки,
/// sqrt sin cos tan (в градусах) ln log abs round, pi, e. Используется калькулятором, лаунчером и терминалом.
/// </summary>
public static class MathEval
{
    public static bool TryEval(string s, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        try
        {
            var p = new Parser(s);
            value = p.Parse();
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
        catch { return false; }
    }

    public static string Format(double v)
    {
        if (v != 0 && (Math.Abs(v) >= 1e15 || Math.Abs(v) < 1e-9))
            return v.ToString("G10", CultureInfo.InvariantCulture);
        return Math.Round(v, 10).ToString("0.##########", CultureInfo.InvariantCulture);
    }

    sealed class Parser
    {
        readonly string _s;
        int _i;
        public Parser(string s) => _s = s;

        public double Parse()
        {
            var v = Expr();
            Skip();
            if (_i < _s.Length) throw new FormatException();
            return v;
        }

        void Skip() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

        bool Eat(char c)
        {
            Skip();
            if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
            return false;
        }

        double Expr()
        {
            var v = Term();
            while (true)
            {
                if (Eat('+')) v += Term();
                else if (Eat('-') || Eat('−')) v -= Term();
                else return v;
            }
        }

        double Term()
        {
            var v = Factor();
            while (true)
            {
                if (Eat('*') || Eat('×')) v *= Factor();
                else if (Eat('/') || Eat('÷')) v /= Factor();
                else return v;
            }
        }

        double Factor()
        {
            if (Eat('-') || Eat('−')) return -Factor();
            if (Eat('+')) return Factor();
            var b = Postfix();
            return Eat('^') ? Math.Pow(b, Factor()) : b;
        }

        double Postfix()
        {
            var v = Primary();
            while (Eat('%')) v /= 100;
            return v;
        }

        double Primary()
        {
            Skip();
            if (Eat('('))
            {
                var v = Expr();
                if (!Eat(')')) throw new FormatException();
                return v;
            }
            if (_i >= _s.Length) throw new FormatException();
            char ch = _s[_i];
            if (char.IsDigit(ch) || ch == '.' || ch == ',')
            {
                int st = _i;
                while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.' || _s[_i] == ',')) _i++;
                return double.Parse(_s[st.._i].Replace(',', '.'), CultureInfo.InvariantCulture);
            }
            if (ch == 'π') { _i++; return Math.PI; }
            if (ch == '√') { _i++; return Math.Sqrt(Factor()); }
            if (char.IsLetter(ch))
            {
                int st = _i;
                while (_i < _s.Length && char.IsLetter(_s[_i])) _i++;
                var name = _s[st.._i].ToLowerInvariant();
                if (name == "pi") return Math.PI;
                if (name == "e") return Math.E;
                if (!Eat('(')) throw new FormatException();
                var a = Expr();
                if (!Eat(')')) throw new FormatException();
                const double deg = Math.PI / 180;
                return name switch
                {
                    "sqrt" => Math.Sqrt(a),
                    "sin" => Math.Round(Math.Sin(a * deg), 12),
                    "cos" => Math.Round(Math.Cos(a * deg), 12),
                    "tan" => Math.Round(Math.Tan(a * deg), 12),
                    "ln" => Math.Log(a),
                    "log" => Math.Log10(a),
                    "abs" => Math.Abs(a),
                    "round" => Math.Round(a),
                    _ => throw new FormatException()
                };
            }
            throw new FormatException();
        }
    }
}
