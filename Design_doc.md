# ZoppaBnfLibrary 設計書

## 処理の全体像

文法を規則と式に変換する処理と、その規則で入力を照合する処理を分離する。これにより、同じ規則を複数の入力に使い回せる。ABNF と EBNF は規則の表現と照合エンジンを共有する。

```mermaid
flowchart TD
    A[ABNF 文法] --> B[AbnfParser]
    C[EBNF 文法] --> D[EbnfParser]
    B --> E[BnfRule と BnfExpression]
    D --> E
    E --> F[BnfByteParser の派生クラス]
    G[入力バイト列] --> H[MatchSession]
    F --> H
    H --> I[BnfByteMatch の木]
    I --> J[規則名検索]
    I --> K[TOML 文書の構築]
    K --> L[キー検索と型付き値の取得]
```

TOML 文書の構築には、専用の文法で照合した結果を使う。通常の ABNF・EBNF の利用では、照合結果の木を直接参照できる。

## 文法の表現

[Expressions](src/BNF/Expressions) の `BnfRule` は規則名と規則本体を結び付ける。規則本体は `BnfExpression` の派生型で表す。例えば `id = 1*ALPHA "-" 1*DIGIT` は次の構造になる。

```text
id
└─ BnfConcatenation
   ├─ BnfRepetition（1 回以上）→ BnfReference（ALPHA）
   ├─ BnfLiteral（"-"）
   └─ BnfRepetition（1 回以上）→ BnfReference（DIGIT）
```

参照先を名前で保持するため、再帰規則を式の構築時に展開する必要がない。ABNF の規則名は大文字・小文字を区別せず、EBNF では区別する。ABNF の散文値や EBNF の特殊列・例外式は各文法固有の型で表現する。

## バイト列の照合

[BnfByteParser](src/BNF/Matching/ByteParser/BnfByteParser.cs) は規則辞書を保持する。文字列入力は UTF-8 に変換し、バイト列と同じ経路で照合する。コマンドライン引数は [BnfCommandParser](src/BNF/Matching/BnfCommandParser.cs) が NUL で区切って UTF-8 に変換する。

### 候補の更新と再評価

[MatchSession](src/BNF/Matching/ByteParser/BnfByteParser.MatchSession.cs) は入力ごとに生成され、照合状態と評価待ちキューを管理する。一般の規則参照では次の手順で候補を更新する。

1. 開始規則をオフセット 0 から評価する。規則名と開始バイト位置の組で `RuleState` を識別する。
2. 別の規則を参照するときは、参照元を参照先の依存先として登録し、現時点の候補を利用する。
3. 参照先に新しい候補が加わると、影響を受ける参照元をキューに戻す。再帰参照でも同じ開始位置の状態を共有する。
4. 開始規則の候補のうち、入力末尾に到達したものを全体一致として返す。全体一致がなければ `Parse` は `null` を返す。

例えば ABNF の `root = part "b"`、`part = "ab" / "a"` に対して入力が `ab` の場合、`part` が 2 バイトを消費すると後続の `"b"` が一致しない。1 バイトで終わる候補も残すことで全体が一致する。このため、途中の規則で最長の候補だけを選ぶと結果が変わる。

### 結果とエラーの扱い

| 状況 | 呼び出し側での扱い |
|---|---|
| 文法自体に構文エラーがある | `BnfParseException` または文法別の派生例外を捕捉する |
| 入力が規則に一致しない | `Parse` の戻り値を確認する。進捗が必要なら `out int furthestOffset` を指定する |
| 入力全体が一致する | `BnfByteMatch` から一致範囲と子規則を取得する |

`furthestOffset` は終端の途中まで一致した分も含む最遠のバイト位置である。日本語などを含む文字列の添字として使う場合は、UTF-8 のバイト位置から変換する必要がある。

## 組み込み文法を使う機能

- **TOML** — [TomlParser](src/BNF/Toml/Parsing/TomlParser.cs) は組み込みの ABNF で構文を照合する。[TomlDocument](src/BNF/Toml/Document) はテーブル、配列、スカラーを構築し、キーの競合や数値の範囲も検査する。設定の検証には文書構築まで行う `TryParseDocument` を使うと、失敗時に `TomlParseError` を取得できる。
- **動的テキスト** — `DynamicTextParser` が組み込みの EBNF でテンプレートを解析する。[DynamicTextRenderer](src/BNF/EBNF/DynamicTextRenderer.cs) が変数の展開や制御構文を処理し、式の評価は `DynamicExpressionEvaluator` が担当する。

## 検索処理の共有

[TreeQuery](src/BNF/Query/TreeQuery.cs) は照合結果の規則名検索と TOML のキー検索に共通の検索式を扱う。例えば `item:..1>name` は子孫から最初の `item` を選び、その直下の `name` を探す。範囲は各段の結果全体に適用する。解析済みの検索式をキャッシュし、検索結果は対象の木ごとに求める。

## 変更時の確認点

| 変更箇所 | 主な回帰テスト | 確認する挙動 |
|---|---|---|
| 文法の解析 | `AbnfParserTests`、`EbnfParserTests` | 規則と式の構造、構文エラー |
| 照合と候補の更新 | `RepeatedTailTests`、`TerminalStateTests`、`AbnfProgressTests` | 繰り返しの後続部分、終端、最遠位置 |
| 木の検索 | `RuleNameSearchTests`、`TomlAbnf.Tests` | 検索順序、階層、範囲指定 |
| テンプレート展開 | `DynamicTextRendererTests` | ループ変数のスコープと出力 |

ビルドとテストのコマンドは [README](README.md#ビルドと動作確認) に記載している。
