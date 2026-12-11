using System.Globalization;
using AnonGee.Core.Filters;

namespace AnonGee.Core.Bulk.Parameters;

/// <summary>
/// A small, safe arithmetic evaluator: the C# stand-in for the Python tool's
/// <c>eval(expr, {"__builtins__": None}, SAFE_MATH)</c>.
/// </summary>
/// <remarks>
/// Numbers, parentheses, unary + and -, <c>+ - * / // % **</c>, the constant <c>pi</c> and the
/// functions <c>abs round min max sin cos tan sqrt ceil floor</c> (each also accepted
/// Capitalised and UPPER, as the Python table did). Whole numbers stay whole (<c>2+3</c> is 5,
/// <c>7//2</c> is 3) and <c>/</c> always gives a real number, as in Python 3. Anything else is a
/// <see cref="FormatException"/> naming what was not understood. Nothing here can reach the
/// file system or the model.
/// </remarks>
public sealed class SafeMath
{
    private static readonly string[] Functions = ["abs", "round", "min", "max", "sin", "cos", "tan", "sqrt", "ceil", "floor"];

    private readonly string _text;
    private int _at;

    private SafeMath(string text) => _text = text;

    /// <summary>Evaluates <paramref name="expression"/>: a <see cref="long"/> or a <see cref="double"/>.</summary>
    /// <exception cref="FormatException">The expression is not arithmetic this evaluator accepts.</exception>
    public static object Evaluate(string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parser = new SafeMath(expression);
        var value = parser.Sum();
        parser.SkipSpace();
        if (parser._at < parser._text.Length)
        {
            throw new FormatException($"unexpected '{parser._text[parser._at..]}'");
        }

        return value;
    }

    /// <summary>Python's <c>str()</c> of a result: "5" for a whole number, "5.0" / "0.333..." for a real one.</summary>
    public static string Format(object value) => value switch
    {
        long l => l.ToString(CultureInfo.InvariantCulture),
        double d => PyText.Float(d),
        _ => throw new ArgumentException("not a number", nameof(value)),
    };

    private static double Real(object value) => value is long l ? l : (double)value;

    private object Sum()
    {
        var left = Product();
        while (true)
        {
            SkipSpace();
            if (Peek('+'))
            {
                _at++;
                left = Add(left, Product(), 1);
            }
            else if (Peek('-'))
            {
                _at++;
                left = Add(left, Product(), -1);
            }
            else
            {
                return left;
            }
        }
    }

    private static object Add(object left, object right, int sign) =>
        left is long a && right is long b ? (object)checked(a + (sign * b)) : Real(left) + (sign * Real(right));

    private object Product()
    {
        var left = Unary();
        while (true)
        {
            SkipSpace();
            if (Peek("//"))
            {
                _at += 2;
                left = FloorDivide(left, Unary());
            }
            else if (Peek('*') && !Peek("**"))
            {
                _at++;
                var right = Unary();
                left = left is long a && right is long b ? (object)checked(a * b) : Real(left) * Real(right);
            }
            else if (Peek('/'))
            {
                _at++;
                var right = Real(Unary());
                left = right == 0 ? throw new FormatException("division by zero") : Real(left) / right;
            }
            else if (Peek('%'))
            {
                _at++;
                left = Modulo(left, Unary());
            }
            else
            {
                return left;
            }
        }
    }

    private object Unary()
    {
        SkipSpace();
        if (Peek('-'))
        {
            _at++;
            var value = Unary();
            return value is long l ? (object)checked(-l) : -(double)value;
        }

        if (Peek('+'))
        {
            _at++;
            return Unary();
        }

        return Power();
    }

    // ** binds tighter than unary minus on its left and is right-associative: -2**2 is -4.
    private object Power()
    {
        var bottom = Atom();
        SkipSpace();
        if (!Peek("**"))
        {
            return bottom;
        }

        _at += 2;
        var top = Unary();
        if (bottom is long b && top is long t && t >= 0)
        {
            long result = 1;
            for (var i = 0; i < t; i++)
            {
                result = checked(result * b);
            }

            return result;
        }

        var value = Math.Pow(Real(bottom), Real(top));
        return double.IsNaN(value) ? throw new FormatException("math domain error") : value;
    }

    private object Atom()
    {
        SkipSpace();
        if (_at >= _text.Length)
        {
            throw new FormatException("unexpected end of formula");
        }

        var c = _text[_at];
        if (c == '(')
        {
            _at++;
            var inner = Sum();
            Expect(')');
            return inner;
        }

        if (char.IsAsciiDigit(c) || c == '.')
        {
            return Number();
        }

        if (char.IsAsciiLetter(c) || c == '_')
        {
            var start = _at;
            while (_at < _text.Length && (char.IsAsciiLetterOrDigit(_text[_at]) || _text[_at] == '_'))
            {
                _at++;
            }

            var name = _text[start.._at];
            var key = Known(name) ?? throw new FormatException($"name '{name}' is not defined");
            if (key == "pi")
            {
                return Math.PI;
            }

            return Call(key, name);
        }

