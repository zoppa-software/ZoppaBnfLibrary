#requires -Version 7
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"

# xUnit の実行時探索を使わず、Roslyn で各ケースへの直接呼び出しを生成する。
$cases = foreach ($suite in 'Bnf.Tests','TomlAbnf.Tests') {
    foreach ($file in Get-ChildItem "$PSScriptRoot/../$suite/*.cs") {
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($file.FullName)).GetRoot()
        foreach ($method in $root.DescendantNodes()) {
            if ($method -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
            $attributes = @($method.AttributeLists | ForEach-Object { $_.Attributes })
            $names = @($attributes | ForEach-Object { $_.Name.ToString() })
            if ('Fact' -notin $names -and 'Theory' -notin $names) { continue }

            $class = $method.Parent.Identifier.ValueText
            $name = $method.Identifier.ValueText
            $id = "$class.$name"
            if ($method.ReturnType.ToString() -ne 'void' -or $method.Modifiers.Text -contains 'async') {
                throw "同期 void テストのみ対応しています: $id"
            }
            if ('MemberData' -in $names -and $id -eq 'TomlAbnfGrammarTests.OfficialToml10ValidFixture_MatchesEntireInput') {
                'RunFixtures();'
                continue
            }
            $rows = @($attributes | Where-Object { $_.Name.ToString() -eq 'InlineData' })
            if ('Fact' -in $names) {
                'Run("{0}", () => new {1}().{2}());' -f $id,$class,$name
            } elseif ($rows.Count -gt 0 -and $names.Count -eq $rows.Count + 1) {
                for ($i = 0; $i -lt $rows.Count; $i++) {
                    'Run("{0}[{1}]", () => new {2}().{3}{4});' -f $id,$i,$class,$name,$rows[$i].ArgumentList
                }
            } else {
                throw "未対応のテストデータです: $id"
            }
        }
    }
}

New-Item -ItemType Directory -Force "$PSScriptRoot/obj" | Out-Null
@"
using Bnf.Tests;
using TomlAbnf.Tests;
using Toml;

internal static partial class Program
{
    private static void RunCases()
    {
        $($cases -join [Environment]::NewLine)
    }
}
"@ | Set-Content "$PSScriptRoot/obj/Cases.g.cs"

$output = "$PSScriptRoot/bin/native"
dotnet publish "$PSScriptRoot/Aot.Tests.csproj" -c Release -r win-x64 -o $output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& "$output/Aot.Tests.exe"
exit $LASTEXITCODE
