using System.Text;

namespace Radar.ArchitectureTests.Support;

/// <summary>A C# file split into the code with its comments and XML docs (string literals blanked) and the string literals.</summary>
internal sealed record CSharpText(string Code, IReadOnlyList<StringLiteral> Literals)
{
    /// <summary>Splits C# source; a lexical pass is enough here (no interpolation hole holds a nested literal in this codebase).</summary>
    public static CSharpText Parse(string source)
    {
        var code = new StringBuilder(source.Length);
        var literals = new List<StringLiteral>();
        var line = 1;
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
            {
                while (i < source.Length && source[i] != '\n')
                {
                    code.Append(source[i++]);
                }
            }
            else if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
            {
                var end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? source.Length : end + 2;
                for (; i < end; i++)
                {
                    code.Append(source[i]);
                    line += source[i] == '\n' ? 1 : 0;
                }
            }
            else if (c == '\'')
            {
                var end = i + 1;
                while (end < source.Length && source[end] != '\'')
                {
                    end += source[end] == '\\' ? 2 : 1;
                }

                code.Append(' ');
                i = end + 1;
            }
            else if (c == '"' || ((c == '@' || c == '$') && IsLiteralStart(source, i)))
            {
                var start = i;
                var startLine = line;
                var text = ReadLiteral(source, ref i);
                var before = code.ToString(Math.Max(0, code.Length - 300), Math.Min(300, code.Length));
                var statement = before[(before.LastIndexOfAny([';', '{', '}']) + 1)..];
                literals.Add(new StringLiteral(startLine, text, statement.Contains(".Log", StringComparison.Ordinal) || statement.Contains("Log(", StringComparison.Ordinal)));
                for (var k = start; k < i; k++)
                {
                    if (source[k] == '\n')
                    {
                        line++;
                        code.Append('\n');
                    }
                }

                code.Append("\"\"");
            }
            else
            {
                code.Append(c);
                i++;
                line += c == '\n' ? 1 : 0;
            }
        }

        return new CSharpText(code.ToString(), literals);
    }

    private static bool IsLiteralStart(string source, int index)
    {
        var next = index + 1;
        while (next < source.Length && (source[next] == '@' || source[next] == '$'))
        {
            next++;
        }

        return next < source.Length && source[next] == '"';
    }

    private static string ReadLiteral(string source, ref int i)
    {
        var verbatim = false;
        var dollars = 0;
        while (source[i] != '"')
        {
            verbatim |= source[i] == '@';
            dollars += source[i] == '$' ? 1 : 0;
            i++;
        }

        var quotes = 0;
        while (i < source.Length && source[i] == '"')
        {
            quotes++;
            i++;
        }

        var text = new StringBuilder();
        if (quotes >= 3)
        {
            var closing = new string('"', quotes);
            var end = source.IndexOf(closing, i, StringComparison.Ordinal);
            end = end < 0 ? source.Length : end;
            text.Append(source, i, end - i);
            i = Math.Min(source.Length, end + quotes);
            return text.ToString();
        }

        if (quotes == 2)
        {
            return "";
        }

        while (i < source.Length)
        {
            var c = source[i];
            if (verbatim && c == '"' && i + 1 < source.Length && source[i + 1] == '"')
            {
                text.Append('"');
                i += 2;
                continue;
            }

            if (c == '"')
            {
                i++;
                break;
            }

            if (!verbatim && c == '\\' && i + 1 < source.Length)
            {
                text.Append(c).Append(source[i + 1]);
                i += 2;
                continue;
            }

            text.Append(c);
            i++;
        }

        return text.ToString();
    }
}