        throw new FormatException($"invalid syntax at '{_text[_at..]}'");
    }

    private object Call(string function, string written)
    {
        SkipSpace();
        if (!Peek('('))
        {
            throw new FormatException($"'{written}' needs brackets, for example {written}(1)");
        }

        _at++;
        var args = new List<object>();
        SkipSpace();
        if (!Peek(')'))
        {
            args.Add(Sum());
            SkipSpace();
            while (Peek(','))
            {
                _at++;
                args.Add(Sum());
                SkipSpace();
            }
        }

        Expect(')');
        return Apply(function, args);
    }

    private static object Apply(string function, List<object> args)
    {
        object One() => args.Count == 1 ? args[0] : throw new FormatException($"{function}() takes exactly one argument ({args.Count} given)");
        switch (function)
        {
            case "abs":
                return One() is long l ? (object)Math.Abs(l) : Math.Abs((double)args[0]);
            case "round":
                if (args.Count == 1)
                {
                    return args[0] is long whole ? whole : (long)Math.Round((double)args[0], MidpointRounding.ToEven);
                }

                if (args.Count == 2 && args[1] is long digits)
                {
                    return args[0] is long same ? (object)same : Math.Round((double)args[0], (int)Math.Clamp(digits, 0, 15), MidpointRounding.ToEven);
                }

                throw new FormatException("round() takes a number and an optional whole number of digits");
            case "min" or "max":
                if (args.Count == 0)
                {
                    throw new FormatException($"{function} expected at least 1 argument, got 0");
                }

                var best = args[0];
                foreach (var next in args.Skip(1))
                {
                    var better = function == "min" ? Real(next) < Real(best) : Real(next) > Real(best);
                    if (better)
                    {
                        best = next;
                    }
                }

                return best;
            case "sqrt":
                var root = Real(One());
                return root < 0 ? throw new FormatException("math domain error") : Math.Sqrt(root);
            case "sin":
                return Math.Sin(Real(One()));
            case "cos":
                return Math.Cos(Real(One()));
            case "tan":
                return Math.Tan(Real(One()));
            case "ceil":
                return (long)Math.Ceiling(Real(One()));
            default:
                return (long)Math.Floor(Real(One()));
        }
    }

    private static object FloorDivide(object left, object right)
    {
        if (left is long a && right is long b)
        {
            if (b == 0)
            {
                throw new FormatException("integer division or modulo by zero");
            }

            var quotient = a / b;
            if (a % b != 0 && (a < 0) != (b < 0))
            {
                quotient--;
            }

            return (object)quotient;
        }

        var divisor = Real(right);
        if (divisor == 0)
        {
            throw new FormatException("float floor division by zero");
        }

        return (object)Math.Floor(Real(left) / divisor);
    }

    // Python's % takes the sign of the divisor.
    private static object Modulo(object left, object right)
    {
        if (left is long a && right is long b)
        {
            if (b == 0)
            {
                throw new FormatException("integer division or modulo by zero");
            }

            var r = a % b;
            return r != 0 && (r < 0) != (b < 0) ? r + b : r;
        }

        var divisor = Real(right);
        if (divisor == 0)
        {
            throw new FormatException("float modulo");
        }

        var m = Real(left) % divisor;
        return m != 0 && (m < 0) != (divisor < 0) ? m + divisor : m;
    }

    private static string? Known(string name)
    {
        if (name is "pi" or "Pi" or "PI")
        {
            return "pi";
        }

        return Functions.FirstOrDefault(f =>
            name == f
            || string.Equals(name, f.ToUpperInvariant(), StringComparison.Ordinal)
            || name == char.ToUpperInvariant(f[0]) + f[1..]);
    }

    private object Number()
    {
        var start = _at;
        while (_at < _text.Length && (char.IsAsciiDigit(_text[_at]) || _text[_at] == '.'))
        {
            _at++;
        }

        if (_at < _text.Length && _text[_at] is 'e' or 'E')
        {
            var save = _at;
            _at++;
            if (_at < _text.Length && _text[_at] is '+' or '-')
            {
                _at++;
            }

            if (_at < _text.Length && char.IsAsciiDigit(_text[_at]))
            {
                while (_at < _text.Length && char.IsAsciiDigit(_text[_at]))
                {
                    _at++;
                }
            }
            else
            {
                _at = save;
            }
        }

        var token = _text[start.._at];
        if (!token.Contains('.', StringComparison.Ordinal) && !token.Contains('e', StringComparison.OrdinalIgnoreCase)
            && long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var whole))
        {
            return whole;
        }

        return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var real)
            ? real
            : throw new FormatException($"invalid number '{token}'");
    }

    private void Expect(char c)
    {
        SkipSpace();
        if (!Peek(c))
        {
            throw new FormatException($"'{c}' was never closed or is missing");
        }

        _at++;
    }

    private bool Peek(char c) => _at < _text.Length && _text[_at] == c;

    private bool Peek(string s) => string.CompareOrdinal(_text, _at, s, 0, s.Length) == 0;

    private void SkipSpace()
    {
        while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
        {
            _at++;
        }
    }
}
