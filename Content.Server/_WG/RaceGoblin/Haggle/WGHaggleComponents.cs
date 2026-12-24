namespace Content.Server._WG.RaceGoblin.Haggle;

/// <summary>Argues with shopkeepers about the price.</summary>
[RegisterComponent]
public sealed partial class WGHagglerComponent : Component
{
    /// <summary>Goods with one of these components are never cheaper, and neither is a basket with one in it.</summary>
    [DataField]
    public HashSet<string> Barred = new();
}

/// <summary>
/// A shopkeeper someone has haggled with, and what they made of each customer. It stays with the shopkeeper for as long as
/// they are there, whatever the customer does.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGHaggleShopComponent : Component
{
    /// <summary>What the shopkeeper remembers of each player.</summary>
    [ViewVariables]
    public Dictionary<string, WGHaggleRecord> Records = new();

    /// <summary>The haggling under way with the customer at the counter.</summary>
    [ViewVariables]
    public WGHaggleRound? Round;
}

/// <summary>One player with one shopkeeper.</summary>
public sealed class WGHaggleRecord
{
    /// <summary>When the shopkeeper will hear them again.</summary>
    [ViewVariables]
    public TimeSpan NextTry;

    /// <summary>Percent off the next purchase, or 0 with no deal.</summary>
    [ViewVariables]
    public int Percent;

    /// <summary>When the deal is forgotten.</summary>
    [ViewVariables]
    public TimeSpan DealUntil;

    /// <summary>Until when the shopkeeper is annoyed and charges more.</summary>
    [ViewVariables]
    public TimeSpan AnnoyedUntil;
}

/// <summary>Where a haggling stands.</summary>
public sealed class WGHaggleRound
{
    [ViewVariables]
    public EntityUid Customer;

    /// <summary>The percent they asked for, or 0 while the shopkeeper waits to hear it.</summary>
    [ViewVariables]
    public int Asked;

    /// <summary>Which of the shopkeeper's offers is on the table, from 1.</summary>
    [ViewVariables]
    public int Number;
}
