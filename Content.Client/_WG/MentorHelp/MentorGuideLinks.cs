using System.Linq;
using System.Text.RegularExpressions;
using Content.Client._WG.AHelpTickets;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// Links in Mentor Help: guidebook pages suggested from a question, and the <c>{guide:ENTRYID}</c> and
/// <c>{setting:KEY}</c> tokens askers and Mentors put in their messages, shown as clickable links.
/// </summary>
public static class MentorGuideLinks
{
    /// <summary>The tags a ticket line may hold; the links are the staff ticket panel's own.</summary>
    public static readonly Type[] LineTags = { typeof(BoldTag), typeof(WGGuideLinkTag), typeof(WGSettingLinkTag) };

    private static readonly Regex Token = new(@"\{(guide|setting):([A-Za-z0-9_.\-]+)\}");

    /// <summary>The token that links a guidebook page.</summary>
    public static string TokenFor(string entryId)
    {
        return $"{{guide:{entryId}}}";
    }

    /// <summary>The token that links a setting, by its key in the options window.</summary>
    public static string SettingTokenFor(string key)
    {
        return $"{{setting:{key}}}";
    }

    /// <summary>A wrapping label with the text's tokens as links.</summary>
    public static RichTextLabel Label(string text, IPrototypeManager prototypes, Color? color = null)
    {
        var message = new FormattedMessage();
        AddText(message, text, prototypes);
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(message, LineTags, color);
        return label;
    }

    /// <summary>The text with each token as the page's or setting's name, for where links can't be shown.</summary>
    public static string PlainText(string text, IPrototypeManager prototypes)
    {
        return Token.Replace(text, match =>
        {
            var id = match.Groups[2].Value;
            if (match.Groups[1].Value == "guide")
                return prototypes.TryIndex<GuideEntryPrototype>(id, out var guide) ? $"\"{Loc.GetString(guide.Name)}\"" : match.Value;

            var options = IoCManager.Resolve<IUserInterfaceManager>().GetUIController<OptionsUIController>();
            return options.WgFindSetting(id) is { } setting ? $"\"{setting.Label}\"" : match.Value;
        });
    }

    /// <summary>
    /// Adds text to a message with its tokens turned into links. Unknown pages stay as text; a setting this player's
    /// options window doesn't have says so.
    /// </summary>
    public static void AddText(FormattedMessage message, string text, IPrototypeManager prototypes)
    {
        var last = 0;
        foreach (Match match in Token.Matches(text))
        {
            var id = match.Groups[2].Value;
            var guide = match.Groups[1].Value == "guide";
            if (guide && !prototypes.HasIndex<GuideEntryPrototype>(id))
                continue;

            if (match.Index > last)
                message.AddText(text[last..match.Index]);

            message.PushTag(new MarkupNode(guide ? WGGuideLinkTag.TagName : WGSettingLinkTag.TagName, new MarkupParameter(id), null), selfClosing: true);
            last = match.Index + match.Length;
        }

        if (last < text.Length)
            message.AddText(text[last..]);
    }

    /// <summary>Up to <paramref name="max"/> pages whose names share the most words with a question.</summary>
    public static List<GuideEntryPrototype> Suggest(string question, IPrototypeManager prototypes, int max = 3)
    {
        var words = question.ToLowerInvariant()
            .Split(new[] { ' ', ',', '.', '?', '!', ';', ':', '\'', '"', '(', ')', '/', '-' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 4)
            .Distinct()
            .ToList();

        if (words.Count == 0)
            return new List<GuideEntryPrototype>();

        return prototypes.EnumeratePrototypes<GuideEntryPrototype>()
            .Select(entry => (entry, score: Score(Loc.GetString(entry.Name).ToLowerInvariant(), words)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.entry.Priority)
            .Take(max)
            .Select(x => x.entry)
            .ToList();
    }

    private static int Score(string name, List<string> words)
    {
        var score = 0;
        foreach (var word in words)
        {
            // A word's first four letters are enough: "docking" finds "Docking", "ships" finds "Ship".
            var stem = word[..4];
            if (name.Contains(stem))
                score++;
        }

        return score;
    }
}
