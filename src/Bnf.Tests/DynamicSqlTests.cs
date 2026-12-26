using Ebnf;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Bnf.Tests;

public class DynamicSqlTests
{
    [Theory]
    [InlineData("#{name}")]
    [InlineData("${name}")]
    public void KeepsInputSeparateFromSql(string tag)
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        const string input = "O'Brien' OR 1=1 --";
        var data = new Dictionary<string, object?> { ["name"] = input, ["column"] = "name" };
        using var command = DynamicTextRenderer.RenderSql(db,
            "SELECT !{column} FROM (SELECT '桃' AS name) WHERE name = " + tag, data);

        Assert.Equal("SELECT name FROM (SELECT '桃' AS name) WHERE name = @p0", command.CommandText);
        Assert.Single(command.Parameters);
        Assert.Equal(input, command.Parameters["@p0"].Value);
        Assert.Null(command.ExecuteScalar());

        command.Parameters["@p0"].Value = "桃";
        Assert.Equal("桃", command.ExecuteScalar());
    }

    [Fact]
    public void BindsOnlyEvaluatedValuesInOrder()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var data = new Dictionary<string, object?> { ["items"] = new[] { "桃", "O'Brien" }, ["n"] = 2 };
        using var command = DynamicTextRenderer.RenderSql(db,
            "SELECT {if false}#{missing}{else}${n + 1}{end if},#{null}" +
            "{foreach item, i in items},#{item}{end for}", data);

        Assert.Equal("SELECT @p0,@p1,@p2,@p3", command.CommandText);
        Assert.Equal(3m, command.Parameters[0].Value);
        Assert.Same(DBNull.Value, command.Parameters[1].Value);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.True(reader.IsDBNull(1));
        Assert.Equal("桃", reader.GetString(2));
        Assert.Equal("O'Brien", reader.GetString(3));
    }

    [Fact]
    public void LeavesRawFragmentsUnchangedAndPlainTextCompatible()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        var data = new Dictionary<string, object?> { ["fragment"] = "42 AS answer" };
        using var command = DynamicTextRenderer.RenderSql(db, "SELECT !{fragment}", data);
        Assert.Equal("SELECT 42 AS answer", command.CommandText);
        Assert.Empty(command.Parameters);
        Assert.Equal(System.Data.ConnectionState.Closed, db.State);
        Assert.Equal("42 AS answer", DynamicTextRenderer.Render("#{fragment}", data));
    }
}
