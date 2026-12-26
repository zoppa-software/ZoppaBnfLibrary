# EBNF パーサー

[English](README.en.md)

[Bnf ライブラリ](../README.md) の EBNF パーサーは .NET Standard 2.0 で動作します。文法を一度解析し、同じ照合器を複数の入力に使えます。入力の空白も照合対象になるため、必要な空白は規則に記述します。

## 文字列を照合する

```csharp
using Ebnf;

var rules = EbnfParser.Parse("""
    (* コンマ区切りで一つ以上の項目を受け取る *)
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

入力には文字列または `ReadOnlyMemory<byte>` を渡せます。文字列は UTF-8 で照合し、位置と長さはバイト単位です。入力全体に一致しない場合は null を返します。`furthestOffset` は先頭から一致した最大バイト数です。後続要素が不足すると、入力末尾まで一致していても失敗します。

結果から規則名を検索するには [共通の検索式](../README.md#検索式) を使います。上の例で `result[">item:1.."]` は直下の 2 件目以降を返します。`result["Item"]` は大文字と小文字が違うため空になります。

## 既定の拡張モードで使える記法

| 操作 | 例 | 意味 |
|---|---|---|
| 定義 | `name = "A";` | 定義には `::=`、終端にはピリオドも使用可能 |
| 文字列 | `"abc"`、`'猫'`、`''` | 大文字・小文字を区別。空文字列は 0 バイトに一致 |
| 引用符 | `'it''s'` | 同じ引用符を重ねて 1 文字を表す |
| 選択 | `a \| b` | いずれかに一致 |
| 連結 | `a, b`、`a b` | 記述順に照合。選択より優先 |
| グループ | `(a, b)` | 括弧の中を一つの式として扱う |
| 省略 | `[a]`、`a?` | 0 回または 1 回 |
| 反復 | `{a}`、`a*`、`a+` | 前二つは 0 回以上、最後は 1 回以上 |
| 回数指定 | `3 * a` | ちょうど 3 回 |
| 例外 | `a - b` | a に一致し、同じ区間が b に一致しない場合だけ受理 |
| 特殊列 | `? digit ?` | 名前で登録した照合処理を呼び出す |
| コメント | `(* 説明 *)` | 入れ子に対応 |

規則名は ASCII 英字またはアンダースコアで始め、以降は数字とハイフンも使えます。規則名の参照と検索は大文字・小文字を区別します。前方参照、左再帰、右再帰に対応します。ABNF の組み込み規則は自動追加しません。

## 例外演算子と特殊列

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
var longer = parser.Parse("identifier", "if2");   // 一致
var unicode = parser.Parse("identifier", "猫3");  // 一致
```

### 例外演算子

`-` は回数指定の後、連結や選択の前に評価します。複数の要素をまとめて除外するときは `name - ("if" | "else")` のように括弧を使います。右辺と開始・終了位置が両方一致した候補だけを除くので、予約語で始まる別の名前は残ります。結果ツリーには左辺の子規則だけが入ります。

除外側は、規則参照を再帰なしで展開できる式に限定しています。前方参照や反復は使えます。直接・間接の再帰は文法解析時にエラーになります。左辺には再帰規則を使えます。

### 特殊列

特殊列の名前は両端の空白を除き、大文字と小文字を区別します。組み込みの判定はありません。照合前にパーサーごとに登録します。未登録の特殊列を評価すると `InvalidOperationException` が発生します。同じ名前を再登録すると判定が置き換わります。候補を再利用するので、照合中は登録を変更せず、同じ入力には同じ判定を返してください。

`RegisterSpecialSequence` は、UTF-8 の先頭が単一の C# `char` で表せる場合に文字を判定します。補助平面の文字や複数文字に対応するには `RegisterSpecialSequenceMatcher` を使います。

```csharp
using Ebnf;

var parser = new EbnfByteParser(EbnfParser.Parse("root = ? cat ?;"));
parser.RegisterSpecialSequenceMatcher("cat", input =>
    input.Span.StartsWith("🐈"u8) ? 4 : -1);
var result = parser.Parse("root", "🐈");
```

入力は照合開始位置から末尾までのバイト列です。不一致は -1、空一致は 0、一致は消費したバイト数を返します。入力長を超える値と -2 以下の値はエラーです。空一致を返すときは、入力末尾でも判定が呼び出されることに注意してください。

