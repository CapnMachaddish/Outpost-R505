using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceTajaran;

/// <summary>One of the fixed signs a caravan scratches for the next. There is no free text.</summary>
[Prototype("wgCaravanSign")]
public sealed partial class WGCaravanSignPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What the sign means, on the menu and to whoever can read it.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Its place on the menu.</summary>
    [DataField]
    public int Order;
}

/// <summary>
/// A wall, rock or door with a sign scratched in it. The sign goes with the surface and is never saved. Clients only learn
/// that there are scratches: every field is the server's, and what a sign says goes out in the examine text of a reader.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGScratchedSurfaceComponent : Component
{
    [ViewVariables]
    public ProtoId<WGCaravanSignPrototype> Sign;

    /// <summary>The maker's clan name, or null if they left the sign unsigned.</summary>
    [ViewVariables]
    public string? Clan;

    /// <summary>The player who made it, for admins only.</summary>
    [ViewVariables]
    public NetUserId? Maker;

    [ViewVariables]
    public TimeSpan MadeAt;

    /// <summary>The maker's list of signs, oldest first, that this one is on.</summary>
    public List<EntityUid>? MakersSigns;
}

/// <summary>Raised on the scratcher when the sign is done.</summary>
[Serializable, NetSerializable]
public sealed partial class WGScratchSignDoAfterEvent : SimpleDoAfterEvent
{
    /// <summary>Which sign. Everyone nearby is sent the do-after, so this stays on the server.</summary>
    [NonSerialized]
    public ProtoId<WGCaravanSignPrototype> Sign;

    /// <summary>The player who started it, who may have left the body by the end. Stays on the server too.</summary>
    [NonSerialized]
    public NetUserId? Maker;

    private WGScratchSignDoAfterEvent()
    {
    }

    public WGScratchSignDoAfterEvent(ProtoId<WGCaravanSignPrototype> sign, NetUserId? maker)
    {
        Sign = sign;
        Maker = maker;
    }
}

/// <summary>Raised on the surface when its sign has been rubbed out or welded over.</summary>
[Serializable, NetSerializable]
public sealed partial class WGRemoveSignDoAfterEvent : SimpleDoAfterEvent;