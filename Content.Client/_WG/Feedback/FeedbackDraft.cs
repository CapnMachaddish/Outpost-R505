using System.Globalization;
using System.Text;
using Content.Shared._WG.Feedback;

namespace Content.Client._WG.Feedback;

/// <summary>What the player has filled in on the form.</summary>
public sealed record FeedbackForm(
    FeedbackKind Kind,
    FeedbackWhen When,
    FeedbackSeverity Severity,
    string Category,
    string Title,
    string Description,
    string Steps,
    string Expected)
{
    /// <summary>Whether the player has written anything.</summary>
    public bool HasText => Title.Length + Description.Length + Steps.Length + Expected.Length > 0;
}

/// <summary>
/// A form that hasn't been sent, as it is kept on the player's disk.
/// </summary>
/// <param name="Moment">The <see cref="FeedbackOpenEvent"/> it was opened with.</param>
/// <param name="Opened">When that was.</param>
/// <param name="Key">The <see cref="FeedbackSubmitEvent.Key"/> it is sent with.</param>
public sealed record FeedbackDraft(FeedbackForm Form, Guid Moment, DateTime Opened, Guid Key)
{
    /// <summary>Largest file that is read back: far more than anybody writes, since text over a report's limit is kept whole for the player to cut down.</summary>
    public const int MaxBytes = 8 * 1024 * 1024;

    private const string Header = "wg-feedback-draft 1";
    private const string Footer = "end";

    /// <summary>The draft as text: a name and a value on each line.</summary>
    public string Encode()
    {
        var invariant = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(Header).Append('\n');
        Write(text, "moment", Moment.ToString());
        Write(text, "opened", Opened.Ticks.ToString(invariant));
        Write(text, "key", Key.ToString());
        Write(text, "kind", ((int) Form.Kind).ToString(invariant));
        Write(text, "when", ((int) Form.When).ToString(invariant));
        Write(text, "severity", ((int) Form.Severity).ToString(invariant));
        Write(text, "category", Form.Category);
        Write(text, "title", Form.Title);
        Write(text, "description", Form.Description);
        Write(text, "steps", Form.Steps);
        Write(text, "expected", Form.Expected);
        return text.Append(Footer).ToString();
    }

    /// <summary>Reads a draft back. Null when it is damaged, cut short or from another version of the game.</summary>
    public static FeedbackDraft? Decode(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length < 2 || lines[0] != Header || lines[lines.Length - 1] != Footer)
            return null;

        var values = new Dictionary<string, string>();
        for (var i = 1; i < lines.Length - 1; i++)
        {
            var split = lines[i].IndexOf('=');
            if (split < 0)
                return null;

            values[lines[i].Substring(0, split)] = Unescape(lines[i].Substring(split + 1));
        }

        if (!Guid.TryParse(values.GetValueOrDefault("moment"), out var moment)
            || !Guid.TryParse(values.GetValueOrDefault("key"), out var key)
            || !long.TryParse(values.GetValueOrDefault("opened"), NumberStyles.None, CultureInfo.InvariantCulture, out var opened)
            || opened > DateTime.MaxValue.Ticks
            || !TryNumber(values, "kind", out var kind) || kind is not ((byte) FeedbackKind.Bug or (byte) FeedbackKind.Suggestion)
            || !TryNumber(values, "when", out var when) || !Enum.IsDefined((FeedbackWhen) when)
            || !TryNumber(values, "severity", out var severity) || !Enum.IsDefined((FeedbackSeverity) severity)
            || !values.TryGetValue("category", out var category) || Array.IndexOf(FeedbackRules.Categories, category) < 0
            || !values.TryGetValue("title", out var title) || title.Length > FeedbackRules.MaxTitle
            || !values.TryGetValue("description", out var description)
            || !values.TryGetValue("steps", out var steps)
            || !values.TryGetValue("expected", out var expected))
        {
            return null;
        }

        var form = new FeedbackForm((FeedbackKind) kind, (FeedbackWhen) when, (FeedbackSeverity) severity, category, title,
            description, steps, expected);
        return new FeedbackDraft(form, moment, new DateTime(opened, DateTimeKind.Utc), key);
    }

    private static void Write(StringBuilder text, string name, string value)
    {
        text.Append(name).Append('=');
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    text.Append("\\\\");
                    break;
                case '\n':
                    text.Append("\\n");
                    break;
                case '\r':
                    break;
                default:
                    text.Append(c);
                    break;
            }
        }

        text.Append('\n');
    }

    private static string Unescape(string value)
    {
        var text = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 == value.Length)
            {
                text.Append(value[i]);
                continue;
            }

            i++;
            text.Append(value[i] == 'n' ? '\n' : value[i]);
        }

        return text.ToString();
    }

    private static bool TryNumber(Dictionary<string, string> values, string name, out byte number)
    {
        return byte.TryParse(values.GetValueOrDefault(name), NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}
