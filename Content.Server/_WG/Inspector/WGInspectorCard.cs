using System.Globalization;
using Content.Shared._WG.Inspector;

namespace Content.Server._WG.Inspector;

/// <summary>What a card's action did.</summary>
/// <param name="Ok">Whether it worked.</param>
/// <param name="Text">What to tell the sender, localized.</param>
/// <param name="Old">What it was before, for the log and the history.</param>
/// <param name="New">What it is now.</param>
/// <param name="Undo">Puts it back and says whether that worked; null if nothing can.</param>
public readonly record struct WGInspectorCardOutcome(bool Ok, string Text, string Old = "", string New = "", Func<bool>? Undo = null);

/// <summary>
/// Shows a component readably in the Inspector, with actions that go through the system in charge of it. A class that
/// extends this is found by itself: a module adds a card in its own folder and touches nothing here. The Inspector has
/// checked the sender's flags and that the entity has the component before a card is asked anything, and it writes the
/// log and the history.
/// </summary>
public abstract partial class WGInspectorCard
{
    [Dependency] protected IEntityManager Entities = default!;

    /// <summary>The registered name of the component the card is for. There is one card for each.</summary>
    public abstract string Component { get; }

    /// <summary>The key of the card's title.</summary>
    public abstract string Title { get; }

    /// <summary>Adds the card's lines for an entity.</summary>
    public abstract void Fill(EntityUid uid, List<WGInspectorCardLine> lines);

    /// <summary>
    /// Runs the action of one of the card's buttons. Only buttons that <see cref="Fill"/> gives right now get here.
    /// </summary>
    public abstract WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request);

    protected T Sys<T>() where T : IEntitySystem
    {
        return Entities.System<T>();
    }

    protected static WGInspectorCardOutcome Refuse(string message, params (string, object)[] arguments)
    {
        return new WGInspectorCardOutcome(false, Loc.GetString(message, arguments));
    }

    /// <summary>A button, with the key of its label and a Font Awesome icon.</summary>
    protected static WGInspectorCardButton Button(string action, string target, string label, string icon)
    {
        return new WGInspectorCardButton { Action = action, Target = target, Label = Loc.GetString(label), Icon = icon };
    }

    /// <summary>Reads the number typed beside a button.</summary>
    protected static bool TryNumber(string text, out float number)
    {
        return float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
    }

    /// <summary>A number as it is typed, for a button's field.</summary>
    protected static string Number(float number)
    {
        return number.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>A number as it is read, with its thousands apart.</summary>
    protected static string Shown(float number)
    {
        return number.ToString("#,0.##", CultureInfo.InvariantCulture);
    }
}
