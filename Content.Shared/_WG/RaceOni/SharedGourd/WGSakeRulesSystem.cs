using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Aim;

namespace Content.Shared._WG.RaceOni.SharedGourd;

/// <summary>The price of being drunk, and of having been. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGSakeRulesSystem : EntitySystem
{
    [Dependency] private WGOniAimSystem _aim = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSakeStateComponent, WGMeleeStatEvent>(OnStat);
        SubscribeLocalEvent<WGSakeStateComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGSakeStateComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStat(Entity<WGSakeStateComponent> ent, ref WGMeleeStatEvent args)
    {
        switch (args.Stat)
        {
            case WGMeleeStat.LightStaminaCost or WGMeleeStat.LightDamageStamina or WGMeleeStat.HeavyStaminaCost when ent.Comp.Drunk:
                args.Value *= ent.Comp.SwingCost;
                break;
            case WGMeleeStat.BreathRegen when ent.Comp.Hungover:
                args.Value = 0f;
                break;
        }
    }

    private void OnState(Entity<WGSakeStateComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _aim.Refresh(ent);
    }

    private void OnShutdown(Entity<WGSakeStateComponent> ent, ref ComponentShutdown args)
    {
        _aim.Refresh(ent);
    }
}
