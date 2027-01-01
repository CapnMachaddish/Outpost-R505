using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceSkrell.SecondSkin;

/// <summary>Coats oneself, or asks someone else whether they want a coat.</summary>
public sealed partial class WGSkrellSecondSkinActionEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGSkrellSecondSkinDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Someone under a coat of Skrell mucus: blows and cuts land softer, flames die faster and hands slide off, but electricity
/// bites harder.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGSkrellSecondSkinComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The share of each blow or cut it takes.</summary>
    [DataField]
    public float Guard = 0.25f;

    /// <summary>How much more damage it can take before it is used up.</summary>
    [DataField]
    public float Left = 60f;

    /// <summary>What electricity does to its wearer, against bare skin.</summary>
    [DataField]
    public float Shock = 1.5f;
}
