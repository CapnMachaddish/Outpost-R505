using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._CE.ZLevels.Damage;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Network;

namespace Content.Shared._WG.Xenonids.Falls;

/// <summary>
/// Slows a xenonid while it lies where it fell from the level above. Other species crawl by their
/// <c>LayingDownComponent</c>; xenonids have none, as it would also let them lie down at will and slow them after a tackle.
/// </summary>
public sealed partial class WGXenoFallSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenoComponent, CEZLevelHitEvent>(OnHit, after: [typeof(CEZLevelDamageSystem)]);
        SubscribeLocalEvent<WGXenoFallSlowComponent, StoodEvent>(OnStood);
        SubscribeLocalEvent<WGXenoFallSlowComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnHit(Entity<XenoComponent> ent, ref CEZLevelHitEvent args)
    {
        if (_net.IsClient || !HasComp<KnockedDownComponent>(ent))
            return;

        // A knockdown lays down only what has a LayingDownComponent. The end of the knockdown stands it up again.
        if (!_standing.Down(ent, dropHeldItems: false))
            return;

        EnsureComp<WGXenoFallSlowComponent>(ent);
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnStood(Entity<WGXenoFallSlowComponent> ent, ref StoodEvent args)
    {
        // Standing up refreshes the speed after this, and a standing xenonid isn't slowed.
        if (_net.IsServer)
            RemCompDeferred<WGXenoFallSlowComponent>(ent);
    }

    private void OnRefreshSpeed(Entity<WGXenoFallSlowComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_standing.IsDown(ent))
            args.ModifySpeed(ent.Comp.SpeedModifier, ent.Comp.SpeedModifier);
    }
}
