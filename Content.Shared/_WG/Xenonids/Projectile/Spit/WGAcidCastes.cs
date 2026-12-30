using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Xenonids.Projectile.Spit;

public sealed partial class WGStoreAcidEvent : InstantActionEvent;
public sealed partial class WGCorrosiveSpitEvent : WorldTargetActionEvent;
public sealed partial class WGAcidBlobEvent : WorldTargetActionEvent;
public sealed partial class WGEnzymaticBreathEvent : WorldTargetActionEvent;
public sealed partial class WGAcidBarrageEvent : WorldTargetActionEvent;
public sealed partial class WGOozingWoundsEvent : InstantActionEvent;
public sealed partial class WGCatalyzeEvent : InstantActionEvent;
public sealed partial class WGDrainingBiteEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGBarrageDoAfter : SimpleDoAfterEvent
{
    [DataField] public new NetCoordinates Target;

    public WGBarrageDoAfter(NetCoordinates target)
    {
        Target = target;
    }
}

/// <summary>Acid reserves exchange armor for consecutive shots.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGDissolverComponent : Component
{
    [DataField, AutoNetworkedField] public int Charges;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan NextSpit;
}

/// <summary>Pressure is gained in combat and consumed by Catalyze.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGDespoilerComponent : Component
{
    [DataField] public int Pressure;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan LastGain = TimeSpan.FromSeconds(-1);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EmpoweredUntil;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class WGAcidPayloadComponent : Component
{
    [DataField] public bool Toxin;
    [DataField] public bool Barrage;
    [DataField] public bool Catalyzed;
    [DataField] public bool Splash;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class WGParatoxinClawsComponent : Component;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGParatoxinComponent : Component
{
    [DataField] public int Stacks;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}
