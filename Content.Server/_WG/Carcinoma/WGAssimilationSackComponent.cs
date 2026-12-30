using Content.Shared.EntityTable;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Carcinoma;

/// <summary>
/// Births mobs at a set interval, but only while a living player is near and fewer than <see cref="MaxAlive"/> of its
/// own are alive.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGAssimilationSackComponent : Component
{
    /// <summary>What it births; rolled once for each newborn.</summary>
    [DataField(required: true)]
    public ProtoId<EntityTablePrototype> Table;

    /// <summary>Time between birth attempts.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(4);

    /// <summary>Chance that an attempt births anything.</summary>
    [DataField]
    public float Chance = 0.85f;

    /// <summary>Fewest and most newborns of one attempt.</summary>
    [DataField]
    public Vector2i Count = new(1, 2);

    /// <summary>Births stop while this many of its newborns are alive.</summary>
    [DataField]
    public int MaxAlive = 3;

    /// <summary>A living player must be within this many metres.</summary>
    [DataField]
    public float PlayerRange = 64f;

    /// <summary>When the next attempt is made.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextBirth;

    /// <summary>Its newborns, counted against <see cref="MaxAlive"/> while they live.</summary>
    [ViewVariables]
    public List<EntityUid> Newborns = new();
}