### モードの選択

| 項目 | `Extended`（既定） | `Iso` |
|---|---|---|
| 定義 | `=` または `::=` | `=` |
| 連結 | コンマまたは隣接 | コンマ必須 |
| 選択 | 縦棒 | 縦棒、`/`、`!` |
| 省略・反復 | 括弧と後置の `?`、`*`、`+` | `[ ]`、`{ }`、前置の回数指定 |
| 規則名 | 英数字、ハイフン、アンダースコア | ASCII 英字で始まる英数字列 |
| 空の式 | `''` と明示 | 空の因子も許可。例として `{a} -` は空文字列を除外 |

両モードで特殊列と例外演算子を使用できます。拡張モードでは、要素の直後の `?` は省略を意味します。特殊列を後ろにつなぐ場合は `"x", ? digit ?` とコンマを挟んでください。`a-b` は一つの規則名になるため、除外は `a - b` のように空白を挟んでください。

## 文法のエラーと制限

構文エラー、重複定義、未定義の参照は `EbnfParseException` の `Line` と `Column` で確認できます。どちらも 1 始まりです。括弧の入れ子は 256 段までです。

ISO モードも ISO EBNF のサブセットです。空白を含む規則名や代替の括弧表記には対応していません。バックスラッシュによるエスケープは解釈しません。

式モデルと一致結果は ABNF と共通です。`EbnfParser.Parse` は `IReadOnlyList<BnfRule>` を返します。非 ASCII 文字を含むリテラルは UTF-8 バイト列に対応する `BnfNumeric` で表します。照合には EBNF の規則名の扱いを維持する `EbnfByteParser` を使います。

## コマンドライン引数を照合する

```csharp
using Ebnf;

const string grammar = "command = '--name', '\0', name; name = '猫';";
var command = EbnfCommandParser.ParseOrThrow(grammar, "command", new[] { "--name", "猫" });
```

ISO モードや登録済みの特殊列を使う場合は、作成した照合器の `ParseArguments` または `ParseArgumentsOrThrow` に規則名と引数を渡します。

引数間は NUL で区切ります。この例では C# の文字列リテラルが `\0` を NUL に変換します。引数自体に NUL を含む場合や照合できない場合、`Parse` は null を返し、`ParseOrThrow` は停止位置を含む `DataException` を送出します。

## 整数の乱数

テンプレートの `random(最小値, 最大値, 個数)` は両端を含む整数を重複ありで生成します。引数には変数や計算式も使えます。個数を省略するか 1 を指定すると、結果を数値として計算に使えます。

| テンプレート | 出力例 |
|---|---|
| `#{random(1, 6)}` | `4` |
| `#{random(-2, 2, 3)}` | `0,-2,0` |
| `{foreach x in random(1, 6, 2)}[#{x}]{end for}` | `[5][1]` |

複数個の直接置換はカンマ区切りの文字列になります。SQL で値ごとにパラメーターを作るには `foreach` 内で `#{x}` を使います。0 個なら空文字列になり、ループは実行されません。引数は 32 ビット符号付き整数で、最小値が最大値を超える場合や個数が負の場合はエラーになります。

C# からは `Ebnf.RandomNumbers.Next(1, 6)` で整数 1 個、`Ebnf.RandomNumbers.Next(1, 6, 3)` で列挙のたびに再抽選する整数列を取得できます。結果を固定するには `ToArray()` を使います。

## 動的 SQL テンプレート

`DynamicTextParser.Create()` は拡張モードの文法と特殊列を登録した照合器を返します。開始規則は `template` です。入力全体が一致すると構文木を返し、不一致なら `null` を返します。式の評価や SQL の生成は行いません。

```csharp
using Ebnf;

var parser = DynamicTextParser.Create();
var tree = parser.Parse("template", "SELECT * FROM t{if enabled} WHERE id = #{id}{end if}");
Console.WriteLine(tree?["replacement"].Count); // 1
```

