using System.Text;
using System.Text.RegularExpressions;

namespace MinifyApp;

/// <summary>
/// NUglify keeps JavaScript template literals exactly as written, so markup built in a
/// template keeps its line breaks and indentation. This pass runs on minified output and
/// collapses that whitespace the way an HTML minifier would, in templates that contain markup.
/// </summary>
internal static partial class TemplateMarkup
{
    // Whitespace next to these tags renders as a space, so it is kept as one space.
    // Whitespace next to any other tag is dropped, as NUglify does for HTML files.
    private static readonly HashSet<string> InlineTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "abbr", "acronym", "audio", "b", "bdi", "bdo", "big", "button", "canvas", "cite",
        "code", "data", "del", "dfn", "em", "embed", "font", "i", "iframe", "img", "input", "ins",
        "kbd", "label", "mark", "math", "meter", "nobr", "object", "output", "picture", "progress",
        "q", "rp", "rt", "ruby", "s", "samp", "select", "slot", "small", "span", "strike",
        "strong", "sub", "sup", "svg", "time", "tt", "u", "var", "video", "wbr"
    };

    private static readonly HashSet<string> RegexKeywords = new(StringComparer.Ordinal)
    {
        "return", "typeof", "instanceof", "in", "of", "new", "delete", "void", "throw",
        "case", "do", "else", "yield", "await"
    };

    private static readonly HashSet<string> JavaScriptTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "module", "text/javascript", "application/javascript", "application/x-javascript",
        "text/ecmascript", "application/ecmascript", "text/jscript"
    };

    [GeneratedRegex(@"<(?:[A-Za-z][\w:-]*|/[A-Za-z]|!--)")]
    private static partial Regex MarkupPattern();

    // Whitespace is significant inside these, so templates that build them are left alone.
    [GeneratedRegex(@"<(?:pre|textarea|script|listing|plaintext|xmp)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PreformattedPattern();

    [GeneratedRegex(@"(<script\b([^>]*)>)([\s\S]*?)(</script\s*>)", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptPattern();

    [GeneratedRegex(@"\btype\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex TypeAttributePattern();

    public static string CollapseInJavaScript(string code)
    {
        if (code.IndexOf('`') < 0)
        {
            return code;
        }

        try
        {
            var scanner = new Scanner(code);
            scanner.Run();
            return scanner.Apply();
        }
        catch (FormatException)
        {
            // The lexer lost its place: leave the output as NUglify produced it.
            return code;
        }
    }

    public static string CollapseInHtml(string html) =>
        html.IndexOf('`') < 0
            ? html
            : ScriptPattern().Replace(html, match =>
            {
                var type = TypeAttributePattern().Match(match.Groups[2].Value);
                var typeValue = type.Success
                    ? (type.Groups[1].Success ? type.Groups[1].Value
                        : type.Groups[2].Success ? type.Groups[2].Value
                        : type.Groups[3].Value).Trim()
                    : "";

                return JavaScriptTypes.Contains(typeValue)
                    ? match.Groups[1].Value + CollapseInJavaScript(match.Groups[3].Value) + match.Groups[4].Value
                    : match.Value;
            });

    private sealed class Scanner(string source)
    {
        private readonly List<(int Start, int End, string Text)> _edits = [];
        private int _position;
        private char _last;
        private char _beforeLast;
        private string _lastWord = "";

        public void Run() => ScanCode(untilClosingBrace: false);

        public string Apply()
        {
            if (_edits.Count == 0)
            {
                return source;
            }

            _edits.Sort((first, second) => first.Start.CompareTo(second.Start));
            var builder = new StringBuilder(source.Length);
            var cursor = 0;
            foreach (var (start, end, text) in _edits)
            {
                builder.Append(source, cursor, start - cursor).Append(text);
                cursor = end;
            }

            return builder.Append(source, cursor, source.Length - cursor).ToString();
        }

        private void ScanCode(bool untilClosingBrace)
        {
            var depth = 0;
            while (_position < source.Length)
            {
                var c = source[_position];
                if (char.IsWhiteSpace(c))
                {
                    _position++;
                }
                else if (c is '"' or '\'')
                {
                    SkipString(c);
                    Mark('"');
                }
                else if (c == '`')
                {
                    ScanTemplate(IsCollapsibleTag());
                    Mark('`');
                }
                else if (c == '/' && Peek(1) == '/')
                {
                    var end = source.IndexOfAny(['\n', '\r'], _position);
                    _position = end < 0 ? source.Length : end;
                }
                else if (c == '/' && Peek(1) == '*')
                {
                    var end = source.IndexOf("*/", _position + 2, StringComparison.Ordinal);
                    _position = end < 0 ? throw new FormatException() : end + 2;
                }
                else if (c == '/' && RegexAllowed())
                {
                    SkipRegex();
                    Mark(')');
                }
                else if (c == '{')
                {
                    depth++;
                    _position++;
                    Mark('{');
                }
                else if (c == '}')
                {
                    if (depth == 0 && untilClosingBrace)
                    {
                        return;
                    }

                    depth--;
                    _position++;
                    Mark('}');
                }
                else if (IsWordChar(c))
                {
                    var start = _position;
                    while (_position < source.Length && IsWordChar(source[_position]))
                    {
                        _position++;
                    }

                    Mark('a');
                    _lastWord = source[start.._position];
                }
                else
                {
                    _position++;
                    Mark(c);
                }
            }

            if (untilClosingBrace)
            {
                throw new FormatException();
            }
        }

        private void ScanTemplate(bool collapsible)
        {
            _position++;
            var chunks = new List<(int Start, int End)>();
            var chunkStart = _position;

            while (true)
            {
                if (_position >= source.Length)
                {
                    throw new FormatException();
                }

                var c = source[_position];
                if (c == '\\')
                {
                    _position += 2;
                }
                else if (c == '`')
                {
                    chunks.Add((chunkStart, _position));
                    _position++;
                    break;
                }
                else if (c == '$' && Peek(1) == '{')
                {
                    chunks.Add((chunkStart, _position));
                    _position += 2;
                    Mark('{');
                    ScanCode(untilClosingBrace: true);
                    _position++;
                    chunkStart = _position;
                }
                else
                {
                    _position++;
                }
            }

            if (collapsible)
            {
                Collapse(chunks);
            }
        }

        private void Collapse(List<(int Start, int End)> chunks)
        {
            var hasBreak = false;
            var hasMarkup = false;
            foreach (var (start, end) in chunks)
            {
                var text = source.AsSpan(start, end - start);
                if (PreformattedPattern().IsMatch(text))
                {
                    return;
                }

                hasBreak |= text.IndexOfAny('\n', '\r') >= 0;
                hasMarkup |= MarkupPattern().IsMatch(text);
            }

            if (!hasBreak || !hasMarkup)
            {
                return;
            }

            for (var index = 0; index < chunks.Count; index++)
            {
                var (start, end) = chunks[index];
                var position = start;
                while (position < end)
                {
                    if (source[position] == '\\')
                    {
                        position += 2;
                        continue;
                    }

                    if (!IsHtmlSpace(source[position]))
                    {
                        position++;
                        continue;
                    }

                    var runStart = position;
                    var hasLineBreak = false;
                    while (position < end && IsHtmlSpace(source[position]))
                    {
                        hasLineBreak |= source[position] is '\n' or '\r';
                        position++;
                    }

                    if (!hasLineBreak)
                    {
                        continue;
                    }

                    var atTemplateEdge = (runStart == start && index == 0) ||
                                         (position == end && index == chunks.Count - 1);
                    var atExpression = runStart == start || position == end;
                    var replacement = atTemplateEdge ? ""
                        : atExpression ? " "
                        : source[runStart - 1] == '>' && source[position] == '<' &&
                          (!IsInlineTag(TagBefore(start, runStart - 1)) || !IsInlineTag(TagAfter(position, end)))
                            ? ""
                            : " ";

                    _edits.Add((runStart, position, replacement));
                }
            }
        }

        // The name of the tag that ends with '>' at closeIndex, or null when it can't be read.
        private string? TagBefore(int chunkStart, int closeIndex)
        {
            var open = source.LastIndexOf('<', closeIndex, closeIndex - chunkStart + 1);
            return open < 0 ? null : TagName(open, closeIndex);
        }

        private string? TagAfter(int openIndex, int chunkEnd) => TagName(openIndex, chunkEnd);

        private string? TagName(int openIndex, int limit)
        {
            var position = openIndex + 1;
            if (position < limit && source[position] == '!')
            {
                return "!--";
            }

            if (position < limit && source[position] == '/')
            {
                position++;
            }

            var start = position;
            while (position < limit && (char.IsLetterOrDigit(source[position]) || source[position] is '-' or ':' or '_'))
            {
                position++;
            }

            return position > start ? source[start..position] : null;
        }

        // Unknown or unreadable tags count as inline, so their space is kept.
        private static bool IsInlineTag(string? name) =>
            name is null || (name != "!--" && (InlineTags.Contains(name) || name.Contains('-')));

        private bool IsCollapsibleTag()
        {
            // Untagged templates, and html`...` / svg`...` as used by lit and similar libraries.
            if (_last == 'a' && !RegexKeywords.Contains(_lastWord))
            {
                return _lastWord.Equals("html", StringComparison.OrdinalIgnoreCase) ||
                       _lastWord.Equals("svg", StringComparison.OrdinalIgnoreCase);
            }

            return _last is not (')' or ']' or '`');
        }

        private bool RegexAllowed() => _last switch
        {
            '\0' or '}' => true,
            'a' => RegexKeywords.Contains(_lastWord),
            ')' or ']' or '"' or '`' => false,
            '+' or '-' => _beforeLast != _last,
            _ => true
        };

        private void SkipString(char quote)
        {
            _position++;
            while (_position < source.Length)
            {
                var c = source[_position];
                if (c == '\\')
                {
                    _position += 2;
                }
                else if (c == quote)
                {
                    _position++;
                    return;
                }
                else if (c is '\n' or '\r')
                {
                    throw new FormatException();
                }
                else
                {
                    _position++;
                }
            }

            throw new FormatException();
        }

        private void SkipRegex()
        {
            _position++;
            var inClass = false;
            while (_position < source.Length)
            {
                var c = source[_position];
                if (c == '\\')
                {
                    _position += 2;
                    continue;
                }

                if (c is '\n' or '\r')
                {
                    throw new FormatException();
                }

                _position++;
                if (c == '[')
                {
                    inClass = true;
                }
                else if (c == ']')
                {
                    inClass = false;
                }
                else if (c == '/' && !inClass)
                {
                    while (_position < source.Length && IsWordChar(source[_position]))
                    {
                        _position++;
                    }

                    return;
                }
            }

            throw new FormatException();
        }

        private void Mark(char kind)
        {
            _beforeLast = _last;
            _last = kind;
            _lastWord = "";
        }

        private char Peek(int offset) =>
            _position + offset < source.Length ? source[_position + offset] : '\0';

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '$' || c > 127;

        private static bool IsHtmlSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
    }
}
