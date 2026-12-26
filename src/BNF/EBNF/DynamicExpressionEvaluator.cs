using System.Globalization;
using System.Text;
using Bnf;

namespace Ebnf;

/// <summary>文法の優先順位に従い、現在のループ変数を参照しながら式を評価します。</summary>
internal sealed class DynamicExpressionEvaluator(Func<BnfByteMatch, object?> resolve)
{
    private static readonly string[] DateFormats =
        ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];

    internal bool Test(BnfByteMatch expression) =>
        Evaluate(expression) is bool result ? result : throw TypeError(expression);

    internal object? Evaluate(BnfByteMatch node)
    {
        switch (node.RuleName)
        {
            case "expression":
                return Evaluate(node.Children.Single());
            case "or-expr":
            case "and-expr":
                if (node.Children.Count == 1) return Evaluate(node.Children[0]);
                bool stopOn = node.RuleName == "or-expr";
                foreach (var operand in node.Children)
                {
                    if (operand.RuleName is "ws" or "logical-gap") continue;
                    if (Test(operand) == stopOn) return stopOn;
                }
                return !stopOn;
            case "not-expr":
                return node.Children.Count == 1 ? Evaluate(node.Children[0]) : !Test(node.Children.Last());
            case "comparison":
            case "sum":
            case "product":
                return EvaluateBinary(node);
            case "factor":
                var child = node.Children.First(c => c.RuleName != "ws");
                if (child.RuleName != "factor") return Evaluate(child);
                var number = Number(Evaluate(child), child);
                return node.Source.Span[node.Offset] == '-' ? -number : number;
            case "value":
                return ReadValue(node);
            default:
                throw new NotSupportedException(BnfMessages.Format("UnsupportedDynamicPart", node.RuleName));
        }
    }

    private object? EvaluateBinary(BnfByteMatch node)
    {
        var previous = node.Children[0];
        var result = Evaluate(previous);
        for (int i = 1; i < node.Children.Count; i++)
        {
            var operand = node.Children[i];
            if (operand.RuleName == "ws") continue;
            // 演算子は終端記号なので、隣接するオペランド間の原文から取り出す。
            int start = previous.Offset + previous.Length;
            var op = Encoding.ASCII.GetString(node.Source.Slice(start, operand.Offset - start).ToArray()).Trim();
            var right = Evaluate(operand);
            if (node.RuleName == "comparison") return Compare(result, right, op, node);
            var a = Number(result, node);
            var b = Number(right, operand);
            result = op switch
            {
                "+" => a + b,
                "-" => a - b,
                "*" => a * b,
                "/" when b == 0 => throw new DivideByZeroException(BnfMessages.Format("DynamicDivisionByZero", operand.Offset)),
                "/" => a / b,
                _ => throw TypeError(node)
            };
            previous = operand;
        }
        return result;
    }

    internal (int Min, int Max, int Count) RandomArguments(BnfByteMatch call)
    {
        var args = call.Children.Where(c => c.RuleName == "expression").Select(arg =>
        {
            var value = Number(Evaluate(arg), arg);
            if (value != decimal.Truncate(value) || value < int.MinValue || value > int.MaxValue)
                throw TypeError(arg);
            return (int)value;
        }).ToArray();
        return (args[0], args[1], args.Length == 3 ? args[2] : 1);
    }

    private object? ReadValue(BnfByteMatch node)
    {
        var token = node.Children[0];
        switch (token.RuleName)
        {
            case "random-call":
                var (min, max, count) = RandomArguments(token);
                return count == 1 ? RandomNumbers.Next(min, max)
                    : string.Join(",", RandomNumbers.Next(min, max, count));
            case "reference":
                return resolve(token);
            case "number":
                return decimal.Parse(token.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            case "string":
                var text = token.Value;
                var result = new StringBuilder();
                for (int i = 1; i < text.Length - 1; i++)
                {
                    if (text[i] is '\'' or '\\') i++;
                    result.Append(text[i]);
                }
                return result.ToString();
            case "datetime":
                if (DateTime.TryParseExact(token.Children.Single().Value, DateFormats,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
                throw new FormatException(BnfMessages.Format("InvalidDynamicDate", token.Offset));
            default:
                return node.Value switch
                {
                    "true" => true,
                    "false" => false,
                    "null" or "nothing" => null,
                    _ => throw TypeError(node)
                };
        }
    }

    private static bool IsNumber(object? value) =>
        value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;

    private static decimal Number(object? value, BnfByteMatch node) =>
        IsNumber(value) ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : throw TypeError(node);

    private static bool Compare(object? left, object? right, string op, BnfByteMatch node)
    {
        if (IsNumber(left) && IsNumber(right))
        {
            left = Number(left, node);
            right = Number(right, node);
        }
        if (op == "=") return Equals(left, right);
        if (op is "!=" or "<>") return !Equals(left, right);
        int order = (left, right) switch
        {
            (decimal a, decimal b) => a.CompareTo(b),
            (string a, string b) => string.CompareOrdinal(a, b),
            (DateTime a, DateTime b) => a.CompareTo(b),
            _ => throw TypeError(node)
        };
        return op switch
        {
            "<" => order < 0,
            "<=" => order <= 0,
            ">" => order > 0,
            ">=" => order >= 0,
            _ => throw TypeError(node)
        };
    }

    private static InvalidOperationException TypeError(BnfByteMatch node) =>
        new(BnfMessages.Format("DynamicTypeMismatch", node.Offset, node.Length));
}
