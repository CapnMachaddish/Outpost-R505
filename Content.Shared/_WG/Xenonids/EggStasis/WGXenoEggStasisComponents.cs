using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.EggStasis;

/// <summary>An empty stasis case: used on a dormant egg, it seals the egg in and becomes <see cref="Sealed"/>.</summary>
[RegisterComponent]
public sealed partial class WGXenoEggStasisCaseComponent : Component
{
    [DataField]
    public EntProtoId Sealed = "WGXenoEggStasisCaseSealed";

    [DataField]
    public TimeSpan SealTime = TimeSpan.FromSeconds(4);
}

/// <summary>
/// A stasis case holding a live egg. It draws on its power cell every second; once the cell can't pay, the egg wakes
/// and hatches after <see cref="Grace"/> unless power comes back. Breaking the seal hatches it at once.
/// </summary>
[RegisterComponent]
public sealed partial class WGXenoEggStasisComponent : Component
{
    /// <summary>What hatches: the sealed egg's own parasite.</summary>
    [DataField]
    public EntProtoId Parasite = "CMXenoParasite";

    /// <summary>The empty case left behind.</summary>
    [DataField]
    public EntProtoId Empty = "WGXenoEggStasisCase";

    /// <summary>Charge drawn per second; a medium cell lasts about 20 minutes.</summary>
    [DataField]
    public float DrawRate = 0.6f;

    [DataField]
    public TimeSpan Grace = TimeSpan.FromSeconds(30);

    /// <summary>When the egg hatches, set while the case has no power.</summary>
    [ViewVariables]
    public TimeSpan? HatchAt;

    [ViewVariables]
    public TimeSpan NextDraw;
}

[Serializable, NetSerializable]
public sealed partial class WGXenoEggSealDoAfterEvent : SimpleDoAfterEvent;
