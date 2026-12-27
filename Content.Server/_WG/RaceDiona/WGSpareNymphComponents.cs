using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;

namespace Content.Server._WG.RaceDiona;

/// <summary>An extra nymph outside the body it belongs to.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGSpareNymphComponent : Component
{
    /// <summary>The mind it belongs to, or the body if nobody was in it.</summary>
    [ViewVariables]
    public EntityUid Belongs;

    /// <summary>How worn it was when it left the body.</summary>
    [ViewVariables]
    public WGCrowdNymph Was = new();

    /// <summary>Whether it is on its way back, and climbs in by itself when it gets there.</summary>
    [ViewVariables]
    public bool GoingHome;
}

/// <summary>Someone a nymph clings to, holding their bleeding wounds shut.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGNurseNymphSystem))]
public sealed partial class WGNursedComponent : Component
{
    public const string Container = "wg-nurse-nymph";

    [ViewVariables]
    public EntityUid Nymph;

    [ViewVariables]
    public EntityUid Diona;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>The wounds it holds, and how they were dressed before.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, BleedingTreatment> Held = new();
}
