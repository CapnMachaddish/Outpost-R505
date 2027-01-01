using Robust.Shared.Utility;

namespace Content.Shared._WG.MarkupTags;

/// <summary>Tidies the tags of text a player typed before it is shown as markup.</summary>
public static class WGMarkupTags
{
    /// <summary>The heading tag, which only opens anything with a level, as in <c>[head=2]</c>.</summary>
    private const string Heading = "head";

    /// <summary>
    /// The message without closing tags that close nothing: each needs an opening tag of the same name before it that
    /// isn't closed yet. The rest stays as it was, and a message with nothing to drop is returned as it is.
    /// </summary>
    public static FormattedMessage DropStrayClosings(this FormattedMessage message)
    {
        Dictionary<string, int>? open = null;
        FormattedMessage? result = null;
        for (var i = 0; i < message.Count; i++)
        {
            var node = message[i];
            if (node.Name is { } name)
            {
                open ??= new Dictionary<string, int>();
                var count = open.GetValueOrDefault(name);
                if (!node.Closing)
                {
                    if (Opens(node))
                        open[name] = count + 1;
                }
                else if (count > 0)
                {
                    open[name] = count - 1;
                }
                else
                {
                    result ??= Before(message, i);
                    continue;
                }
            }

            result?.PushTag(node);
        }

        return result ?? message;
    }

    private static bool Opens(MarkupNode node)
    {
        return node.Name != Heading || node.Value.LongValue != null;
    }

    private static FormattedMessage Before(FormattedMessage message, int end)
    {
        var copy = new FormattedMessage(message.Count);
        for (var i = 0; i < end; i++)
        {
            copy.PushTag(message[i]);
        }

        return copy;
    }
}
