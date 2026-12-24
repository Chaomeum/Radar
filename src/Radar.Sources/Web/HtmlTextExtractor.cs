using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Radar.Sources.Web;

/// <summary>
/// The readable text of a news page: one line per paragraph or block, without scripts, menus, forms or the header and
/// footer of the site. When the page marks its main content (<c>article</c>, <c>main</c>, <c>role="main"</c> or
/// <c>itemprop="articleBody"</c>) and it holds most of the text, only that content is returned.
/// </summary>
/// <remarks>
/// The tree is walked with an explicit stack, never recursively, so a page nested thousands of levels deep cannot
/// overflow the stack of the worker.
/// </remarks>
public static partial class HtmlTextExtractor
{
    private const int MaxCandidates = 10;
    private const int MinMainContentLength = 200;
    private const double MinMainContentShare = 0.3;

    private static readonly HashSet<string> SkippedElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "noscript", "template", "nav", "aside", "form", "iframe", "svg", "math", "button",
        "select", "textarea", "canvas", "object", "embed", "video", "audio", "picture", "dialog", "head",
    };

    private static readonly HashSet<string> BlockElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "blockquote", "caption", "dd", "details", "div", "dl", "dt", "fieldset", "figcaption",
        "figure", "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "li", "main", "ol", "p", "pre",
        "section", "summary", "table", "tbody", "thead", "tfoot", "tr", "ul",
    };

    public static string ExtractText(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        using var document = new HtmlParser().ParseDocument(html);
        var root = document.Body ?? document.DocumentElement;
        if (root is null)
        {
            return string.Empty;
        }

        var bodyText = TextOf(root, insideArticle: false);
        var mainText = MainContent(root)
            .Select(candidate => TextOf(candidate, insideArticle: IsArticle(candidate)))
            .MaxBy(text => text.Length);
        var minLength = Math.Max(MinMainContentLength, (int)(bodyText.Length * MinMainContentShare));
        return mainText is not null && mainText.Length >= minLength ? mainText : bodyText;
    }

    private static List<IElement> MainContent(IElement root)
    {
        var candidates = new List<IElement>();
        var pending = new Stack<IElement>();
        pending.Push(root);
        while (pending.Count > 0 && candidates.Count < MaxCandidates)
        {
            var element = pending.Pop();
            if (SkippedElements.Contains(element.LocalName))
            {
                continue;
            }

            if (element != root && IsMainContent(element))
            {
                candidates.Add(element);
            }

            var children = element.Children;
            for (var i = children.Length - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }

        return candidates;
    }

    private static string TextOf(IElement root, bool insideArticle)
    {
        var text = new StringBuilder();
        var pending = new Stack<Visit>();
        pending.Push(new Visit(root, insideArticle, Closing: false));
        while (pending.Count > 0)
        {
            var visit = pending.Pop();
            if (visit.Closing)
            {
                text.Append('\n');
                continue;
            }

            switch (visit.Node)
            {
                case IText node:
                    AppendInline(text, node.Data);
                    break;
                case IElement element:
                    Open(text, pending, element, visit.InsideArticle, element == root);
                    break;
            }
        }

        return Lines(text.ToString());
    }

    private static void Open(StringBuilder text, Stack<Visit> pending, IElement element, bool insideArticle, bool isRoot)
    {
        var name = element.LocalName;
        if (!isRoot && (SkippedElements.Contains(name) || (!insideArticle && name is "header" or "footer")))
        {
            return;
        }

        if (name == "br")
        {
            text.Append('\n');
            return;
        }

        if (name is "td" or "th")
        {
            text.Append(' ');
        }

        var isBlock = BlockElements.Contains(name);
        if (isBlock)
        {
            text.Append('\n');
            pending.Push(new Visit(element, insideArticle, Closing: true));
        }

        var childrenInsideArticle = insideArticle || IsArticle(element);
        var children = element.ChildNodes;
        for (var i = children.Length - 1; i >= 0; i--)
        {
            pending.Push(new Visit(children[i], childrenInsideArticle, Closing: false));
        }
    }

    // The line breaks of the source are not breaks of the page: a paragraph wrapped in the HTML stays one line.
    private static void AppendInline(StringBuilder text, string data)
    {
        foreach (var character in data)
        {
            text.Append(character is '\r' or '\n' or '\t' or '\f' ? ' ' : character);
        }
    }

    private static string Lines(string text)
    {
        var lines = text
            .Split('\n')
            .Select(line => Whitespace().Replace(line, " ").Trim())
            .Where(line => line.Length > 0);
        return string.Join('\n', lines);
    }

    private static bool IsArticle(IElement element) =>
        element.LocalName == "article"
        || string.Equals(element.GetAttribute("itemprop"), "articleBody", StringComparison.OrdinalIgnoreCase);

    private static bool IsMainContent(IElement element) =>
        IsArticle(element)
        || element.LocalName == "main"
        || string.Equals(element.GetAttribute("role"), "main", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private readonly record struct Visit(INode Node, bool InsideArticle, bool Closing);
}
