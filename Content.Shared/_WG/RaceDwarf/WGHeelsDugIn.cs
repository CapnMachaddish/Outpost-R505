using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceDwarf;

/// <summary>A dwarf with its heels in: it can't walk until the job is done or it gives up.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHeelsDugInComponent : Component;

/// <summary>Keeps a <see cref="WGHeelsDugInComponent"/> body where it stands.</summary>
public sealed partial class WGHeelsDugInSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeelsDugInComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGHeelsDugInComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHeelsDugInComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
    }

    private void OnStartup(Entity<WGHeelsDugInComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnShutdown(Entity<WGHeelsDugInComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnUpdateCanMove(Entity<WGHeelsDugInComponent> ent, ref UpdateCanMoveEvent args)
    {
        // It is still there while it is being taken off.
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
