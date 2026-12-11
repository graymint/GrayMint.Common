using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GrayMint.Common.Blazor.Components.JsonViews;

// A text as a JSON formatter shows it: each JSON block in it, from a line that starts with { or [ to its closing bracket,
// indented, with each token in a span of its kind, and the rest as it came. A block that is not JSON stays as it came, so
// a log's own lines and a body that only looks like JSON are shown as written. Done in C# in one pass, so the page loads
// no script for it and gets the HTML in one piece.
public static class JsonFormatter
{
    // a longer text is shown as it came: formatting it would hold the page
    public const int MaxLength = 256 * 1024;

    private static readonly SearchValues<char> HtmlSpecialChars = SearchValues.Create("&<>");

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        NewLine = "\n",
        // the text is read by a person and never run: &, <, ' and letters beyond ASCII show as themselves, not as &
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static JsonFormat Format(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return new JsonFormat { Text = string.Empty, Html = string.Empty };

        if (text.Length > MaxLength)
        {
            var encoded = new StringBuilder(text.Length + 256);
            AppendEncoded(encoded, text);
            return new JsonFormat { Text = text, Html = encoded.ToString() };
        }

        var plain = new StringBuilder(text.Length * 2);
        var html = new StringBuilder(text.Length * 3);
        var index = 0;
        while (index < text.Length)
        {
            var start = SkipSpaces(text, index);
            if (start < text.Length && (text[start] is '{' or '[') && TryFormatBlock(text, start, out var block, out var blockEnd))
            {
                var indent = text.AsSpan(index, start - index);
                plain.Append(indent).Append(block);
                AppendEncoded(html, indent);
                AppendColored(html, block);
                index = blockEnd;
                continue;
            }

            var lineEnd = text.IndexOf('\n', index);
            lineEnd = lineEnd < 0 ? text.Length : lineEnd + 1;
            var line = text.AsSpan(index, lineEnd - index);
            plain.Append(line);
            AppendEncoded(html, line);
            index = lineEnd;
        }

        return new JsonFormat { Text = plain.ToString(), Html = html.ToString() };
    }

    // the block that starts at start, indented, when it is JSON; end is where it ends in the text
    private static bool TryFormatBlock(string text, int start, [NotNullWhen(true)] out string? block, out int end)
    {
        block = null;
        end = FindBlockEnd(text, start);
        if (end < 0 || !HasOnlyJsonTokens(text.AsSpan(start, end - start)))
            return false;

        try
        {
            using var document = JsonDocument.Parse(text.AsMemory(start, end - start));
            var buffer = new ArrayBufferWriter<byte>(end - start);
            using var writer = new Utf8JsonWriter(buffer, WriterOptions);
            document.RootElement.WriteTo(writer);
            writer.Flush();
            block = Encoding.UTF8.GetString(buffer.WrittenSpan);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // the index after the bracket that closes the one at start, or -1 when the text ends before it
    private static int FindBlockEnd(string text, int start)
    {
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '"':
                    i = StringEnd(text, i) - 1;
                    break;

                case '{' or '[':
                    depth++;
                    break;

                case '}' or ']':
                    depth--;
                    if (depth == 0)
                        return i + 1;

                    break;
            }
        }

        return -1;
    }

    // a cheap look before the parser, JSON's own tokens only, so a log's "[INFO] ..." line costs no exception
    private static bool HasOnlyJsonTokens(ReadOnlySpan<char> block)
    {
        for (var i = 0; i < block.Length; i++)
        {
            var c = block[i];
            if (c == '"')
                i = StringEnd(block, i) - 1;
            else if (c == '-' || char.IsAsciiDigit(c))
                i = NumberEnd(block, i) - 1;
            else if (block[i..].StartsWith("true", StringComparison.Ordinal) || block[i..].StartsWith("null", StringComparison.Ordinal))
                i += 3;
            else if (block[i..].StartsWith("false", StringComparison.Ordinal))
                i += 4;
            else if (!char.IsWhiteSpace(c) && c is not ('{' or '}' or '[' or ']' or ':' or ','))
                return false;
        }

        return true;
    }

    // json is as Utf8JsonWriter wrote it: a name's colon follows its closing quote, and nothing outside a string is
    // special in HTML
    private static void AppendColored(StringBuilder html, ReadOnlySpan<char> json)
    {
        var i = 0;
        while (i < json.Length)
        {
            var c = json[i];
            if (c == '"')
            {
                var end = StringEnd(json, i);
                AppendToken(html, end < json.Length && json[end] == ':' ? "k" : "s", json[i..end]);
                i = end;
            }
            else if (c == '-' || char.IsAsciiDigit(c))
            {
                var end = NumberEnd(json, i);
                AppendToken(html, "n", json[i..end]);
                i = end;
            }
            else if (c is 't' or 'f')
            {
                var end = i + (c == 't' ? 4 : 5);
                AppendToken(html, "b", json[i..end]);
                i = end;
            }
            else if (c == 'n')
            {
                AppendToken(html, "z", json.Slice(i, 4));
                i += 4;
            }
            else
            {
                html.Append(c);
                i++;
            }
        }
    }

    private static void AppendToken(StringBuilder html, string kind, ReadOnlySpan<char> token)
    {
        html.Append("<span class=\"").Append(kind).Append("\">");
        AppendEncoded(html, token);
        html.Append("</span>");
    }

    private static void AppendEncoded(StringBuilder html, ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            var index = text.IndexOfAny(HtmlSpecialChars);
            if (index < 0)
            {
                html.Append(text);
                return;
            }

            html.Append(text[..index]);
            html.Append(text[index] switch { '&' => "&amp;", '<' => "&lt;", _ => "&gt;" });
            text = text[(index + 1)..];
        }
    }

    // the index after the quote that closes the string at start; a string that its line or the text ends first ends there
    private static int StringEnd(ReadOnlySpan<char> text, int start)
    {
        for (var i = start + 1; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '\\':
                    i++;
                    break;

                case '"':
                    return i + 1;

                case '\n':
                    return i;
            }
        }

        return text.Length;
    }

    private static int NumberEnd(ReadOnlySpan<char> text, int start)
    {
        var i = start + 1;
        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] is '.' or 'e' or 'E' or '+' or '-'))
            i++;

        return i;
    }

    private static int SkipSpaces(string text, int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t')
            index++;

        return index;
    }
}
