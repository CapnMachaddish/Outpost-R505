using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Makes pack mobs shadow a hostile from spaced slots and attack together once enough are in place.</summary>
[RegisterComponent]
public sealed partial class MobPackComponent : Component
{
    /// <summary>Pack members of the mob's group that must be in their slots before the pack attacks.</summary>
    [DataField]
    public int MinAllies = 2;

    /// <summary>Distance of each slot from the hostile.</summary>
    [DataField]
    public float ShadowRange = 6f;

    /// <summary>Longest the mob shadows before it attacks. A hit also makes it attack for this long.</summary>
    [DataField]
    public TimeSpan ShadowTime = TimeSpan.FromSeconds(8);

    /// <summary>Degrees between neighbouring slots around the hostile.</summary>
    [DataField]
    public float Spread = 50f;

    /// <summary>Distance from its slot at which the mob counts as in it.</summary>
    [DataField]
    public float SlotTolerance = 1.5f;

    /// <summary>The mob attacks at once when the hostile is this close.</summary>
    [DataField]
    public float CommitRange = 2f;

    /// <summary>
    /// How long the pack holds in its slots, facing the hostile, before it attacks together. Zero attacks at once.
    /// </summary>
    [DataField]
    public TimeSpan Tell;

    /// <summary>When the tell ends, or zero while there is no tell.</summary>
    [ViewVariables]
    public TimeSpan TellUntil;

    /// <summary>The hostile the mob shadows.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>When the mob started shadowing the target.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>The mob has stopped shadowing and attacks.</summary>
    [ViewVariables]
    public bool Committed;

    /// <summary>Result of the last check: the mob is shadowing.</summary>
    [ViewVariables]
    public bool Shadowing;

    /// <summary>The mob stands in its slot.</summary>
    [ViewVariables]
    public bool InSlot;

    /// <summary>Where the mob's slot is.</summary>
    [ViewVariables]
    public EntityCoordinates Slot = EntityCoordinates.Invalid;

    /// <summary>
    /// The pack leader's bearing from the hostile, which the other slots are spaced from, in the frame of the
    /// leader's remembered hostile position so it turns with the ship.
    /// </summary>
    [ViewVariables]
    public Angle Base;

    /// <summary>Whether <see cref="Base"/> has been set for the current target.</summary>
    [ViewVariables]
    public bool HasBase;

    /// <summary>A hit keeps the mob attacking until this time.</summary>
    [ViewVariables]
    public TimeSpan HurtUntil;

    /// <summary>When the mob is next checked.</summary>
    [ViewVariables]
    public TimeSpan NextCheck;
}

/// <summary>Why a pack mob stopped shadowing and attacked, for the decision log.</summary>
public enum MobPackCommit : byte
{
    None,
    Ready,
    Ally,
    Time,
    Close,
    Hurt,
    NoPath,

    /// <summary>Its own module saw an opening and sprang it (<see cref="MobPackSystem.Spring"/>).</summary>
    Opening,
}
