using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace TfsSync.Core.Application.Html;

/// <summary>
/// Default <see cref="IHtmlTransformer"/> that strips unsafe markup and applies compact TFS-friendly styles.
/// </summary>
public sealed partial class HtmlTransformer : IHtmlTransformer
{
    private const string WrapperClass = "tfs-description-content";
    private const int MaxSanitizeIterations = 16;

    private static readonly FrozenDictionary<string, string> InlineStyles =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["table"] = "border-collapse:collapse;margin:0.5em 0;",
            ["th"] = "border:1px solid #d0d7de;padding:4px 8px;background-color:#f6f8fa;text-align:left;",
            ["td"] = "border:1px solid #d0d7de;padding:4px 8px;vertical-align:top;",
            ["pre"] = "background-color:#f6f8fa;border:1px solid #d0d7de;padding:8px;overflow-x:auto;",
            ["code"] = "font-family:Consolas,'Courier New',monospace;font-size:90%;background-color:#f6f8fa;padding:1px 4px;",
            ["blockquote"] = "border-left:4px solid #d0d7de;margin:0.5em 0;padding:0 12px;color:#57606a;",
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public string Transform(string html, HtmlStyleProfile profile)
    {
        ArgumentNullException.ThrowIfNull(html);

        string sanitized = Sanitize(html);
        if (sanitized.Length == 0)
        {
            return string.Empty;
        }

        if (profile == HtmlStyleProfile.Plain)
        {
            return sanitized;
        }

        string content = profile == HtmlStyleProfile.InlineStyled
            ? ApplyInlineStyles(sanitized)
            : sanitized;

        return $"<div class=\"{WrapperClass}\">\n{content}</div>";
    }

    private static string Sanitize(string html)
    {
        // Nested or recombined openers such as `<scr<script></script>ipt>` only become a real
        // <script> after one removal pass, so iterate until the output stabilizes.
        string result = html;
        for (int iteration = 0; iteration < MaxSanitizeIterations; iteration++)
        {
            string next = StripUnsafeElements(result);
            if (string.Equals(next, result, StringComparison.Ordinal))
            {
                break;
            }

            result = next;
        }

        return SanitizeTagAttributes(result);
    }

    private static string StripUnsafeElements(string html)
    {
        // Remove unsafe elements first, then any leftover opener (self-closing or unclosed) to end of input.
        string result = ScriptElementRegex().Replace(html, string.Empty);
        result = StyleElementRegex().Replace(result, string.Empty);
        result = EmbeddedElementRegex().Replace(result, string.Empty);
        result = SelfClosingScriptRegex().Replace(result, string.Empty);
        result = SelfClosingStyleRegex().Replace(result, string.Empty);
        result = UnclosedScriptRegex().Replace(result, string.Empty);
        result = UnclosedStyleRegex().Replace(result, string.Empty);
        result = UnclosedEmbeddedRegex().Replace(result, string.Empty);
        return EmbeddedTagRegex().Replace(result, string.Empty);
    }

    // Attributes are only removed inside real tags, so text such as `onError=retry` inside prose,
    // <code>, or <pre> is never altered.
    private static string SanitizeTagAttributes(string html) =>
        HtmlTagRegex().Replace(html, static match => SanitizeTag(match.Value));

    private static string SanitizeTag(string tag)
    {
        string result = EventHandlerAttributeRegex().Replace(tag, string.Empty);
        return UrlAttributeRegex().Replace(
            result,
            static match => IsDangerousUrl(match.Groups["value"].Value) ? string.Empty : match.Value);
    }

