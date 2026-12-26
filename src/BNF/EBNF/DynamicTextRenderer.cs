using System.Collections;
using System.Data.Common;
using System.Globalization;
using System.Text;
using Bnf;

namespace Ebnf;

/// <summary>式の置換、条件分岐、繰り返しを含むテンプレートを展開します。</summary>
public static class DynamicTextRenderer
{
    private static readonly Lazy<EbnfByteParser> Parser = new(DynamicTextParser.Create);

    /// <summary>通常の文章用です。値を直接展開するため、SQL には RenderSql を使用してください。</summary>
    public static string Render(string template, IReadOnlyDictionary<string, object?> variables) =>
        RenderCore(template, variables, null);

    /// <summary>#{式} と ${式} を名前付きパラメーターに変換した未実行のコマンドを返します。</summary>
    /// <remarks>テンプレートと !{式} には信頼できる SQL のみを使用してください。
    /// 値のタグは引用符で囲まず、@p0、@p1 などは自動生成用に予約してください。
    /// 呼び出し元でコマンドを破棄してください。接続の開閉は行いません。</remarks>
    public static DbCommand RenderSql(DbConnection connection, string template,
        IReadOnlyDictionary<string, object?> variables)
    {
        if (connection is null) throw new ArgumentNullException(nameof(connection));
        var command = connection.CreateCommand();
        try
        {
            command.CommandText = RenderCore(template, variables, command);
            return command;
        }
        catch
        {
            command.Dispose();
            throw;
        }
    }

    private static string RenderCore(string template, IReadOnlyDictionary<string, object?> variables, DbCommand? command)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (variables is null) throw new ArgumentNullException(nameof(variables));
        var tree = Parser.Value.Parse("template", template, out var offset)
            ?? throw new FormatException(BnfMessages.Format("InvalidDynamicTemplate", offset));
        var output = new StringBuilder();
        var locals = new Stack<(string Name, object? Value)>();
        var evaluator = new DynamicExpressionEvaluator(Resolve);
        RenderBody(tree);
        return output.ToString();

        object? Resolve(BnfByteMatch reference)
        {
            object? current = variables;
            bool first = true;
            foreach (var id in reference.Children.Where(c => c.RuleName == "identifier"))
            {
                var key = id.Value;
                if (first)
                {
                    first = false;
                    var local = locals.FirstOrDefault(entry => entry.Name == key);
                    if (local.Name != null)
                    {
                        current = local.Value;
                        continue;
                    }
                }
                if (current is IReadOnlyDictionary<string, object?> map && map.TryGetValue(key, out var value))
                    current = value;
                else if (current is IDictionary dictionary && dictionary.Contains(key))
                    current = dictionary[key];
                else
                    throw new KeyNotFoundException(BnfMessages.Format("UnknownDynamicReference", reference.Value));
            }
            return current;
        }

        void RenderBody(BnfByteMatch body)
        {
            foreach (var part in body.Children)
            {
                var node = part.Children.Single();
                switch (node.RuleName)
                {
                    case "chunk":
                        output.Append(node.Value);
                        break;
                    case "replacement":
                        var expression = node.Children.Single(c => c.RuleName == "expression");
                        var value = evaluator.Evaluate(expression);
                        if (command == null || node.Source.Span[node.Offset] == '!')
                        {
                            output.Append(value);
                            break;
                        }
                        var parameter = command.CreateParameter();
                        parameter.ParameterName = "@p" + command.Parameters.Count.ToString(CultureInfo.InvariantCulture);
                        parameter.Value = value ?? DBNull.Value;
                        command.Parameters.Add(parameter);
                        output.Append(parameter.ParameterName);
                        break;
                    case "if-block":
                        RenderConditional(node);
                        break;
                    case "for-block":
                        RenderLoop(node);
                        break;
                    case "empty-tag":
                        break;
                    default:
                        throw new NotSupportedException(BnfMessages.Format("UnsupportedDynamicPart", node.RuleName));
                }
            }
        }

        void RenderConditional(BnfByteMatch block)
        {
            BnfByteMatch? condition = null;
            foreach (var child in block.Children)
            {
                if (child.RuleName == "expression")
                    condition = child;
                if (child.RuleName != "template") continue;
                // else は直前に条件式を持たない。
                if (condition == null || evaluator.Test(condition))
                {
                    RenderBody(child);
                    return;
                }
                condition = null;
            }
        }

        void RenderLoop(BnfByteMatch loop)
        {
            var source = loop.Children.Single(c => c.RuleName is "reference" or "random-call");
            object? collection;
            if (source.RuleName == "random-call")
            {
                var (min, max, count) = evaluator.RandomArguments(source);
                collection = RandomNumbers.Next(min, max, count);
            }
            else collection = Resolve(source);
            if (collection is not IEnumerable items || items is string)
                throw new ArgumentException(BnfMessages.Format("ExpectedDynamicCollection", source.Value));
            var name = loop.Children.Single(c => c.RuleName == "identifier").Value;
            var indexName = loop.Children.SingleOrDefault(c => c.RuleName == "index-variable")?.Value;
            if (indexName == name)
                throw new FormatException(BnfMessages.Format("DuplicateLoopVariable", name));
            var body = loop.Children.Single(c => c.RuleName == "template");
            long index = 0;
            foreach (var item in items)
            {
                locals.Push((name, item));
                if (indexName != null) locals.Push((indexName, index++));
                RenderBody(body);
                if (indexName != null) locals.Pop();
                locals.Pop();
            }
        }
    }
}
