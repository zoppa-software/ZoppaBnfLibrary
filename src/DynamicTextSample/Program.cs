using Ebnf;

const string template = "私は{foreach item in items}#{item},{end for}が好きです。";
string[] items = args.Length == 0 ? ["桃", "リンゴ", "イチゴ"] : args;
Console.WriteLine(DynamicTextRenderer.Render(template, new Dictionary<string, object?> { ["items"] = items }));
