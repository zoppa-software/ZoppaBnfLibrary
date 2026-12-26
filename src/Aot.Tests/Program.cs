using System.Runtime.CompilerServices;

internal static partial class Program
{
    private static int passed;
    private static int failed;

    private static int Main()
    {
        if (RuntimeFeature.IsDynamicCodeSupported)
            throw new InvalidOperationException("Native AOT で発行して実行してください。");

        RunCases();
        Console.WriteLine($"合格 {passed} 件、失敗 {failed} 件");
        return passed > 0 && failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try {
            test();
            passed++;
        }
        catch (Exception error) {
            Console.Error.WriteLine($"{name}: {error}");
            failed++;
        }
    }

    private static void RunFixtures()
    {
        int count = 0;
        foreach (var row in TomlAbnf.Tests.TomlAbnfGrammarTests.OfficialValidTomlFiles()) {
            Run($"TOML {row[0]}", () => new TomlAbnf.Tests.TomlAbnfGrammarTests()
                .OfficialToml10ValidFixture_MatchesEntireInput((string)row[0], (string)row[1]));
            count++;
        }
        if (count == 0)
            throw new InvalidOperationException("TOML のテストデータがありません。");
    }
}
