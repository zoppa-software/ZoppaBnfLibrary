# Read and query TOML

[日本語](README.md)

Use the `Toml` namespace in [Bnf](../README.en.md). `TomlParser.Default` and `TomlParser.Create()` return the same shared parser with the embedded TOML grammar.

## Read configuration values

```csharp
using Toml;

var parser = TomlParser.Default;
var document = parser.ParseDocument("""
    server.host = "localhost"
    server.port = 8080
    [server.tls]
    enabled = true

    [[products]]
    name = "Pencil"

    [[products]]
    name = "Notebook"
    """);

long port = document[">server>port"].GetSingleValue<long>();
Console.WriteLine(port); // 8080

if (document[">server>tls>enabled"].TryGetSingleValue<bool>(out var enabled))
{
    Console.WriteLine(enabled); // True
}

foreach (var name in document["products>name"].EnumerateValues<string>())
{
    Console.WriteLine(name); // Pencil, then Notebook
}
```

`document.Values` is a read-only dictionary of top-level keys and nodes. Dotted keys create nested tables. Each `[[products]]` appends a table to the array. Child headers belong to the most recent element.

| Type | Access |
|---|---|
| `TomlTable` | Read a direct child with `table.Values["port"]`. Use `table.TryGetValue` for optional keys. Supports `Count`, `Keys`, `ContainsKey`, and `foreach`. |
| `TomlArray` | Use `array[0]` for the first element, `Count` for the size, and `foreach` to iterate. `Items` exposes all elements. `IsTableArray` identifies arrays of tables. |
| `TomlScalar` | `Kind` identifies the type, `Raw` retains the source including quotes, and `Value` holds the converted value. |
| `TomlNode` | Base type for all nodes. `Key` is the name in the parent table or `null` for the root and array elements. |

`Value` maps strings, booleans, integers, and floats to `string`, `bool`, `long`, and `double` respectively. Dates and times retain their original strings to preserve precision and offsets. Check `Kind` for `OffsetDateTime`, `LocalDateTime`, `LocalDate`, or `LocalTime`.

## Read typed values

Read a single value directly from a document, node, or result list. This example uses the configuration above.

```csharp
long portNumber = document.Get<long>(">server>port");
long retries = document.GetOrDefault(">server>retries", 3L);
if (document.TryGet<bool>(">server>tls>enabled", out var tlsEnabled))
{
    Console.WriteLine(tlsEnabled);
}
```

`Get<T>` throws `InvalidOperationException` for zero or multiple matches and `InvalidCastException` for a type mismatch. `TryGet<T>` returns `false` in those cases. `GetOrDefault<T>` uses the default only for zero matches. All propagate `FormatException` for invalid queries.

Choose a method based on the expected number of results. Specify the corresponding .NET type. For example, `8080` is a `long` and does not implicitly convert to `int`.

| Goal | Method | Failure or empty result |
|---|---|---|
| Exactly one result | `GetSingleValue<T>()` | `InvalidOperationException` for zero or multiple matches, `InvalidCastException` for a type mismatch |
| One result of the expected type | `TryGetSingleValue<T>(out var value)` | `false` for any count or type mismatch |
| All values as an array | `GetValues<T>()` | Empty array for no matches, `InvalidCastException` for a type mismatch |
| Iterate in order | `EnumerateValues<T>()` | No items for no matches, `InvalidCastException` when visiting a mismatched element |
| An existing node | `GetValue<T>()`, `TryGetValue<T>(out var value)` | `InvalidCastException` or `false`, respectively |

Use `GetValue<T>()` or `TryGetValue<T>()` on a single `TomlNode`. A result list exposes `Value` as `object[]` even for one match. Use `GetSingleValue<T>()` or `TryGetSingleValue<T>()` for one value and `GetValues<T>()` for all. This example reads the same port by query and direct lookup.

```csharp
ITomlNodeList ports = document[">server>port"];
long fromSearch = ports.GetSingleValue<long>();
var server = (TomlTable)document.Values["server"];
long fromNode = server.Values["port"].GetValue<long>();
```

## Files and streams

Pass a file path as a command-line argument or omit it to read an in-memory configuration.

```csharp
using Toml;

var parser = TomlParser.Default;
TomlDocument? document;
bool parsed = args.Length > 0
    ? parser.TryParseFile(args[0], out document)
    : parser.TryParseDocument("title = 'Sample'", out document);

if (parsed && document is not null)
{
    foreach (var key in document.Values.Keys)
    {
        Console.WriteLine(key);
    }
}
else
{
    Console.Error.WriteLine("Check the TOML input.");
}
```

- `ParseFile` opens and closes the file.
- `ParseDocument(Stream)` reads from the current position and leaves the stream open. Seeking is unnecessary. Memory use depends on the result tree and current statement, including multiline strings and arrays.
- `ParseDocument(string)` accepts TOML text. You can also supply UTF-8 `ReadOnlyMemory<byte>`.

`TryParseDocument(source, out var result)` accepts strings, UTF-8 bytes, and streams. Use `TryParseFile(path, out var result)` for files. Syntax errors, conflicting keys, and numeric overflow return `false` with a `null` result. I/O and argument exceptions propagate.

