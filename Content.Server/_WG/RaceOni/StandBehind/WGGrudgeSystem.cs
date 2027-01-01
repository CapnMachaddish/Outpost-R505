using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.StandBehind;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Rejuvenate;

namespace Content.Server._WG.RaceOni.StandBehind;

/// <summary>
/// Notes who hurt or shoved a guardian, and whom they hurt, so their guard doesn't cover an enemy behind them. Melee blows
/// are noted as they are made, stopped or not.
/// </summary>
public sealed partial class WGGrudgeSystem : EntitySystem
{
    [Dependency] private WGMeleeCombatSystem _melee = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HumanoidAppearanceComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGGuardianComponent, CMDisarmEvent>(OnShoved);
        SubscribeLocalEvent<WGGuardianComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnDamaged(Entity<HumanoidAppearanceComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.Origin is { } origin)
            _melee.RememberBlow(origin, ent);
    }

    /// <summary>Every shove asks this first, a tackle or not.</summary>
    private void OnShoved(Entity<WGGuardianComponent> ent, ref CMDisarmEvent args)
    {
        _melee.RememberBlow(args.User, ent);
    }

    private void OnRejuvenate(Entity<WGGuardianComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Foes.Clear();
    }
}
