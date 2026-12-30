namespace Content.Server._WG.Traders;

/// <summary>What a piece of possible litter is.</summary>
public enum TraderLitterKind : byte
{
    Receipt,
    NpcCard,
    NpcPda,
}

/// <summary>
/// Marks a trader's receipt, or an ID card or PDA made for an NPC, so <see cref="TraderLitterSystem"/> can clear it once
/// it is left lying.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(TraderLitterSystem))]
public sealed partial class TraderLitterComponent : Component
{
    [ViewVariables]
    public TraderLitterKind Kind;

    /// <summary>The NPC a card or PDA was made for. A player who takes over the body keeps them.</summary>
    [ViewVariables]
    public EntityUid? Wearer;

    /// <summary>When it was last put down, brought to a trader or, for a card elsewhere, seen by a player.</summary>
    [ViewVariables]
    public TimeSpan LooseSince;

    /// <summary>The trader it lies by.</summary>
    [ViewVariables]
    public EntityUid? Trader;

    /// <summary>Whether a trader has already said he will throw it away.</summary>
    [ViewVariables]
    public bool Warned;

    /// <summary>Whether <see cref="IssuedName"/> and <see cref="IssuedJob"/> have been noted.</summary>
    [ViewVariables]
    public bool Issued;

    /// <summary>The name on the card when it first came off the NPC. Another one means a player has made it theirs.</summary>
    [ViewVariables]
    public string? IssuedName;

    /// <summary>The job title on the card when it first came off the NPC.</summary>
    [ViewVariables]
    public string? IssuedJob;

    /// <summary>What a PDA held when it was made. Anything else in it is somebody's.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Stock = new();
}
