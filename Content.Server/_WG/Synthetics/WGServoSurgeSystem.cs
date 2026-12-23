using Content.Shared._WG.Synthetics;
using Content.Shared.Actions;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Synthetics;

/// <summary>Runs a surge pump's bursts: the action, the price and the end. The speed is <see cref="WGServoSurgeSpeedSystem"/>'s.</summary>
public sealed partial class WGServoSurgeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;

    private static readonly SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/Machines/beep.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGServoSurgeComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGServoSurgeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGServoSurgeComponent, WGServoSurgeActionEvent>(OnSurge);
        SubscribeLocalEvent<WGServoSurgeComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGServoSurgeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.EndsAt is { } end && now >= end)
                End((uid, comp));
        }
    }

    /// <summary>A pump just seated starts on cooldown, so pulling and reseating it buys nothing.</summary>
    private void OnStartup(Entity<WGServoSurgeComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionId);
        _actions.StartUseDelay(ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGServoSurgeComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent, ent.Comp.Action);
        End(ent);
    }

    private void OnSurge(Entity<WGServoSurgeComponent> ent, ref WGServoSurgeActionEvent args)
    {
        if (args.Handled || ent.Comp.EndsAt != null || !_panel.TryPaySurge(ent, ent.Comp.ChargeShare, ent.Comp.Heat))
            return;

        args.Handled = true;
        ent.Comp.EndsAt = _timing.CurTime + ent.Comp.Duration;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent);
        _audio.PlayPvs(StartSound, ent);
    }

    private void OnMobStateChanged(Entity<WGServoSurgeComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            End(ent);
    }

    private void End(Entity<WGServoSurgeComponent> ent)
    {
        if (ent.Comp.EndsAt == null)
            return;

        ent.Comp.EndsAt = null;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent);
    }
}
