using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>The Plant a cutting action.</summary>
public sealed partial class WGPlantCuttingActionEvent : InstantActionEvent;

/// <summary>Raised on a Diona that has set a cutting in the ground.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPlantCuttingDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Raised on a Diona that has sunk into the ground at one tree, and again when the other has shaken for long enough for it
/// to rise there.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class WGRootTravelDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity From;

    [DataField]
    public NetEntity To;

    /// <summary>Whether the far tree has been shaking.</summary>
    [DataField]
    public bool Rising;

    public WGRootTravelDoAfterEvent(NetEntity from, NetEntity to, bool rising)
    {
        From = from;
        To = to;
        Rising = rising;
    }

    public override DoAfterEvent Clone() => this;
}
