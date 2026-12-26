# Bnf

[日本語](README.md)

Bnf provides ABNF, EBNF, and TOML support for .NET Standard 2.0 and .NET 10, with AOT compatibility checks on .NET 10. Reference the Bnf project to build `Bnf.dll`.

## Guides

- [ABNF](ABNF/README.en.md) defines grammars for bytes and command-line arguments.
- [EBNF](EBNF/README.en.md) covers strings, repetition, reserved words, and special sequences.
- [TOML](Toml/README.en.md) shows how to load configuration files, search keys, and read typed values.

From the repository root, add a reference to your application. Replace `MyApp` with your project name.

```powershell
dotnet add MyApp reference src/BNF/Bnf.csproj
```

Run the C# examples individually in a .NET 10 console project with implicit usings enabled. Exception messages use English for English UI cultures such as `en-US` and Japanese otherwise. Formatting follows `CultureInfo.CurrentCulture`.

| Namespace | Main types | Purpose |
|---|---|---|
| `Bnf` | `BnfRule`, `BnfExpression`, `BnfByteParser`, `BnfByteMatch`, `BnfByteMatchList`, `BnfParseException` | Rules, expressions, matching, queries, and error locations |
| `Abnf` | `AbnfParser`, `AbnfByteParser`, `AbnfCommandParser` | ABNF parsing and built-in rules |
| `Ebnf` | `EbnfParser`, `EbnfByteParser`, `EbnfCommandParser`, `EbnfSyntaxMode` | EBNF parsing and special sequences |
| `Toml` | `TomlParser`, `TomlDocument`, `TomlNode` | TOML parsing and tree queries |

## Source layout

| Directory | Responsibilities |
|---|---|
| `ABNF`, `EBNF` | Grammar parsers, dialect-specific expressions, byte and command-line matching |
| `Expressions`, `Parsing` | Shared rules, expressions, and grammar exceptions |
| `Matching` | Command-line matching, with byte matching in `ByteParser` and results in `Results` |
| `Query` | Shared query logic for BNF rule names and TOML keys |
| `Toml` | Input and errors in `Parsing`, document construction and key lookup in `Document`, values in `Nodes`, search interfaces and extensions in `Query` |

## Shared ABNF and EBNF features

```csharp
using Abnf;
using Bnf;
using Ebnf;

BnfByteParser abnf = new AbnfByteParser(AbnfParser.Parse("root = item\r\nitem = \"abc\"\r\n"));
BnfByteParser ebnf = new EbnfByteParser(EbnfParser.Parse("root = item; item = 'abc';"));

foreach (var parser in new[] { abnf, ebnf })
{
    BnfByteMatch? result = parser.Parse("root", "abc");
    Console.WriteLine(result?.ToTreeString());
}
```

ABNF rule names are case-insensitive. EBNF rule names are case-sensitive. Catch `BnfParseException` for both grammars or handle `AbnfParseException` and `EbnfParseException` separately.

### Migrating from earlier libraries

Replace the old project references with Bnf. Add `using Bnf;` wherever you name shared types explicitly. Replace `AbnfRule` with `BnfRule` and `AbnfByteMatch` with `BnfByteMatch`, for example. Grammar-specific parser names remain unchanged. Rebuild applications that referenced the old assemblies.

## Queries

The `BnfByteMatch` indexer searches descendant rule names. On TOML documents, nodes, and results implementing `ITomlSearch`, the string indexer and `FindByKey` search descendant keys. Both searches exclude the starting node, visit parents before children in depth-first order, and return an empty list for no matches.

| Query | Matches |
|---|---|
| `item` | All matching names at any depth |
| `>item` | Immediate children only |
| `item>name` | Direct `name` children of each `item` |
| `^item`, `$item`, `*item` | Prefix, suffix, and substring matches |
| `item:1..3` | The second and third matches across this step |
| `item:..1>name` | Direct `name` children of the first `item` |
| Empty string | All descendants, restricted to keyed nodes in TOML |

Ranges start at zero and exclude the end. Either bound may be omitted. Invalid syntax or an evaluated range with reversed bounds throws `FormatException`. Each grammar caches parsed queries and evaluates results on every call.

## Tests

Run either suite from the repository root.

```powershell
dotnet test src/Bnf.Tests
dotnet test src/TomlAbnf.Tests
```
