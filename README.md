# ZoppaBnfLibrary

ABNF・EBNF で定義した文法を使って入力を照合し、一致した部分を規則名で検索できる .NET ライブラリです。TOML の設定読み込みと、テンプレートからのテキスト生成には組み込みの文法を使えます。

## 導入

ライブラリ `Bnf.dll` は .NET Standard 2.0 と .NET 10 を対象とし、.NET 10 では Native AOT 互換性をビルド時に検査します。テストとサンプルは .NET 10 を対象としています。開発には .NET 10 SDK を使用できます。

リポジトリのルートで、`MyApp` を利用側のプロジェクトに置き換えて実行します。

```powershell
dotnet add MyApp reference src/BNF/Bnf.csproj
```

## ABNF で入力を検証する

次の例では、英字の名前と数字をハイフンでつないだ識別子を受け付けます。`ALPHA` と `DIGIT` は ABNF の組み込み規則で、`1*` は 1 回以上の繰り返しです。

```csharp
using System;
using Abnf;

var rules = AbnfParser.Parse("id = 1*ALPHA \"-\" 1*DIGIT\r\n");
var parser = new AbnfByteParser(rules);

Console.WriteLine(parser.Parse("id", "item-42") != null);  // True
Console.WriteLine(parser.Parse("id", "item-42x") != null); // False
```

`AbnfParser.Parse` は文法を読み込みます。`AbnfByteParser.Parse` は指定した規則で入力全体を照合します。末尾に余分な文字がある場合も不一致となり、`null` を返します。同じ文法で別の入力を検証するときは、作成したパーサーを再利用できます。

## TOML の設定値を読む

```csharp
using System;
using Toml;

var document = TomlParser.Default.ParseDocument("[server]\nport = 8080");
long port = document[">server>port"].GetSingleValue<long>();
Console.WriteLine(port); // 8080
```

`>server>port` は文書直下の `server` にある `port` を指定します。`port` だけで検索すると、ほかのテーブルにある同名のキーも対象になります。

## 詳細ガイド

| 目的 | 参照先 |
|---|---|
| 共通 API と検索式を調べる | [Bnf](src/BNF/README.md) |
| バイト列やコマンドライン引数を照合する | [ABNF](src/BNF/ABNF/README.md) |
| 例外式や特殊列を含む文法を定義する | [EBNF](src/BNF/EBNF/README.md) |
| 設定値やテーブル配列を取得する | [TOML](src/BNF/Toml/README.md) |
| 照合の仕組みと変更時の確認点を把握する | [設計書](Design_doc.md) |

## ビルドと動作確認

リポジトリのルートで実行します。

```powershell
dotnet build src/Bnf.slnx -c Release
dotnet test src/Bnf.slnx -c Release --no-build
dotnet run --project src/DynamicTextSample -- 桃 リンゴ
```

最後のコマンドは、引数をテンプレートのループで展開して `私は桃,リンゴ,が好きです。` と表示します。

### サンプルの Native AOT 発行

サンプルのプロジェクトで `PublishAot` を有効にしています。Windows x64 では Visual Studio の「C++ によるデスクトップ開発」をインストールし、次のコマンドを実行します。

```powershell
dotnet publish src/DynamicTextSample -c Release -r win-x64 -o src/DynamicTextSample/bin/native
./src/DynamicTextSample/bin/native/DynamicTextSample.exe --runtime-info
./src/DynamicTextSample/bin/native/DynamicTextSample.exe 桃 リンゴ
```

`--runtime-info` を単独で指定すると、動的コード生成の可否を表示します。Native AOT 版では `IsDynamicCodeSupported=False` になります。通常のランタイムでも設定によっては同じ値になるため、発行時のログでもネイティブコードの生成を確認してください。

### Native AOT でのテスト

Windows x64 で PowerShell 7、.NET 10 SDK と Visual Studio の「C++ によるデスクトップ開発」を用意し、次を実行します。

```powershell
pwsh -File src/Aot.Tests/Run.ps1
```

スクリプトは既存のテストから呼び出しコードを生成し、Native AOT で発行して実行します。通常のテストと合格件数を比較してください。xUnit のコレクション比較で使う型の指定は検証用プロジェクトだけに適用します。
