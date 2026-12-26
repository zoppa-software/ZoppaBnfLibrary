# ABNF parser

[日本語](README.md)

Use the `Abnf` namespace in [Bnf](../README.en.md) to match entire strings or byte sequences. `AbnfParser.Parse` converts a grammar into rules. Create an `AbnfByteParser` once and reuse it for different inputs.

## Read comma-separated identifiers

```csharp
using Abnf;

var rules = AbnfParser.Parse("""
    list = item *("," item)
    item = ALPHA *(ALPHA / DIGIT / "-")
    """);
var parser = new AbnfByteParser(rules);

foreach (var input in new[] { "red,blue-2", "red,2" })
{
    var match = parser.Parse("list", input, out int offset);
    if (match is null)
    {
        Console.WriteLine($"Mismatch at byte offset {offset}");
        continue;
    }

    foreach (var item in match[">item"])
    {
        Console.WriteLine($"{item.Value} ({item.Offset}, {item.Length})");
    }
}
```

```text
red (0, 3)
blue-2 (4, 6)
Mismatch at byte offset 4
```

An `item` must begin with a letter. Matching `red,2` stops at the digit after the comma. Spaces between grammar elements consume no input. To allow spaces after commas, use `list = item *("," *WSP item)`.

## Grammar reference

| Syntax | Meaning |
|---|---|
| `name = expr`, `name =/ expr` | Define a rule or add alternatives to an existing rule |
| `a b`, `a / b`, `(a / b) c` | Concatenation, alternation, grouping |
| `[a]`, `*a`, `1*a` | Optional, zero or more, one or more |
| `2a`, `2*4a` | Exactly two, two through four |
| `"GET"`, `%i"GET"`, `%s"GET"` | The first two ignore ASCII case. The last is case-sensitive. |
| `%x30-39`, `%d48`, `%b00110000` | Hexadecimal range, decimal value, binary value |
| `%x0D.0A` | Match CR followed by LF |
| `; comment` | Comment to the end of the line |

Rule names are case-insensitive. Built-in rules include `ALPHA`, `DIGIT`, `HEXDIG`, `SP`, `WSP`, `CRLF`, and `OCTET`. `ALPHA` matches ASCII letters. Evaluating a prose value `<...>` throws `NotSupportedException`.

## Binary data and UTF-8

```csharp
using Abnf;

var parser = new AbnfByteParser(AbnfParser.Parse("packet = %xFF payload\r\npayload = 2OCTET"));
byte[] bytes = { 0xFF, 0x00, 0x7F };
var match = parser.Parse("packet", bytes);
if (match != null)
{
    Console.WriteLine(Convert.ToHexString(match[">payload"][0].Raw.Span)); // 007F
}
```

The parser encodes strings as UTF-8. `Offset`, `Length`, and `furthestOffset` count bytes. Use `Raw` for binary data and `Value` for UTF-8 text. Keep the input byte array unchanged while using the parse tree.

Each numeric value can span up to eight bytes. Multibyte values use big-endian order. The upper bound determines the width of a range. For example, `%xFF` consumes one byte and `%x00.FF` consumes two.

## Command-line arguments

```csharp
using Abnf;

var grammar = """
    command = %s"--port" %x00 port
    port = 1*5DIGIT
    """;
var match = AbnfCommandParser.ParseOrThrow(grammar, "command", new[] { "--port", "8080" });
Console.WriteLine(match[">port"][0].Value); // 8080
```

A single NUL separates arguments. Embedded NULs are rejected. This example checks only the digit count, so validate the port range separately. To reuse a parser, call `ParseArguments` or `ParseArgumentsOrThrow`.

## Errors

- Catch `AbnfParseException` for syntax errors in the grammar.
- `Parse` returns `null` unless the entire input matches. The `out` parameter reports the furthest offset reached, which can be the end of the input if another element is required.
- `ParseOrThrow` for bytes and `ParseArgumentsOrThrow` for arguments throw `System.Data.DataException` on mismatch.

See [Queries](../README.en.md#queries) to filter matches.
