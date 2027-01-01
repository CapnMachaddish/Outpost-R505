using Content.Server.Chemistry.Components;

namespace Content.Server.Chemistry.EntitySystems;

public sealed partial class SolutionInjectOnCollideSystem
{
    /// <summary>Injects a target with what a gland holds, unless armour or a raised hand shield stops it.</summary>
    public bool WgTryStrike(Entity<MeleeChemicalInjectorComponent> gland, EntityUid target, EntityUid attacker)
    {
        return TryInjectTargets((gland.Owner, gland.Comp), WgUnshielded(new[] { target }, attacker), attacker);
    }
}
