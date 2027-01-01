using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;

namespace Content.Shared.Salvage.Fulton;

public abstract partial class SharedFultonSystem
{
    [Dependency] private SharedCuffableSystem _wgCuffs = default!;
    [Dependency] private MobStateSystem _wgMobState = default!;

    /// <summary>
    /// Why a fulton won't lift this: it is a person who isn't helpless, or has one strapped to it. Null when neither is so.
    /// </summary>
    public LocId? WgRefusal(EntityUid target)
    {
        if (HasComp<HumanoidAppearanceComponent>(target) && !WgHelpless(target))
            return "wg-fulton-refuse-able";

        if (!TryComp<StrapComponent>(target, out var strap))
            return null;

        foreach (var rider in strap.BuckledEntities)
        {
            if (HasComp<HumanoidAppearanceComponent>(rider) && !WgHelpless(rider))
                return "wg-fulton-refuse-rider";
        }

        return null;
    }

    /// <summary>Whether a person is dead, in critical condition or cuffed.</summary>
    private bool WgHelpless(EntityUid person)
    {
        return _wgMobState.IsIncapacitated(person)
               || TryComp<CuffableComponent>(person, out var cuffable) && _wgCuffs.IsCuffed((person, cuffable));
    }
}
