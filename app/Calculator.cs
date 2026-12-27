using System.Globalization;
using System.Text;

namespace TinyCalc;

/// <summary>Small recursive-descent expression evaluator. No external packages.</summary>
public static class Calculator
{
    private static readonly string[] FunctionNames =
        { "sqrt", "abs", "log", "ln", "exp", "sin", "cos", "tan" };

    /// <summary>Normalize full-width / Japanese IME input into a plain expression.</summary>
    public static string Normalize(string s)
    {
        s = s.Replace("π", "pi");
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            char n = c switch
            {
                >= '０' and <= '９' => (char)('0' + (c - '０')),
                '＋' => '+',
                '－' or '―' or '−' => '-',
                '＊' => '*', '／' => '/', '．' => '.', '，' => ',',
                '（' => '(', '）' => ')', '％' => '%', '＾' => '^',
                '×' => '*', '÷' => '/',
                _ => c,
            };
            sb.Append(n);
        }
        string r = sb.ToString();
        // Thousands separators: remove commas between digits.
        r = System.Text.RegularExpressions.Regex.Replace(r, @"(?<=\d),(?=\d)", "");
        return r.Trim().TrimEnd('=').Trim();
    }

    /// <summary>True when the (normalized) text should be treated as a math expression.</summary>
    public static bool LooksLikeMath(string normalized)
    {
        if (string.IsNullOrWhiteSpace(normalized)) return false;
        if (!normalized.Any(char.IsDigit)) return false;
        string t = normalized.ToLowerInvariant();
        foreach (var f in FunctionNames) t = t.Replace(f, "");
        t = t.Replace("pi", "");
        return t.All(c => char.IsDigit(c) || " +-*/^%().".Contains(c));
    }

    public static bool TryEvaluate(string normalized, out double value, out string error)
    {
        try
        {
            var p = new Parser(normalized);
            value = p.ParseExpression();
            p.ExpectEnd();
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                error = "計算結果が範囲外です";
                value = 0;
                return false;
            }
            error = "";
            return true;
        }
        catch (Exception ex)
        {
            value = 0;
            error = ex.Message;
            return false;
        }
    }

    public static string Format(double v)
    {
        if (v == Math.Truncate(v) && Math.Abs(v) < 1e15)
            return ((long)v).ToString(CultureInfo.InvariantCulture);
        double r = double.Parse(v.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        if (r == Math.Truncate(r) && Math.Abs(r) < 1e15)
            return ((long)r).ToString(CultureInfo.InvariantCulture);
        return r.ToString("G12", CultureInfo.InvariantCulture);
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _pos;

        public Parser(string s) { _s = s; }

        private char Peek()
        {
            SkipSpaces();
            return _pos < _s.Length ? _s[_pos] : '\0';
        }

        private void SkipSpaces() { while (_pos < _s.Length && _s[_pos] == ' ') _pos++; }

        public void ExpectEnd()
        {
            if (Peek() != '\0') throw new FormatException("式の終わりが不正です");
        }

        public double ParseExpression()
        {
            double v = ParseTerm();
            while (true)
            {
                char c = Peek();
                if (c == '+') { _pos++; v += ParseTerm(); }
                else if (c == '-') { _pos++; v -= ParseTerm(); }
                else return v;
            }
        }

        private double ParseTerm()
        {
            double v = ParseFactor();
            while (true)
            {
                char c = Peek();
                if (c == '*') { _pos++; v *= ParseFactor(); }
                else if (c == '/')
                {
                    _pos++;
                    double d = ParseFactor();
                    if (d == 0) throw new DivideByZeroException("0で割ることはできません");
                    v /= d;
                }
                else if (c == '%' && NextIsOperandStart())
                {
                    _pos++;
                    double d = ParseFactor();
                    if (d == 0) throw new DivideByZeroException("0で割ることはできません");
                    v %= d;
                }
                else return v;
            }
        }

        /// <summary>After '%': if an operand follows, '%' is modulo; otherwise it is postfix percent.</summary>
        private bool NextIsOperandStart()
        {
            int i = _pos + 1;
            while (i < _s.Length && _s[i] == ' ') i++;
            if (i >= _s.Length) return false;
            char c = _s[i];
            return char.IsDigit(c) || c == '(' || c == '.' || char.IsLetter(c);
        }

        private double ParseFactor()
        {
            double v = ParseUnary();
            if (Peek() == '^')
            {
                _pos++;
                double exp = ParseFactor(); // right-associative
                v = Math.Pow(v, exp);
            }
            return v;
        }

        private double ParseUnary()
        {
            char c = Peek();
            if (c == '-') { _pos++; return -ParseUnary(); }
            if (c == '+') { _pos++; return ParseUnary(); }
            return ParsePostfix();
        }

        private double ParsePostfix()
        {
            double v = ParsePrimary();
            while (Peek() == '%' && !NextIsOperandStart())
            {
                _pos++;
                v /= 100.0;
            }
            return v;
        }

        private double ParsePrimary()
        {
            char c = Peek();
            if (c == '(')
            {
                _pos++;
                double v = ParseExpression();
                if (Peek() != ')') throw new FormatException("「)」がありません");
                _pos++;
                return v;
            }
            if (char.IsDigit(c) || c == '.')
            {
                int start = _pos;
                bool dot = false;
                while (_pos < _s.Length && (char.IsDigit(_s[_pos]) || _s[_pos] == '.'))
                {
                    if (_s[_pos] == '.') { if (dot) break; dot = true; }
                    _pos++;
                }
                return double.Parse(_s[start.._pos], CultureInfo.InvariantCulture);
            }
            if (char.IsLetter(c))
            {
                int start = _pos;
                while (_pos < _s.Length && char.IsLetter(_s[_pos])) _pos++;
                string name = _s[start.._pos].ToLowerInvariant();
                if (name == "pi") return Math.PI;
                if (name == "e") return Math.E;
                if (Peek() != '(') throw new FormatException($"「{name}」の使い方が不正です");
                _pos++;
                double arg = ParseExpression();
                if (Peek() != ')') throw new FormatException("「)」がありません");
                _pos++;
                return name switch
                {
                    "sqrt" => arg < 0 ? throw new FormatException("負の数の平方根は計算できません") : Math.Sqrt(arg),
                    "abs" => Math.Abs(arg),
                    "log" => arg <= 0 ? throw new FormatException("logの引数は正の数にしてください") : Math.Log10(arg),
                    "ln" => arg <= 0 ? throw new FormatException("lnの引数は正の数にしてください") : Math.Log(arg),
                    "exp" => Math.Exp(arg),
                    "sin" => Math.Sin(arg),
                    "cos" => Math.Cos(arg),
                    "tan" => Math.Tan(arg),
                    _ => throw new FormatException($"不明な関数「{name}」です"),
                };
            }
            throw new FormatException("式を解釈できません");
        }
    }
}
