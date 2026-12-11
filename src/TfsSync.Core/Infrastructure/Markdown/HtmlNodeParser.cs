namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Builds a tolerant HTML node tree from a normalized document.
/// </summary>
internal static class HtmlNodeParser
{
    internal static HtmlElement Parse(string html)
    {
        HtmlElement root = new("#root");
        List<HtmlElement> stack = [root];
        int index = 0;
        int textStart = 0;
        string? skipTag = null;
        int skipDepth = 0;

        while (index < html.Length)
        {
            if (html[index] != '<')
            {
                index++;
                continue;
            }

            if (!HtmlTokenizer.TryReadTag(html, index, out HtmlTag tag, out int tagEnd))
            {
                index++;
                continue;
            }

            AppendText(stack, html, textStart, index, skipTag is not null);

            if (tag.IsMarkup)
            {
                index = tagEnd;
                textStart = index;
                continue;
            }

            if (skipTag is not null)
            {
                if (HtmlTagSets.IsTag(tag.Name, skipTag))
                {
                    if (tag.IsEnd)
                    {
                        skipDepth--;
                        if (skipDepth == 0)
                        {
                            skipTag = null;
                        }
                    }
                    else if (!tag.SelfClosing)
                    {
                        skipDepth++;
                    }
                }

                index = tagEnd;
                textStart = index;
                continue;
            }

            if (tag.IsEnd)
            {
                CloseElement(stack, tag.Name);
            }
            else if (HtmlTagSets.SkippedTags.Contains(tag.Name))
            {
                if (!tag.SelfClosing && !HtmlTagSets.VoidTags.Contains(tag.Name))
                {
                    skipTag = tag.Name;
                    skipDepth = 1;
                }
            }
            else
            {
                if (HtmlTagSets.IsTag(tag.Name, "li"))
                {
                    CloseImpliedListItem(stack);
                }

                HtmlElement element = new(tag.Name, tag.Attributes);
                stack[^1].Children.Add(element);
                if (!tag.SelfClosing && !HtmlTagSets.VoidTags.Contains(tag.Name))
                {
                    stack.Add(element);
                }
            }

            index = tagEnd;
            textStart = index;
        }

        AppendText(stack, html, textStart, html.Length, skipTag is not null);
        return root;
    }

    private static void AppendText(List<HtmlElement> stack, string html, int start, int end, bool skipping)
    {
        if (skipping || end <= start)
        {
            return;
        }

        stack[^1].Children.Add(new HtmlText(html[start..end]));
    }

    private static void CloseElement(List<HtmlElement> stack, string name)
    {
        for (int i = stack.Count - 1; i > 0; i--)
        {
            if (HtmlTagSets.IsTag(stack[i].TagName, name))
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
    }

    private static void CloseImpliedListItem(List<HtmlElement> stack)
    {
        for (int i = stack.Count - 1; i > 0; i--)
        {
            string tag = stack[i].TagName;
            if (HtmlTagSets.IsTag(tag, "ul") || HtmlTagSets.IsTag(tag, "ol"))
            {
                return;
            }

            if (HtmlTagSets.IsTag(tag, "li"))
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
    }
}
