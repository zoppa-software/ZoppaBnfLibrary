# EBNF parser

[日本語](README.md)

The [Bnf](../README.en.md) EBNF parser targets .NET Standard 2.0. Parse a grammar once and reuse the matcher across inputs. Write whitespace explicitly in your rules wherever the input requires it.

## Match strings

```csharp
using Ebnf;

var rules = EbnfParser.Parse("""
    (* One or more comma-separated items *)
    list = item, { ",", item };
    item = "a" | "猫";
    """);
var parser = new EbnfByteParser(rules);
var result = parser.Parse("list", "a,猫", out var furthestOffset);
if (result is not null)
{
    Console.WriteLine(result.ToTreeString());
    Console.WriteLine(result[">item"][1].Value);
}
```

```text
list [0, 5) a,猫
  item [0, 1) a
  item [2, 5) 猫
猫
```

Pass a string or `ReadOnlyMemory<byte>`. Strings use UTF-8, and positions and lengths count bytes. A partial match returns `null`. `furthestOffset` reports the largest matched prefix in bytes. Even a prefix covering the full input can fail if another element is required.

Use [Queries](../README.en.md#queries) to find rules. In this example, `result[">item:1.."]` returns direct `item` children starting with the second. `result["Item"]` is empty because case matters.

## Extended syntax (default)

| Operation | Example | Meaning |
|---|---|---|
| Definition | `name = "A";` | Also accepts `::=` and a terminating period |
| Literal | `"abc"`, `'猫'`, `''` | Case-sensitive. Empty strings match zero bytes. |
| Quote | `'it''s'` | Double the delimiter to escape it |
| Choice | `a \| b` | Match either expression |
| Concatenation | `a, b`, `a b` | Match in order. Binds more tightly than choice. |
| Group | `(a, b)` | Treat the contents as one expression |
| Option | `[a]`, `a?` | Zero or one |
| Repetition | `{a}`, `a*`, `a+` | Zero or more for the first two, one or more for the last |
| Count | `3 * a` | Exactly three |
| Exception | `a - b` | Match `a` unless `b` matches the same span |
| Special sequence | `? digit ?` | Invoke a named matcher |
| Comment | `(* comment *)` | Supports nesting |

Start rule names with an ASCII letter or underscore. Subsequent characters may also include digits and hyphens. References and queries are case-sensitive. Forward references and both left and right recursion are supported. ABNF built-ins are not added automatically.

## Exceptions and special sequences

```csharp
using Ebnf;

var rules = EbnfParser.Parse("""
    identifier = name - reserved;
    name = letter, { letter | digit };
    letter = ? letter ?;
    digit = ? digit ?;
    reserved = "if" | "else" | "while";
    """, EbnfSyntaxMode.Iso);
var parser = new EbnfByteParser(rules);
parser.RegisterSpecialSequence("letter", char.IsLetter);
parser.RegisterSpecialSequence("digit", char.IsDigit);

var reserved = parser.Parse("identifier", "if");   // null
var longer = parser.Parse("identifier", "if2");   // Match
var unicode = parser.Parse("identifier", "猫3");  // Match
```

### Exception operator

`-` binds after counted repetition and before concatenation or choice. Group exclusions with parentheses, as in `name - ("if" | "else")`. Only candidates with identical start and end positions on both sides are excluded. Longer identifiers starting with a keyword still match. Only the left side contributes child rules to the tree.

The right side supports forward references and repetition but must expand without recursion. Direct or indirect recursion there fails during grammar parsing. The left side may recurse.

### Special sequences

Names are trimmed and case-sensitive. Register each matcher on the parser before matching. There are no built-ins. An unregistered sequence throws `InvalidOperationException` when evaluated. Registering a name again replaces its matcher. The parser reuses candidates, so keep registrations stable during matching and return consistent results for identical input.

`RegisterSpecialSequence` tests the first UTF-8 character if it fits in one C# `char`. Use `RegisterSpecialSequenceMatcher` for supplementary characters or multiple characters.

```csharp
using Ebnf;

var parser = new EbnfByteParser(EbnfParser.Parse("root = ? cat ?;"));
parser.RegisterSpecialSequenceMatcher("cat", input =>
    input.Span.StartsWith("🐈"u8) ? 4 : -1);
var result = parser.Parse("root", "🐈");
```

The matcher receives the remaining bytes. Return -1 for failure, 0 for an empty match, or the number of bytes consumed. Values below -1 or above the input length are invalid. Matchers supporting empty matches may also run at the end of the input.

### Choose a mode

| Feature | `Extended` (default) | `Iso` |
|---|---|---|
| Definition | `=` or `::=` | `=` |
| Concatenation | Comma or adjacency | Comma required |
| Choice | Vertical bar | Vertical bar, `/`, `!` |
| Option and repetition | Brackets, braces, postfix `?`, `*`, `+` | `[ ]`, `{ }`, prefix counts |
| Rule names | Letters, digits, hyphens, underscores | Alphanumeric, starting with an ASCII letter |
| Empty expression | Explicit `''` | Empty factors allowed. `{a} -` excludes the empty string. |

Both modes support special sequences and exceptions. In Extended mode a trailing `?` marks an optional element. Insert a comma before a special sequence, as in `"x", ? digit ?`. Use spaces in `a - b` because `a-b` is a single rule name.

## Grammar errors and limits

For syntax errors, duplicate definitions, and undefined references, inspect `EbnfParseException.Line` and `Column`. Both start at one. Parentheses can nest up to 256 levels.

Iso mode implements a subset of ISO EBNF. It excludes names containing spaces and alternative bracket forms. Backslash escapes are not interpreted.

EBNF shares expression and match types with ABNF. `EbnfParser.Parse` returns `IReadOnlyList<BnfRule>`. Non-ASCII literals use `BnfNumeric` for their UTF-8 bytes. Match with `EbnfByteParser` to preserve EBNF rule-name semantics.

## Match command-line arguments

```csharp
using Ebnf;

const string grammar = "command = '--name', '\0', name; name = '猫';";
var command = EbnfCommandParser.ParseOrThrow(grammar, "command", new[] { "--name", "猫" });
```

For Iso mode or custom special sequences, pass the rule name and arguments to `ParseArguments` or `ParseArgumentsOrThrow` on your configured parser.

NUL separates arguments. The C# literal converts `\0` to NUL. If an argument contains NUL or matching fails, `Parse` returns `null` and `ParseOrThrow` throws `DataException` with the stopping position.

## Random integers

`#{random(1, 6)}` draws one integer from 1 through 6 inclusive. An explicit count of 1 also returns a number. `#{random(-2, 2, 3)}` produces three comma-separated values, allowing duplicates. A count of zero produces empty text. Arguments must be signed 32-bit integers. Reversed bounds and negative counts are invalid.

Use `{foreach x in random(1, 6, 3)}[#{x}]{end for}` to format each value separately. In SQL templates, use a loop for separate parameters.

In C#, `Ebnf.RandomNumbers.Next(1, 6)` returns one integer. `Ebnf.RandomNumbers.Next(1, 6, 3)` draws three integers on each enumeration. Use `ToArray()` to keep the results.

## Dynamic SQL templates

`DynamicTextParser.Create()` loads the Extended grammar and registers its special sequences. Use `template` as the start rule. A full match returns a tree. A mismatch returns `null`. The parser does not evaluate expressions or generate SQL.

```csharp
using Ebnf;

var parser = DynamicTextParser.Create();
var tree = parser.Parse("template", "SELECT * FROM t{if enabled} WHERE id = #{id}{end if}");
Console.WriteLine(tree?["replacement"].Count); // 1
```

- Use `#{x}`, `!{x}`, or `${x}` for replacements. Nest `{if ...}` and `{foreach x in xs}` (also `{for each x in xs}`) blocks. Close them with `{end if}` and `{end for}` respectively.
- Expressions and loop sources accept dotted references, as in `{foreach item in data.items}#{item.owner.id}{end for}`. The loop variable must be a single identifier.
- Logical operators can touch parentheses. Both `not(x)` and `(a)and(b)` are valid. The parser rejects `aand(b)` because it keeps identifiers intact.
- In plain text, escape openers and backslashes with `\{`, `\#{`, `\!{`, `\${`, and `\\`. The tree retains the original spelling. Tags are recognized even inside SQL quotes and comments.
- Start identifiers with an ASCII letter or underscore. Subsequent characters may include digits. Lowercase reserved words cannot be identifiers. Logical precedence from highest to lowest is `not`, `and`, `or`. Separate words with spaces, tabs, or line breaks.
- Enclose strings in single quotes and escape quotes with `''` or `\'`. Dates use `#2026-12-21#` or `#2026-12-21T12:34:56#`. A space may replace T and seconds are optional. The renderer validates dates and times during evaluation.

### Render SQL

Use `DynamicTextRenderer.RenderSql` for SQL. This example assumes an open `connection` that supports named parameters such as `@p0`.

```csharp
var data = new Dictionary<string, object?>
{
    ["name"] = "O'Brien", ["minAge"] = 20, ["order"] = "id DESC"
};
using var command = Ebnf.DynamicTextRenderer.RenderSql(connection,
    "SELECT id FROM users WHERE name = #{name} AND age >= ${minAge} ORDER BY !{order}", data);
// SELECT id FROM users WHERE name = @p0 AND age >= @p1 ORDER BY id DESC
using var reader = command.ExecuteReader();
```

- Place `#{expr}` and `${expr}` in value positions without quotes. Each evaluated tag gets its own parameter in output order, including inside loops. Null becomes `DBNull.Value`. Reserve names such as `@p0` and `@p1` for generated parameters.
- **`!{expr}` inserts raw SQL.** Use only trusted templates and application-defined fragments. Map user choices such as sort order to a fixed set of allowed fragments.
- The caller manages the connection. Execute the returned `DbCommand` with its parameters intact. Never use the plain-text `Render` method below for SQL.

### Render text

```csharp
using Ebnf;

var data = new Dictionary<string, object?> { ["items"] = new[] { "peaches", "apples", "berries" } };
var text = DynamicTextRenderer.Render("I like {foreach item in items}#{item},{end for}.", data);
Console.WriteLine(text); // I like peaches,apples,berries,.
```

A trailing comma in the loop body appears after every item, including the last. Empty collections produce no loop output. Commas in values are preserved. All three replacement forms insert plain text without SQL parameterization. The renderer supports dictionary keys and nested loops.

### Loop index

In `{foreach item, index in items}`, the optional second variable starts at zero and increases by one per item. Choose a name distinct from the item variable. Nested loops start their own counters at zero and restore outer bindings on exit.

`{foreach item, index in items}{if index > 0},{end if}#{item}{end for}` renders the array above as `peaches,apples,berries`. Use `#{index + 1}` for one-based numbering.

### Conditions and expressions

```csharp
using Ebnf;

var data = new Dictionary<string, object?> { ["price"] = 120m, ["count"] = 3 };
var template = "{if count > 0}#{price * count}{else if count = 0}0{else}Invalid{end if}";
Console.WriteLine(DynamicTextRenderer.Render(template, data)); // 360
```

- Conditions require Boolean values. Only the first matching branch runs. If none match and there is no `else`, nothing is emitted. Both `and` and `or` short-circuit.
- Arithmetic uses `decimal` and supports parentheses and unary signs. Multiplication and division precede addition and subtraction. Equal-precedence operations run left to right. Output uses the current culture.
- Use `=`, `!=`, or `<>` for equality and inequality. Use `<`, `<=`, `>`, or `>=` to compare two numbers, two strings (ordinal order), or two dates. Both `null` and `nothing` represent null.
- Names resolve from the innermost loop outward, then from the caller's dictionary. Missing names throw `KeyNotFoundException`, invalid operand or condition types throw `InvalidOperationException`, division by zero throws `DivideByZeroException`, and invalid dates throw `FormatException`.