- 置換は `#{x}`、`!{x}`、`${x}` です。`{if ...}` と `{foreach x in xs}`（または `{for each x in xs}`）は入れ子にできます。終端はそれぞれ `{end if}` と `{end for}` です。
- 式と反復対象にはドット区切りの参照を使えます。例は `{foreach item in data.items}#{item.owner.id}{end for}` です。ループ変数は単一の識別子です。
- 論理演算子と括弧の間の空白は省略できます。`not(x)` や `(a)and(b)` は有効です。`aand(b)` は識別子の途中で分割しません。
- 通常のテキストでは `\{`、`\#{`、`\!{`、`\${`、`\\` で開始記号やバックスラッシュをエスケープします。構文木には元の表記が残ります。SQL の引用符やコメント内でもタグを認識します。
- 識別子は ASCII 英字またはアンダースコアで始まり、以降は数字も使えます。小文字の予約語は識別子に使えません。論理演算子の優先順位は `not`、`and`、`or` の順です。単語の区切りには空白、タブ、改行を使えます。
- 文字列は単一引用符で囲み、内部の引用符は `''` または `\'` で表します。日時は `#2026-12-21#` または `#2026-12-21T12:34:56#` の形式です。区切りの T は空白でもよく、秒は省略できます。日付や時刻の範囲は式の評価時に検証します。

### SQL の展開

SQL には `DynamicTextRenderer.RenderSql` を使います。次の例では、名前付きパラメーター `@p0` 形式に対応する接続 `connection` を開いてあるものとします。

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

- `#{式}` と `${式}` は値をパラメーターに設定します。タグは引用符で囲まず、値の位置に置きます。ループ内でも出現順に採番し、`null` は `DBNull.Value` に変換します。`@p0`、`@p1` などの名前は自動生成用に予約してください。
- **`!{式}` は無加工で SQL に挿入されます。** テンプレートと直接挿入する断片には、アプリ側で用意した信頼できる文字列だけを使います。並び順などを利用者が選ぶ場合は、選択肢を固定の SQL 断片に対応付けてください。
- 戻り値は未実行の `DbCommand` です。接続の管理は呼び出し側で行い、パラメーターを含むコマンドをそのまま実行します。以下の文章用 `Render` は SQL に使用しないでください。

### 文字列の展開

```csharp
using Ebnf;

var data = new Dictionary<string, object?> { ["items"] = new[] { "桃", "リンゴ", "イチゴ" } };
var text = DynamicTextRenderer.Render("私は{foreach item in items}#{item},{end for}が好きです。", data);
Console.WriteLine(text); // 私は桃,リンゴ,イチゴ,が好きです。
```

ループ本体の末尾に書いたカンマは最後の要素の後にも出力します。空の配列ではループ全体が空文字列になります。値に含まれるカンマは残ります。置換の3種類はすべて単純な文字列展開で、SQL のパラメーター化は行いません。辞書のキー参照と入れ子のループに対応します。

### ループのインデックス

`{foreach item, index in items}` の第2変数は省略可能で、先頭の要素から 0、1、2 と増えます。要素とは異なる変数名を指定します。入れ子のループでは各インデックスが 0 から始まり、ループを抜けると外側の変数に戻ります。

`{foreach item, index in items}{if index > 0},{end if}#{item}{end for}` は上の配列を `桃,リンゴ,イチゴ` と展開します。1 始まりの番号を表示するには `#{index + 1}` を使います。

### 条件分岐と式の評価

```csharp
using Ebnf;

var data = new Dictionary<string, object?> { ["price"] = 120m, ["count"] = 3 };
var template = "{if count > 0}#{price * count}{else if count = 0}0{else}Invalid{end if}";
Console.WriteLine(DynamicTextRenderer.Render(template, data)); // 360
```

- 条件には真偽値を指定します。最初に成立した分岐だけを展開します。どれも成立せず `else` がなければ出力しません。`and` と `or` は結果が確定すると右辺を評価しません。
- 数値計算は `decimal` を使用します。括弧と単項符号を使えます。`*`、`/` は `+`、`-` より優先し、同じ優先順位では左から計算します。数値の文字列への変換には現在のカルチャを使います。
- 等価比較は `=`、`!=`、`<>`、大小比較は `<`、`<=`、`>`、`>=` です。数値同士、文字列同士（序数順）、日時同士で大小を比較できます。`null` と `nothing` は同じ値です。
- 名前は内側のループから順に探し、最後に呼び出し元の辞書を参照します。未定義の名前は `KeyNotFoundException`、条件や演算の型違いは `InvalidOperationException`、ゼロ除算は `DivideByZeroException`、不正な日時は `FormatException` になります。
