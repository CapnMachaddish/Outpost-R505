using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.FloorWeld;

/// <summary>Something anchored that is welded to the floor: it can't be rotated, unwrenched or taken apart until the weld is cut.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGFloorWeldComponent : Component;

/// <summary>A welder finished on something's floor weld, making or cutting it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFloorWeldDoAfterEvent : DoAfterEvent
{
    /// <summary>True to make the weld, false to cut it.</summary>
    [DataField]
    public bool Weld;

    private WGFloorWeldDoAfterEvent()
    {
    }

    public WGFloorWeldDoAfterEvent(bool weld)
    {
        Weld = weld;
    }

    public override DoAfterEvent Clone() => this;
}
