namespace Content.Shared._WG.Traders;

/// <summary>
/// Gives a trader's shop shelves: as many of each item as his vending machines list, which run out, fill up again over some
/// hours, and cost more the emptier they are.
/// </summary>
[RegisterComponent]
public sealed partial class TraderShelfComponent : Component
{
    /// <summary>Hours until an empty shelf is full again.</summary>
    [DataField]
    public float FillHours = 8f;

    /// <summary>How much more the last of an item costs than the first, as a share of its price.</summary>
    [DataField]
    public float Scarce = 0.6f;

    /// <summary>The least share of each item that is there when he opens.</summary>
    [DataField]
    public float StartLeast = 0.5f;

    /// <summary>How much of the next of each item has come in.</summary>
    [ViewVariables]
    public Dictionary<string, float> Coming = new();

    /// <summary>When the shelves were last seen to.</summary>
    [ViewVariables]
    public TimeSpan FilledAt;
}
