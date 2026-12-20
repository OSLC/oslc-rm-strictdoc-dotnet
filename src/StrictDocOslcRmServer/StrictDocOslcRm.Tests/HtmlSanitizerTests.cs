using StrictDocOslcRm.Services;

namespace StrictDocOslcRm.Tests;

public class HtmlSanitizerTests
{
    private readonly HtmlSanitizer _sanitizer = new();

    [Test]
    public async Task NullAndEmpty_ReturnEmpty()
    {
        await Assert.That(_sanitizer.Sanitize(null)).IsEqualTo(string.Empty);
        await Assert.That(_sanitizer.Sanitize(string.Empty)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ScriptTag_IsRemovedWithContents()
    {
        var result = _sanitizer.Sanitize("Hello <script>alert(1)</script> world");
        await Assert.That(result).IsEqualTo("Hello  world");
    }

    [Test]
    public async Task EventHandlerAttributes_AreRemoved()
    {
        var result = _sanitizer.Sanitize(
            "<b onclick=\"alert(1)\">bold</b><img src=x onerror=alert(1)>"
        );
        await Assert.That(result).IsEqualTo("<b>bold</b>");
    }

    [Test]
    public async Task JavaScriptHref_IsRemoved()
    {
        var result = _sanitizer.Sanitize("<a href=\"javascript:alert(1)\">x</a>");
        await Assert.That(result).IsEqualTo("<a>x</a>");
    }

    [Test]
    public async Task ObfuscatedJavaScriptHref_IsRemoved()
    {
        var result = _sanitizer.Sanitize("<a href=\"java\tscript:alert(1)\">x</a>");
        await Assert.That(result).IsEqualTo("<a>x</a>");
    }

    [Test]
    public async Task ProtocolRelativeHref_IsRemoved()
    {
        var result = _sanitizer.Sanitize("<a href=\"//evil.example/x\">x</a>");
        await Assert.That(result).IsEqualTo("<a>x</a>");
    }

    [Test]
    public async Task SvgAndEventHandlers_AreRemoved()
    {
        var result = _sanitizer.Sanitize("<svg onload=alert(1)><circle/></svg>text");
        await Assert.That(result).IsEqualTo("text");
    }

    [Test]
    public async Task AnnotationXmlIntegrationPoint_MutationXssIsNeutralized()
    {
        // CVE-2026-54570 (GHSA-pgww-w46g-26qg): mXSS via the annotation-xml HTML integration
        // point. AngleSharp >= 1.5.0 parses this per the HTML5 spec; the sanitizer additionally
        // drops the whole math subtree and encodes all text on output.
        var result = _sanitizer.Sanitize(
            "<math><annotation-xml encoding=\"text/html\"><script>alert(1)</script></annotation-xml></math>"
        );
        await Assert.That(result.Contains("<script", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(result.Contains("onerror", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert
            .That(result.Contains("javascript:", StringComparison.OrdinalIgnoreCase))
            .IsFalse();
        await Assert.That(result.Contains("<math", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(result.Contains("<img", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    [Test]
    public async Task ClassicMutationXssPayload_IsNeutralized()
    {
        var result = _sanitizer.Sanitize(
            "<math><mtext><table><mglyph><style><!--</style><img title=\"--><img src=1 onerror=alert(1)>\">"
        );
        await Assert.That(result.Contains("<script", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(result.Contains("onerror", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(result.Contains("<img", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(result.Contains("<style", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    [Test]
    public async Task IframeAndObject_AreRemovedWithContents()
    {
        var result = _sanitizer.Sanitize(
            "<iframe src=\"https://evil.example\"></iframe><object data=\"x\"></object>ok"
        );
        await Assert.That(result).IsEqualTo("ok");
    }

    [Test]
    public async Task BenignFormatting_IsPreserved()
    {
        var result = _sanitizer.Sanitize("<span>Title with <b>bold</b> and <i>italic</i></span>");
        await Assert
            .That(result)
            .IsEqualTo("<span>Title with <b>bold</b> and <i>italic</i></span>");
    }

    [Test]
    public async Task SafeHrefs_ArePreserved()
    {
        var result = _sanitizer.Sanitize(
            "<a href=\"https://example.com/x\">abs</a><a href=\"/rel/path\">rel</a><a href=\"mailto:a@b.c\">mail</a>"
        );
        await Assert
            .That(result)
            .IsEqualTo(
                "<a href=\"https://example.com/x\">abs</a><a href=\"/rel/path\">rel</a><a href=\"mailto:a@b.c\">mail</a>"
            );
    }

    [Test]
    public async Task EncodedText_RemainsEncoded()
    {
        var result = _sanitizer.Sanitize("Fish &lt;script&gt;Chips&lt;/script&gt; &amp; more");
        await Assert.That(result).IsEqualTo("Fish &lt;script&gt;Chips&lt;/script&gt; &amp; more");
    }

    [Test]
    public async Task UnknownElements_AreUnwrapped()
    {
        var result = _sanitizer.Sanitize("<font color=\"red\">text</font><center>mid</center>");
        await Assert.That(result).IsEqualTo("textmid");
    }

    [Test]
    public async Task Comments_AreDropped()
    {
        var result = _sanitizer.Sanitize("a<!-- comment -->b");
        await Assert.That(result).IsEqualTo("ab");
    }

    [Test]
    public async Task DisallowedAttributes_AreDropped()
    {
        var result = _sanitizer.Sanitize(
            "<p id=\"x\" style=\"color:red\" class=\"keep\" title=\"t\">text</p>"
        );
        await Assert.That(result).IsEqualTo("<p class=\"keep\" title=\"t\">text</p>");
    }
}
