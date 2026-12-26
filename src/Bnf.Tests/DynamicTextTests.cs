using Ebnf;
using Xunit;

namespace Bnf.Tests;

public class DynamicTextTests
{
    private static readonly EbnfByteParser Parser = DynamicTextParser.Create();

    [Theory]
    [InlineData("")]
    [InlineData("SELECT 日本語🐈")]
    [InlineData("{}")]
    [InlineData("{if x}{else if y}{else}{end if}")]
    [InlineData("{foreach item in items}#{item}{end for}")]
    [InlineData("{for each\tx in\nxs}{if x}AND !{x}{end if}{end for}")]
    [InlineData("#{trim}")]
    [InlineData("#{not(x)}#{x and(y)}#{(x)or(y)}")]
    [InlineData("{if not(a.b)and(c or(d))}#{a.b.c}{end if}")]
    [InlineData("#{notable}#{order}#{candy}#{trueand}#{xory}")]
    [InlineData("${ -(a + b) * 2.5 >= 0 and not (abc = null) }")]
    [InlineData("#{trueValue}#{false}#{nothing}#{_id1}")]
    [InlineData(@"#{'it''s'}#{'it\'s'}#{'🐈'}")]
    [InlineData("#{#2026-12-21#}#{#2026-12-21T12:34:56#}")]
    public void MatchesCompleteTemplates(string text) =>
        Assert.NotNull(Parser.Parse("template", text));

    [Theory]
    [InlineData("{else}")]
    [InlineData("{trim AND}{end trim}")]
    [InlineData("{foreach item.id in items}{end for}")]
    [InlineData("#{item.}")]
    [InlineData("#{item..id}")]
    [InlineData("#{item.true}")]
    [InlineData("#{xand(y)}")]
    [InlineData("#{trueor(y)}")]
    [InlineData("#{1and(x)}")]
    [InlineData("#{'x'and(y)}")]
    [InlineData("#{(x)andy}")]
    [InlineData("{if x}")]
    [InlineData("{if x}{end for}")]
    [InlineData("{foreach xinx}{end for}")]
    [InlineData("{foreach true in items}{end for}")]
    [InlineData("#{123.}")]
    [InlineData("${x + }")]
    [InlineData("SQL #{x")]
    [InlineData("#{#bad#}")]
    [InlineData("#{and}")]
    public void RejectsMalformedTemplates(string text) =>
        Assert.Null(Parser.Parse("template", text));

    [Fact]
    public void KeepsLoopVariableAndPropertyPathsSeparate()
    {
        var tree = Parser.Parse("template", "{foreach item in data.items}#{item.owner.id}{end for}");
        Assert.NotNull(tree);
        Assert.Equal("item", Assert.Single(tree["for-block>identifier"]).Value);
        Assert.Equal("data.items", Assert.Single(tree["for-block>reference"]).Value);
        var path = Assert.Single(tree["replacement>expression"]["reference"]);
        Assert.Equal(new[] { "item", "owner", "id" }, path[">identifier"].Select(node => node.Value));
    }

    [Fact]
    public void SeparatesAdjacentTagsFromEscapedText()
    {
        var result = Parser.Parse("template", @"SQL \{if x}\#{x}\!{x}\${x}#{a}!{b}${c}");
        Assert.NotNull(result);
        Assert.Equal(3, result["replacement"].Count);
        Assert.Equal(@"SQL \{if x}\#{x}\!{x}\${x}", Assert.Single(result["chunk"]).Value);
    }

    [Fact]
    public void GroupsOperatorsByPrecedence()
    {
        var result = Parser.Parse("template", "#{a or b and not c = 1 + 2 * 3}");
        Assert.NotNull(result);
        Assert.Equal("b and not c = 1 + 2 * 3", result["and-expr"][1].Value);
        Assert.Equal("c = 1 + 2 * 3", result["comparison"][2].Value);
        Assert.Contains(result["product"], match => match.Value == "2 * 3");
    }
}
