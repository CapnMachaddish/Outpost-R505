using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Sentries;

/// <summary>
/// A list of ID cards and jobs a deployed sentry spares, kept by the people who were beside it when it was set down.
/// </summary>
[RegisterComponent]
public sealed partial class WGSentryListComponent : Component
{
    /// <summary>ID cards whose wearers it spares.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Cards = new();

    /// <summary>Jobs it spares, as the icon an ID card shows.</summary>
    [ViewVariables]
    public readonly HashSet<ProtoId<JobIconPrototype>> Jobs = new();

    /// <summary>Who it is sparing now because of the list, so they can be dropped once they no longer match it.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Spared = new();

    /// <summary>How far off, in metres, it reads IDs: past the range it shoots at.</summary>
    [DataField]
    public float ReadRange = 25f;

    [ViewVariables]
    public TimeSpan NextRead;
}