    // Entity-decoded schemes and embedded whitespace/control characters are normalized so
    // `&#106;avascript:` and `java\nscript:` are treated like `javascript:`.
    private static bool IsDangerousUrl(string rawValue)
    {
        StringBuilder normalized = new(rawValue.Length);
        foreach (char character in WebUtility.HtmlDecode(rawValue))
        {
            if (character <= '\u001F' || character == '\u007F' || char.IsWhiteSpace(character))
            {
                continue;
            }

            normalized.Append(character);
        }

        string value = normalized.ToString();
        return value.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("vbscript:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase);
    }

    private static string ApplyInlineStyles(string html)
    {
        string styled = TagRegex().Replace(html, static match =>
            ApplyTagStyle(match, match.Groups["tag"].Value));

        // Code blocks rendered as <pre><code> already inherit the block style; adding the inline
        // code background and padding would paint a second box inside the block.
        return CodeTagRegex().Replace(styled, static match =>
            match.Groups["tag"].Success ? ApplyTagStyle(match, "code") : match.Value);
    }

    private static string ApplyTagStyle(Match match, string tag)
    {
        if (!InlineStyles.TryGetValue(tag, out string? style))
        {
            return match.Value;
        }

        string attributes = MergeStyleAttribute(match.Groups["attributes"].Value, style);
        return $"<{tag}{attributes}>";
    }

    private static string MergeStyleAttribute(string attributes, string style)
    {
        Match existing = StyleAttributeRegex().Match(attributes);
        if (!existing.Success)
        {
            return $"{attributes} style=\"{style}\"";
        }

        Group value = existing.Groups["value"];
        string merged = AppendMissingDeclarations(style, value.Value);
        if (merged.Length == 0)
        {
            return attributes;
        }

        string separator = value.Length == 0 || value.Value.EndsWith(';') ? string.Empty : ";";
        int insertion = value.Index + value.Length;
        return attributes[..insertion] + separator + merged + attributes[insertion..];
    }

    private static string AppendMissingDeclarations(string style, string existingStyle)
    {
        HashSet<string> existingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string declaration in existingStyle.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = declaration.IndexOf(':');
            if (colon > 0)
            {
                existingNames.Add(declaration[..colon].Trim());
            }
        }

        List<string> missing = [];
        foreach (string declaration in style.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = declaration.IndexOf(':');
            string name = colon > 0 ? declaration[..colon].Trim() : declaration;
            if (!existingNames.Contains(name))
            {
                missing.Add(declaration);
            }
        }

        return missing.Count == 0 ? string.Empty : string.Join(';', missing) + ";";
    }

    [GeneratedRegex(@"<script\b[^>]*>.*?</script\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex ScriptElementRegex();

    [GeneratedRegex(@"<style\b[^>]*>.*?</style\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex StyleElementRegex();

    [GeneratedRegex(@"<(?<tag>iframe|object|embed)\b[^>]*>.*?</\k<tag>\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex EmbeddedElementRegex();

    [GeneratedRegex(@"<script\b[^>]*/\s*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SelfClosingScriptRegex();

    [GeneratedRegex(@"<style\b[^>]*/\s*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SelfClosingStyleRegex();

    [GeneratedRegex(@"<script\b[^>]*>.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex UnclosedScriptRegex();

    [GeneratedRegex(@"<style\b[^>]*>.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex UnclosedStyleRegex();

    [GeneratedRegex(@"<(?:iframe|object)\b[^>]*>.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex UnclosedEmbeddedRegex();

    [GeneratedRegex(@"<(?:iframe|object|embed)\b[^>]*/?>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex EmbeddedTagRegex();

    [GeneratedRegex(@"</?[a-zA-Z](?:""[^""]*""|'[^']*'|[^"">])*>", RegexOptions.Singleline, 1000)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(
        @"[\s/]+on[a-z]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)",
        RegexOptions.IgnoreCase,
        1000)]
    private static partial Regex EventHandlerAttributeRegex();

    [GeneratedRegex(
        @"[\s/]+(?:href|src|action|formaction|xlink:href)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+))",
        RegexOptions.IgnoreCase,
        1000)]
    private static partial Regex UrlAttributeRegex();

    [GeneratedRegex(@"<(?<tag>table|th|td|pre|blockquote)(?=[\s/>])(?<attributes>(?:\s[^>]*)?)>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"<pre\b[^>]*>.*?</pre\s*>|<(?<tag>code)(?=[\s/>])(?<attributes>(?:\s[^>]*)?)>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex CodeTagRegex();

    [GeneratedRegex(@"style\s*=\s*(?<quote>[""'])(?<value>[^""']*)\k<quote>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex StyleAttributeRegex();
}
