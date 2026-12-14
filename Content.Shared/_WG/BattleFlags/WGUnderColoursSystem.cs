using Content.Shared._Goobstation.DoAfter;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._WG.BattleFlags;

/// <summary>What standing under its side's flag does for a body: less stamina damage, and its flag's speed and haste.</summary>
public sealed partial class WGUnderColoursSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGUnderColoursComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGUnderColoursComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGUnderColoursComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGUnderColoursComponent, BeforeStaminaDamageEvent>(OnStaminaDamage);
        SubscribeLocalEvent<WGUnderColoursComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<WGUnderColoursComponent, GetDoAfterDelayMultiplierEvent>(OnDoAfterDelay);
    }

    /// <summary>Whether the body stands under a raised flag of its side now.</summary>
    public bool UnderColours(Entity<WGUnderColoursComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) && ent.Comp.LifeStage <= ComponentLifeStage.Running
                                                 && _timing.CurTime < ent.Comp.Until;
    }

    private void OnStartup(Entity<WGUnderColoursComponent> ent, ref ComponentStartup args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnShutdown(Entity<WGUnderColoursComponent> ent, ref ComponentShutdown args)
    {
        // The component is stopping by now, so the refresh finds nobody under the colours.
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnState(Entity<WGUnderColoursComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnStaminaDamage(Entity<WGUnderColoursComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Value > 0f && UnderColours(ent.AsNullable()))
            args.Value *= ent.Comp.StaminaCoefficient;
    }

    private void OnRefreshSpeed(Entity<WGUnderColoursComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.SpeedModifier, ent.Comp.SpeedModifier);
    }

    private void OnDoAfterDelay(EntityUid uid, WGUnderColoursComponent under, GetDoAfterDelayMultiplierEvent args)
    {
        if (UnderColours((uid, under)))
            args.Multiplier *= under.DoAfterMultiplier;
    }
}
