using Ebnf;
using Xunit;

namespace Bnf.Tests;

public class DynamicTextRendererTests
{
    private const string Template = "私は{foreach item in items}#{item},{end for}が好きです。";

    [Fact]
    public void RandomAcceptsInclusiveBoundsAndOptionalCount()
    {
        Assert.Equal("8", Render("#{random(7, 7) + 1}"));
        Assert.Equal("8", Render("#{random(7, 7, 1) + 1}"));
        Assert.Equal("-2,-2,-2", Render("#{random(-2,-2,1+2)}"));
        Assert.Equal("", Render("#{random(1,6,0)}"));
        Assert.Equal(int.MaxValue, RandomNumbers.Next(int.MaxValue, int.MaxValue));
        Assert.Equal(int.MinValue, RandomNumbers.Next(int.MinValue, int.MinValue));
        var rolls = Render("#{random(-5,6,40)}").Split(',');
        Assert.Equal(40, rolls.Length);
        Assert.All(rolls, roll => Assert.InRange(int.Parse(roll), -5, 6));
    }

    [Fact]
    public void RandomLoopUsesVariablesAndKeepsExistingReferences()
    {
        var data = new Dictionary<string, object?> { ["random"] = 2, ["n"] = 3 };
        Assert.Equal("234", DynamicTextRenderer.Render(
            "{foreach x,i in random(random,2,n)}#{x+i}{end for}", data));
        Assert.Equal("5", Render("{foreach x in random(5,5)}#{x}{end for}"));
    }

    [Fact]
    public void RandomRejectsInvalidArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Render("#{random(2,1)}"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render("#{random(1,2,-1)}"));
        Assert.Throws<InvalidOperationException>(() => Render("#{random(1,2,1.5)}"));
        Assert.Throws<FormatException>(() => Render("#{random(1)}"));
    }

    private static string Render(string template, params string[] items) =>
        DynamicTextRenderer.Render(template, new Dictionary<string, object?> { ["items"] = items });

    [Fact]
    public void ExposesZeroBasedIndexInExpressions()
    {
        const string text = "{foreach item, index in items}{if index > 0},{end if}#{index}:#{item}{end for}";
        Assert.Equal("0:桃,1:リンゴ,2:イチゴ", Render(text, "桃", "リンゴ", "イチゴ"));
        Assert.Equal("", Render(text));
        Assert.Equal("1桃2梨", Render("{for each x ,i in items}#{i+1}#{x}{end for}", "桃", "梨"));
    }

    [Fact]
    public void RestoresShadowedIndexAfterEachLoop()
    {
        const string text = "{foreach x,i in items}{foreach y,i in items}#{i}{end for}:#{i},{end for}#{i}";
        var data = new Dictionary<string, object?> { ["items"] = new[] { "桃", "梨" }, ["i"] = 9 };
        Assert.Equal("01:0,01:1,9", DynamicTextRenderer.Render(text, data));
    }

    [Theory]
    [InlineData("x,x")]
    [InlineData("x,")]
    [InlineData("x,if")]
    [InlineData("x,i,j")]
    public void RejectsInvalidLoopVariables(string names) =>
        Assert.Throws<FormatException>(() => Render("{foreach " + names + " in items}{end for}", "桃"));

    [Fact]
    public void PreservesTrailingCommaOnEveryIteration()
    {
        Assert.Equal("私は桃,リンゴ,イチゴ,が好きです。", Render(Template, "桃", "リンゴ", "イチゴ"));
        Assert.Equal("私は桃,が好きです。", Render(Template, "桃"));
        Assert.Equal("私はが好きです。", Render(Template));
    }

    [Fact]
    public void PreservesCommasInValuesAndOutsideLoops()
    {
        Assert.Equal("桃,,梨,,,", Render("{foreach x in items}#{x},{end for},", "桃,", "梨,"));
        Assert.Equal("桃梨", Render("{foreach x in items}#{x}{end for}", "桃", "梨"));
    }

    [Fact]
    public void RestoresOuterVariableAfterNestedLoop()
    {
        Assert.Equal("桃梨桃,桃梨梨,", Render("{foreach x in items}{foreach x in items}#{x}{end for}#{x},{end for}", "桃", "梨"));
    }

    [Fact]
    public void SelectsFirstMatchingBranchInsideLoop()
    {
        const string text = "{foreach n in items}{if n < 0}負{else if n = 0}零{else if n <= 2}#{n*2}{else}大{end if},{end for}";
        var data = new Dictionary<string, object?> { ["items"] = new[] { -1, 0, 2, 3 } };
        Assert.Equal("負,零,4,大,", DynamicTextRenderer.Render(text, data));
    }

    [Theory]
    [InlineData("#{2 + 3 * 4}", "14")]
    [InlineData("#{-(2+3) * +4}", "-20")]
    [InlineData("#{12 / 3 / 2} #{10-2-3}", "2 5")]
    [InlineData("{if 1 / 2 = 0.5 and 0.1 + 0.2 = 0.3}OK{end if}", "OK")]
    [InlineData("{if false}#{missing}{end if}後", "後")]
    [InlineData("{if true}A{else if 1/0=1}B{else}C{end if}", "A")]
    [InlineData("{if false and missing or true or 1/0=0}OK{end if}", "OK")]
    [InlineData("{if not(false)and(1<>2)}{if 3 >= 2}内{end if}{end if}", "内")]
    [InlineData("{if null = nothing and 'a' != 'b' and 'b' > 'a'}OK{end if}", "OK")]
    [InlineData("{if #2024-02-29# < #2024-03-01T00:00#}OK{end if}", "OK")]
    [InlineData(@"#{'it''s'} #{'it\'s'}", "it's it's")]
    [InlineData("{foreach x in items}{if x = '桃'}#{x}{end if}{end for}", "桃")]
    public void EvaluatesExpressions(string template, string expected) =>
        Assert.Equal(expected, Render(template, "桃", "梨"));

    [Fact]
    public void CalculatesUsingVariables()
    {
        var data = new Dictionary<string, object?> { ["enabled"] = true, ["price"] = 120m, ["count"] = 3 };
        Assert.Equal("360円", DynamicTextRenderer.Render("{if enabled and count > 0}#{price * count}円{end if}", data));
    }

    [Fact]
    public void ReportsInvalidOperations()
    {
        Assert.Throws<DivideByZeroException>(() => Render("#{1 / (2-2)}"));
        Assert.Throws<InvalidOperationException>(() => Render("{if 1}x{end if}"));
        Assert.Throws<InvalidOperationException>(() => Render("#{'2' + 1}"));
        Assert.Throws<FormatException>(() => Render("#{#2025-02-29#}"));
    }

    [Fact]
    public void RejectsMissingMemberOnString()
    {
        Assert.Throws<KeyNotFoundException>(() => Render("{foreach item in items}#{item.id}{end for}", "桃"));
    }
}
