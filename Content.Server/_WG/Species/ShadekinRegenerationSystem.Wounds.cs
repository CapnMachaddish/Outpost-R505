using System.Linq;
using Content.Server._WG.Wolfmed.Medical;
using Content.Shared._HL.Traits.Physical;
using Content.Shared._Onyx.Wounds;
using Content.Shared.FixedPoint;

namespace Content.Server._HL.Traits.Physical;

public sealed partial class ShadekinRegenerationSystem
{
    [Dependency] private WolfmedReagentWoundMendSystem _wgWoundMend = default!;

    /// <summary>What the regeneration may mend: only flesh, as for Platelet Factories.</summary>
    private static readonly HashSet<TreatmentCapability> WgMendCapabilities = new() { TreatmentCapability.Biological };

    /// <summary>
    /// Mends the body's wounds of the types the regeneration heals, by the same amount a tick heals. Removing damage
    /// alone barely closes a wound, so without this the trait left every part injury open.
    /// </summary>
    private void WgMendWounds(EntityUid uid, ShadekinRegenerationComponent regen, float amountPerTick)
    {
        if (amountPerTick <= 0f || regen.HealTypes.Count == 0 || _mobState.IsDead(uid))
            return;

        var types = regen.HealTypes.Select(type => type.Id).ToList();
        _wgWoundMend.Mend(uid, types, FixedPoint2.New(amountPerTick * types.Count), WgMendCapabilities);
    }
}
