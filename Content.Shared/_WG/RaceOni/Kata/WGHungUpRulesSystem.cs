using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;

namespace Content.Shared._WG.RaceOni.Kata;

/// <summary>Someone hung up can't walk. Both sides run it, so the client guesses right.</summary>
public sealed partial class WGHungUpRulesSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHungUpComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGHungUpComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHungUpComponent, UpdateCanMoveEvent>(OnMove);
    }

    private void OnStartup(Entity<WGHungUpComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
        var ev = new WGHungUpChangedEvent(true);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnShutdown(Entity<WGHungUpComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _blocker.UpdateCanMove(ent);
        var ev = new WGHungUpChangedEvent(false);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnMove(Entity<WGHungUpComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}

/// <summary>Raised on a body as it is hung up and as it comes down.</summary>
[ByRefEvent]
public readonly record struct WGHungUpChangedEvent(bool Hung);
