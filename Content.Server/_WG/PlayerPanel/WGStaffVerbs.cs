using System.Globalization;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Server._WG.PlayerPanel;

/// <summary>
/// Raised on the server right before a staff member's verb from one of the staff's categories runs, while they and the
/// target are still who they were.
/// </summary>
public sealed class WGStaffVerbEvent(ICommonSession staff, EntityUid target, Verb verb) : EntityEventArgs
{
    public readonly ICommonSession Staff = staff;
    public readonly EntityUid Target = target;
    public readonly Verb Verb = verb;
}

/// <summary>Which verbs are staff's, and what they are called.</summary>
public static class WGStaffVerbs
{
    /// <summary>The staff categories, in the order the Tools tab lists them.</summary>
    public static readonly VerbCategory[] Categories =
        { VerbCategory.Admin, VerbCategory.Tricks, VerbCategory.Antag, VerbCategory.Smite, VerbCategory.Debug };

    /// <summary>
    /// Verbs outside the smites that hurt the player or lose something for good, by their text or its key. The panel asks
    /// before them; in the right-click menu they still run at once.
    /// </summary>
    public static readonly string[] Harmful =
    {
        "Send to test arena",
        "Grant All Access",
        "Revoke All Access",
        "Drain Battery",
        "Snap Joints",
        "strip-all-verb-get-data-text",
        "wg-admin-verbs-offer-to-ghosts",
    };

    /// <summary>The staff category a verb belongs to, through any category it is nested in; null for everybody's verbs.</summary>
    public static VerbCategory? CategoryOf(Verb verb)
    {
        for (var category = verb.Category; category != null; category = category.Parent)
        {
            if (Array.IndexOf(Categories, category) >= 0)
                return category;
        }

        return null;
    }

    /// <summary>
    /// A verb's name in Title Case. Smites are written in lower case for the console, and a few have the key of their
    /// name in its place.
    /// </summary>
    public static string NameOf(Verb verb)
    {
        var name = IoCManager.Resolve<ILocalizationManager>().TryGetString(verb.Text, out var found) ? found : verb.Text;
        return name.Length > 0 && !char.IsUpper(name[0]) ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name) : name;
    }

    /// <summary>Whether a verb hurts or can't be taken back, so it asks first.</summary>
    public static bool Warns(Verb verb)
    {
        // Making somebody an antagonist can't be taken back by another press either.
        var category = CategoryOf(verb);
        if (verb.ConfirmationPopup || category == VerbCategory.Smite || category == VerbCategory.Antag)
            return true;

        var loc = IoCManager.Resolve<ILocalizationManager>();
        foreach (var harmful in Harmful)
        {
            if (verb.Text == harmful || loc.TryGetString(harmful, out var text) && verb.Text == text)
                return true;
        }

        return false;
    }
}
