// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Globalization;

namespace LiveData.Core.Model
{
    /// <summary>
    /// Number fields accept small expressions, the way balancing is actually done:
    /// <c>*1.1</c>, <c>+10%</c>, <c>-5%</c>, <c>/2</c>, <c>+25</c> change the current value;
    /// <c>12*3+4</c> or <c>=100/3</c> set it. A plain number is just a number.
    /// </summary>
    /// <remarks>
    /// A leading <c>+</c>, <c>*</c>, <c>x</c> or <c>/</c> is relative to the current value. A leading
    /// <c>-</c> is relative only with a space or a percent sign (<c>- 5</c>, <c>-5%</c>), because
    /// <c>-5</c> must still mean minus five. Both '.' and ',' are accepted as the decimal point.
    /// A percent belongs to the number before it, as on a calculator: <c>7+10%</c> is 7.7, and a bare
    /// <c>50%</c> is half the current value.
    /// </remarks>
    public static class NumberExpression
    {
        /// <summary>True if the text is more than a plain number and needs evaluating.</summary>
        public static bool IsExpression(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            char c0 = t[0];
            if (c0 == '+' || c0 == '*' || c0 == 'x' || c0 == 'X' || c0 == '/' || c0 == '=' || c0 == '(') return true;
            if (t.IndexOf('%') >= 0) return true;
            for (int i = 1; i < t.Length; i++)
            {
                char c = t[i];
                if (c == '+' || c == '*' || c == '/' || c == '(' || c == ')' || c == ' ') return true;
                if (c == '-' && t[i - 1] != 'e' && t[i - 1] != 'E') return true;
            }
            return false;
        }

        /// <summary>Evaluates <paramref name="text"/> against <paramref name="current"/>.</summary>
        public static bool TryEvaluate(string text, double current, out double result)
        {
            result = current;
            if (string.IsNullOrEmpty(text)) return false;
            string t = text.Trim().Replace(',', '.');
            if (t.Length == 0) return false;

            try
            {
                if (t[0] == '=') { result = new Parser(t.Substring(1)).ParseAll(); return IsFinite(result); }

                char op = t[0];
                bool percent = t.EndsWith("%", StringComparison.Ordinal);
                bool relative = op == '+' || op == '*' || op == 'x' || op == 'X' || op == '/' ||
                                (op == '-' && (percent || (t.Length > 1 && t[1] == ' ')));

                // "+10%" is "current + 10%": put the current value in front and read it as one expression.
                if (relative) t = "(" + current.ToString("0.#################", CultureInfo.InvariantCulture) + ")" + t;

                var parser = new Parser(t);
                double v = parser.ParseAll();
                result = !relative && parser.BarePercent ? current * v : v;   // "50%": half of the current value
                return IsFinite(result);
            }
            catch (FormatException) { return false; }
        }

        private static bool IsFinite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        // expr := term (('+'|'-') term)* ; term := unary (('*'|'/') unary)* ; unary := '-' unary | primary
        // primary := (number | '(' expr ')') '%'?
        // "a + b%" adds b percent of a (likewise '-'); anywhere else "b%" is b / 100.
        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            private bool _percent;          // the term just read was "n%"
            private int _depth;

            public Parser(string s) { _s = s; }

            /// <summary>The whole text was a single percentage, such as "50%".</summary>
            public bool BarePercent { get; private set; }

            public double ParseAll()
            {
                double v = Expr();
                Skip();
                if (_i != _s.Length) throw new FormatException("unexpected '" + _s[_i] + "'");
                return v;
            }

            private double Expr()
            {
                _depth++;
                double v = Term();
                bool single = true;
                bool bare = _percent;
                for (;;)
                {
                    Skip();
                    if (Eat('+')) { double r = Term(); v += _percent ? v * r : r; single = false; }
                    else if (Eat('-')) { double r = Term(); v -= _percent ? v * r : r; single = false; }
                    else break;
                }
                _depth--;
                if (_depth == 0) BarePercent = single && bare;
                _percent = false;
                return v;
            }

            private double Term()
            {
                double v = Unary();
                bool percent = _percent;
                for (;;)
                {
                    Skip();
                    if (Eat('*') || Eat('x') || Eat('X')) { v *= Unary(); percent = false; }
                    else if (Eat('/')) { v /= Unary(); percent = false; }
                    else { _percent = percent; return v; }
                }
            }

            private double Unary()
            {
                Skip();
                if (Eat('-')) return -Unary();
                if (Eat('+')) return Unary();
                return Primary();
            }

            private double Primary()
            {
                Skip();
                double v;
                if (Eat('('))
                {
                    v = Expr();
                    Skip();
                    if (!Eat(')')) throw new FormatException("missing ')'");
                }
                else
                {
                    int start = _i;
                    while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.' ||
                           ((_s[_i] == 'e' || _s[_i] == 'E') && _i > start))) _i++;
                    if (_i == start) throw new FormatException("number expected");
                    v = double.Parse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
                }
                Skip();
                _percent = Eat('%');
                return _percent ? v / 100.0 : v;
            }

            private void Skip() { while (_i < _s.Length && _s[_i] == ' ') _i++; }

            private bool Eat(char c)
            {
                if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
                return false;
            }
        }
    }
}
