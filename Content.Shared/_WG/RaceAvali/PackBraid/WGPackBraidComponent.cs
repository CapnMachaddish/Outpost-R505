using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceAvali.PackBraid;

/// <summary>Feathers of a pack woven together, to wear. It does nothing but show who belongs.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPackBraidComponent : Component
{
    /// <summary>Everyone in the braid. All of them agreed to be. Known to the server only.</summary>
    [DataField]
    public List<WGBraidStrand> Strands = new();

    [DataField]
    public int MaxStrands = 4;

    [DataField]
    public ProtoId<AlertPrototype> PlaceAlert = "WGPackBraidPlace";

    /// <summary>How long someone has to accept a place.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How close to the braid they stay while they decide.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>How long cutting the braid apart takes.</summary>
    [DataField]
    public TimeSpan CutTime = TimeSpan.FromSeconds(3);

    /// <summary>The feather held out to the braid for each person asked whether theirs may go in.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, EntityUid> Offered = new();
}

/// <summary>One person's part of a braid.</summary>
[DataDefinition]
public sealed partial class WGBraidStrand
{
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public Color Color = Color.White;

    /// <summary>It is a feather. Friends without feathers have a dyed strand instead.</summary>
    [DataField]
    public bool Feather = true;

    /// <summary>Whose it is, for as long as their body is around.</summary>
    [ViewVariables]
    public EntityUid? Owner;
}

/// <summary>
/// A preened feather that still knows whose it is, so that they can be asked before it is woven. It holds no name, isn't
/// saved, and nobody is told.
/// </summary>
[RegisterComponent]
public sealed partial class WGOwnedFeatherComponent : Component
{
    [ViewVariables]
    public EntityUid Donor;
}

/// <summary>Someone about to weave a braid, waiting for the feathers' owners to agree or weaving with those who did.</summary>
[RegisterComponent]
public sealed partial class WGBraidPlanComponent : Component
{
    [ViewVariables]
    public EntityUid Feather;

    [ViewVariables]
    public EntityUid Tie;

    /// <summary>When it goes ahead with whoever has agreed by then or, once weaving, when it has to be over.</summary>
    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public bool Weaving;

    /// <summary>Who hasn't answered yet.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Waiting = new();

    /// <summary>Who agreed, with the name they go by.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, string> Agreed = new();
}

/// <summary>A braid's sprite layers, and the appearance data that colors each.</summary>
[Serializable, NetSerializable]
public enum WGPackBraidLayers : byte
{
    First,
    Second,
    Third,
    Fourth,
}

/// <summary>Raised on a feather when a braid has been woven from the ones around it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWeaveBraidDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a braid when it has been cut apart.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCutBraidDoAfterEvent : SimpleDoAfterEvent;
