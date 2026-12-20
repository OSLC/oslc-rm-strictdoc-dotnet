using System.Net;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace StrictDocOslcRm.Services;

/// <summary>
/// Sanitizes OSLC RM rich text (rdf:XMLLiteral) such as dcterms:title and dcterms:description
/// to a safe XHTML subset before it is rendered into HTML preview pages.
/// </summary>
public interface IHtmlSanitizer
{
    string Sanitize(string? html);
}

/// <summary>
/// Allowlist sanitizer built on the AngleSharp HTML5 parser. The input is parsed into a DOM
/// (which normalizes mutation-XSS vectors per the HTML5 spec), then re-serialized manually:
/// only allowlisted elements and attributes are emitted, everything else is dropped or unwrapped,
/// and all text and attribute values are HTML-encoded on output.
/// </summary>
public sealed class HtmlSanitizer : IHtmlSanitizer
{
    // Formatting elements that are valid inside the XHTML span/div the OSLC RM spec allows
    // for dcterms:title and dcterms:description.
    private static readonly HashSet<string> AllowedElements = new(StringComparer.Ordinal)
    {
        "a",
        "abbr",
        "b",
        "blockquote",
        "br",
        "code",
        "div",
        "em",
        "i",
        "li",
        "ol",
        "p",
        "pre",
        "s",
        "span",
        "strong",
        "sub",
        "sup",
        "table",
        "tbody",
        "td",
        "th",
        "thead",
        "tr",
        "u",
        "ul",
    };

    // Active or embedding content: dropped together with their contents.
    private static readonly HashSet<string> DropWithContents = new(StringComparer.Ordinal)
    {
        "script",
        "style",
        "iframe",
        "object",
        "embed",
        "applet",
        "svg",
        "math",
        "template",
        "noscript",
        "form",
        "input",
        "button",
        "textarea",
        "select",
        "option",
        "link",
        "meta",
        "base",
        "audio",
        "video",
        "source",
        "track",
        "canvas",
        "frame",
        "frameset",
    };

    private static readonly HashSet<string> AllowedAttributes = new(StringComparer.Ordinal)
    {
        "class",
        "title",
        "href",
        "colspan",
        "rowspan",
    };

    public string Sanitize(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        var document = new HtmlParser().ParseDocument(html);
        var output = new StringBuilder(html.Length);
        if (document.Body is { } body)
        {
            foreach (var node in body.ChildNodes)
            {
                AppendSanitized(node, output);
            }
        }

        return output.ToString();
    }

    private static void AppendSanitized(INode node, StringBuilder output)
    {
        switch (node)
        {
            case IText text:
                output.Append(WebUtility.HtmlEncode(text.Text));
                return;
            case IComment:
                return;
            case IElement element:
                var name = element.LocalName;
                if (DropWithContents.Contains(name))
                {
                    return;
                }

                if (!AllowedElements.Contains(name))
                {
                    // Unknown formatting element: unwrap, keeping its sanitized children.
                    foreach (var child in element.ChildNodes)
                    {
                        AppendSanitized(child, output);
                    }

                    return;
                }

                output.Append('<').Append(name);
                foreach (var attribute in element.Attributes)
                {
                    var attributeName = attribute.Name;
                    if (!AllowedAttributes.Contains(attributeName))
                    {
                        continue;
                    }

                    if (attributeName == "href" && !IsSafeHref(attribute.Value))
                    {
                        continue;
                    }

                    if (
                        attributeName is "colspan" or "rowspan"
                        && !int.TryParse(attribute.Value, out _)
                    )
                    {
                        continue;
                    }

                    output
                        .Append(' ')
                        .Append(attributeName)
                        .Append("=\"")
                        .Append(WebUtility.HtmlEncode(attribute.Value))
                        .Append('"');
                }

                if (name == "br")
                {
                    output.Append("/>");
                    return;
                }

                output.Append('>');
                foreach (var child in element.ChildNodes)
                {
                    AppendSanitized(child, output);
                }

                output.Append("</").Append(name).Append('>');
                return;
        }
    }

    private static bool IsSafeHref(string value)
    {
        // Browsers ignore whitespace and control characters inside URL schemes, so strip them
        // before checking to defeat obfuscation such as "java\tscript:alert(1)".
        var compact = new string(
            value.Trim().Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray()
        );
        if (compact.Length == 0)
        {
            return false;
        }

        if (compact.StartsWith("#", StringComparison.Ordinal))
        {
            return true;
        }

        if (compact.StartsWith("//", StringComparison.Ordinal))
        {
            // Protocol-relative URL: scheme is inherited, treat as unsafe.
            return false;
        }

        if (Uri.TryCreate(compact, UriKind.Absolute, out var uri))
        {
            return uri.Scheme is "http" or "https" or "mailto";
        }

        return Uri.TryCreate(compact, UriKind.Relative, out _);
    }
}
