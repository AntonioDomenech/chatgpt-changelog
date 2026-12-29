using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ChatGPTChangelog;

// A small reader for static fields. Dynamic expressions and interpolated templates
// are deliberately ignored. The app's code never runs in this process.
internal static class JavaScript
{
    public static Regex Pattern(string expression) =>
        new(expression, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(4));

    public static string? Literal(string source, int start, out int end)
    {
        end = start;
        if (start >= source.Length || source[start] is not ('"' or '\'' or '`')) return null;
        char quote = source[start];
        var text = new StringBuilder();
        for (int i = start + 1; i < source.Length && i - start <= 65_536; i++)
        {
            var c = source[i];
            if (c == quote)
            {
                end = i + 1;
                return text.ToString();
            }
            if (quote == '`' && c == '$' && i + 1 < source.Length && source[i + 1] == '{') return null;
            if (c != '\\')
            {
                if (quote != '`' && c is '\r' or '\n') return null;
                text.Append(c);
                continue;
            }
            if (++i >= source.Length) return null;
            char escape = source[i];
            if (escape is 'u' or 'x')
            {
                bool braced = escape == 'u' && i + 1 < source.Length && source[i + 1] == '{';
                var first = i + (braced ? 2 : 1);
                int length = braced ? source.IndexOf('}', first) - first : escape == 'u' ? 4 : 2;
                if (length is < 1 or > 6 || first + length > source.Length ||
                    !int.TryParse(source.AsSpan(first, length), NumberStyles.AllowHexSpecifier,
                                  CultureInfo.InvariantCulture, out var value)) return null;
                if (braced)
                {
                    if (!Rune.IsValid(value)) return null;
                    text.Append(char.ConvertFromUtf32(value));
                }
                else text.Append((char)value);
                i = first + length - (braced ? 0 : 1);
            }
            else if (escape == '\r')
            {
                if (i + 1 < source.Length && source[i + 1] == '\n') i++;
            }
            else if (escape != '\n')
                text.Append(escape switch
                {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    'f' => '\f',
                    'v' => '\v',
                    'b' => '\b',
                    '0' => '\0',
                    _ => escape
                });
        }
        return null;
    }

    // Only used on short command declarations. Don't confuse braces in shortcut
    // names or localized menu text with the boundaries of a nested object.
    public static string? ObjectAt(string source, int start)
    {
        int depth = 0;
        for (int i = start; i < source.Length && i - start < 4096; i++)
        {
            switch (source[i])
            {
                case '"':
                case '\'':
                case '`':
                    if (Literal(source, i, out var end) == null) return null;
                    i = end - 1;
                    break;
                case '{': depth++; break;
                case '}': if (--depth == 0) return source[start..(i + 1)]; break;
            }
        }
        return null;
    }
}
