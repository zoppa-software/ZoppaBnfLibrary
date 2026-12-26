namespace Ebnf;

/// <summary>動的 SQL テンプレートの構文を照合します。</summary>
public static class DynamicTextParser
{
    /// <summary>開始規則 template を使う照合器を作成します。</summary>
    public static EbnfByteParser Create()
    {
        using var stream = typeof(DynamicTextParser).Assembly
            .GetManifestResourceStream("Bnf.Resources.dynamic_text.ebnf")!;
        using var reader = new StreamReader(stream);
        var parser = new EbnfByteParser(EbnfParser.Parse(reader.ReadToEnd()));
        parser.RegisterSpecialSequence("ASCII letter or underscore",
            c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_');
        parser.RegisterSpecialSequence("ASCII digit", c => c is >= '0' and <= '9');
        parser.RegisterSpecialSequenceMatcher("whitespace", input =>
        {
            int i = 0;
            while (i < input.Length && (char)input.Span[i] is ' ' or '\t' or '\r' or '\n') i++;
            return i == 0 ? -1 : i;
        });
        parser.RegisterSpecialSequenceMatcher("template text", MatchChunk);
        parser.RegisterSpecialSequenceMatcher("string text", input => Until(input.Span, '\'', '\\'));
        // 先読みだけを行い、括弧や次のトークンを消費しない。
        parser.RegisterSpecialSequenceMatcher("before opening parenthesis",
            input => !input.IsEmpty && input.Span[0] == '(' ? 0 : -1);
        parser.RegisterSpecialSequenceMatcher("end of word", input =>
            !input.IsEmpty && (char)input.Span[0] is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
                or >= '0' and <= '9' or '_' ? -1 : 0);
        return parser;
    }

    private static int Until(ReadOnlySpan<byte> input, char first, char second)
    {
        int end = input.IndexOfAny((byte)first, (byte)second);
        return end == 0 ? -1 : end < 0 ? input.Length : end;
    }

    // タグの直前で止める。エスケープは元のバイト列のまま構文木に残す。
    private static int MatchChunk(ReadOnlyMemory<byte> input)
    {
        var bytes = input.Span;
        int i = 0;
        while (i < bytes.Length)
        {
            if (bytes[i] == '\\' && i + 1 < bytes.Length &&
                (bytes[i + 1] == '\\' || IsOpener(bytes.Slice(i + 1))))
            {
                i += 2;
                if (bytes[i - 1] != '\\' && bytes[i - 1] != '{') i++;
            }
            else if (IsOpener(bytes.Slice(i))) break;
            else i++;
        }
        return i == 0 ? -1 : i;
    }

    private static bool IsOpener(ReadOnlySpan<byte> bytes) =>
        bytes[0] == '{' || (bytes.Length > 1 && bytes[1] == '{' && (char)bytes[0] is '#' or '!' or '$');
}