All input forms validate syntax, values, and keys in statement order and report the first failing statement. Multiline strings and arrays each belong to a single statement.

### Locate parse errors

Every form of `TryParseDocument` and `TryParseFile` has an overload returning a `TomlParseError` on failure. On success, `error` is `null`.

```csharp
using Toml;

if (!TomlParser.Default.TryParseDocument("a=1\na=2", out _, out var error))
{
    Console.WriteLine($"{error.Kind} at line {error.Line}, column {error.Column}");
    Console.WriteLine(error.Message);
    // DuplicateKey at line 2, column 1
}
```

`ByteOffset` counts UTF-8 bytes from zero at the start of reading. `Line` and `Column` start at one. Columns count Unicode scalar values. Syntax errors point to the furthest match, encoding errors to the invalid character, and key or value errors to the token start.

| Kind | Meaning |
|---|---|
| `Syntax` | Input does not match the grammar |
| `InvalidEncoding` | Invalid UTF-8 or unpaired surrogate |
| `DuplicateKey` | Conflicting key or table definitions |
| `InvalidDateTime` | Date, time, or offset out of range |
| `NumericOverflow` | Integer or floating-point overflow |
| `InvalidEscape` | Undecodable Unicode escape |

## Search for keys

`TomlDocument.IsValidQuery(query)` checks every step without loading a document. For example, `missing>x:3..1` returns `false` because the range is reversed. Ordinary queries evaluate ranges and escapes only in steps they reach. Empty strings are valid and `null` is invalid.

Documents, nodes, and results implement `ITomlSearch`. The string indexer and `FindByKey(query)` return `ITomlNodeList`. Only outer ASCII spaces are trimmed. Full-width spaces remain part of the key. Searches are case-sensitive and visit tables in array order. No matches produce an empty list.

A list's `Key` is always `null`. Use `results[i].Key` for individual keys.

Chaining `document["products"]["name"]` searches descendants of each result. Before applying ranges, the search keeps only the first occurrence of each node. Distinct nodes with equal values remain separate.

`products>name` searches direct children of products. `document["products"]["name"]` searches all levels below products. Ranges start at zero and exclude the end.

| Query | Matches |
|---|---|
| `name` | Any `name` at any depth |
| `>server>port` | `port` directly under the top-level `server` |
| `products>name:..1` | First matching `name` under products |
| `^host`, `$port`, `*tls` | Prefix, suffix, substring |
| `'a.b'`, `"a>b"` | A single key containing punctuation |
| Empty string | All keyed descendants excluding the starting node |

`table["name"]` searches descendants. Use `table.Values["name"]` for a direct child. Missing keys throw `KeyNotFoundException`. The `IReadOnlyDictionary<string, TomlNode>` indexer also uses direct keys. Invalid surrogates in queries throw `FormatException`. See [Queries](../README.en.md#queries).

## API migration

| Previous usage | Current usage |
|---|---|
| `using Tom;` | `using Toml;` |
| `document.Root["server"]` | `document.Values["server"]` |
| `table["port"]` for a direct child | `table.Values["port"]` |
| `document["title"].Value` for one string | `document["title"].GetSingleValue<string>()` |

## Syntax checks and errors

DEL (U+007F) in a comment is a syntax error.

```csharp
using Toml;

var parser = TomlParser.Default;
var match = parser.Parse("port = 80\nport = 443", out int offset);
if (match is null)
{
    Console.WriteLine($"Syntax error at byte offset {offset}");
}
else
{
    try
    {
        var document = TomlDocument.FromMatch(match);
        Console.WriteLine(document.Values.Count);
    }
    catch (FormatException ex)
    {
        Console.WriteLine(ex.Message); // Duplicate port
    }
}
```

`Parse` returns a parse tree or `null` for a mismatch. The byte overloads of `Parse` and `ParseOrThrow` copy input so you can reuse the buffer. `TomlDocument.FromMatch` accepts root trees from `TomlParser` and trees reported by `TryParseStatements`. Trees from other parsers cause `ArgumentException`.

`ParseDocument` and `ParseFile` throw `FormatException` for syntax errors and conflicting keys. Invalid surrogates count as syntax errors. Integers outside the `long` range and ordinary floats that convert to infinity throw `OverflowException`. Explicit `inf`, `+inf`, and `-inf` are valid. Document construction checks leap years, month lengths, time components, and offsets. Second 60 is a possible leap second. With an offset it must fall at 23:59 UTC. Historical leap seconds are not checked.

Use `TryParseStatements` to check syntax one statement at a time. The callback receives each tree and its byte offset from the start of reading. A later failure does not undo earlier callbacks.

```csharp
using Toml;

using var input = new MemoryStream("x=1\ny=2"u8.ToArray());
bool ok = TomlParser.Default.TryParseStatements(input, (match, start) =>
{
    Console.WriteLine($"{match["keyval"].Count} entries starting at byte {start}");
}, out long offset);
Console.WriteLine($"Success={ok}, offset={offset}"); // Success=True, offset=7
```
