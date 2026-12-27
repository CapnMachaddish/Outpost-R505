using Content.Shared.Whitelist;

namespace Content.Server._WG.Numob;

/// <summary>
/// The mob takes food it likes from someone's hand and then leaves the feeder be for a while, unless the feeder hurts
/// it. Needs <see cref="MobRulesComponent"/> for the verdict.
/// </summary>
[RegisterComponent]
public sealed partial class MobTameComponent : Component
{
    /// <summary>What it eats from a hand.</summary>
    [DataField(required: true)]
    public EntityWhitelist Food = new();

    /// <summary>How long a feeder is left be after a meal.</summary>
    [DataField]
    public TimeSpan Spare = TimeSpan.FromMinutes(5);

    /// <summary>Feeders, and until when they are left be.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Fed = new();
}
