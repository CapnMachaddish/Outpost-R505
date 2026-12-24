using Content.Shared.Alert;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.HeldBreath;

/// <summary>
/// A body that can go without the air around it for a while. How long, what refills it and what uses it up faster are
/// set for each race.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGHeldBreathComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionHoldBreath";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>Shows how long the breath lasts. A click lets it go.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGHeldBreath";

    /// <summary>The longest a breath lasts, in seconds.</summary>
    [DataField]
    public float Capacity = 60f;

    [DataField]
    public WGBreathRefill Refill = WGBreathRefill.Air;

    /// <summary>Seconds of held breath gained for each second of good air breathed. Only for <see cref="WGBreathRefill.Air"/>.</summary>
    [DataField]
    public float RefillRate = 1f;

    /// <summary>
    /// A gas that makes up less than this share of the air is left out when the air is judged good or bad, as a room is
    /// never quite rid of one. Only for <see cref="WGBreathRefill.Air"/>.
    /// </summary>
    [DataField]
    public float IgnoredTraces;

    /// <summary>The share of <see cref="Capacity"/> there has to be before the breath can be held. 1 needs a full one.</summary>
    [DataField]
    public float NeededShare = 0.05f;

    /// <summary>How many times faster running uses the breath up.</summary>
    [DataField]
    public float RunningDrain = 1f;

    /// <summary>
    /// Whether the body breathes from what it holds, and gets over a lack of air meanwhile. Otherwise its breathing only stops.
    /// </summary>
    [DataField]
    public bool Breathes;

    /// <summary>The least time between two uses, from the start of the first.</summary>
    [DataField]
    public TimeSpan Wait;

    [DataField]
    public LocId Started = "wg-held-breath-started";

    [DataField]
    public LocId LetGo = "wg-held-breath-let-go";

    [DataField]
    public LocId RanOut = "wg-held-breath-ran-out";

    /// <summary>What a body with too little to hold is told.</summary>
    [DataField]
    public LocId TooLittle = "wg-held-breath-too-little";

    /// <summary>Seconds of breath in store. While it is held, <see cref="EmptyAt"/> counts instead.</summary>
    [DataField]
    public float Store;

    [ViewVariables]
    public bool Holding;

    [ViewVariables, AutoPausedField]
    public TimeSpan EmptyAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;

    [ViewVariables, AutoPausedField]
    public TimeSpan LastTick;

    [ViewVariables, AutoPausedField]
    public TimeSpan LastBreath;
}

/// <summary>What a held breath comes from.</summary>
public enum WGBreathRefill : byte
{
    /// <summary>Breathing air that is good for the body, over time.</summary>
    Air,

    /// <summary>The water on a soaked body, all at once. The body dries as it is used.</summary>
    Soaking,
}

/// <summary>Raised on a body that begins to hold its breath.</summary>
[ByRefEvent]
public readonly record struct WGBreathHeldEvent;

/// <summary>Raised on a body that breathes again, by choice or because it had to.</summary>
[ByRefEvent]
public readonly record struct WGBreathReleasedEvent(bool RanOut);
