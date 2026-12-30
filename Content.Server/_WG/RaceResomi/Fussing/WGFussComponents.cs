using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceResomi.Fussing;

/// <summary>A body that can preen others: brush off their clothes and pick out a small splinter.</summary>
[RegisterComponent]
public sealed partial class WGFusserComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(8);

    /// <summary>How long the same person is left alone afterwards.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(1);

    /// <summary>The one thing it can pick out of a wound.</summary>
    [DataField]
    public EntProtoId Splinter = "WGWolfmedShrapnelFragment";

    /// <summary>A wound this severe or worse is too deep for a beak.</summary>
    [DataField]
    public float DeepWound = 25f;

    /// <summary>Pain of a splinter coming out. Digging with a knife costs 10, and a cut on top.</summary>
    [DataField]
    public float SplinterPain = 7f;

    /// <summary>How long someone looks tidy.</summary>
    [DataField]
    public TimeSpan TidyTime = TimeSpan.FromMinutes(10);

    /// <summary>Whom it fussed over lately, and until when each is left alone.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Recent = new();
}

/// <summary>Someone who was preened, which shows on a close look until they get dirty.</summary>
[RegisterComponent]
public sealed partial class WGTidyComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}
