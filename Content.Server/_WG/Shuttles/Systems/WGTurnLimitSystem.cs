using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Shuttles;
using Content.Shared.Shuttles.Components;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>Keeps the turn rate limit a pilot sets for their ship. <c>MoverController.TurnLimit</c> holds the ship to it.</summary>
public sealed partial class WGTurnLimitSystem : EntitySystem
{
    [Dependency] private ShuttleConsoleSystem _console = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleConsoleComponent, WGSetTurnLimitMessage>(OnSetLimit);
    }

    private void OnSetLimit(Entity<ShuttleConsoleComponent> ent, ref WGSetTurnLimitMessage args)
    {
        if (!TryComp<PilotComponent>(args.Actor, out var pilot) || pilot.Console != ent.Owner
            || _console.GetDroneConsole(ent.Owner) is not { } helm
            || Transform(helm).GridUid is not { } grid || !HasComp<ShuttleComponent>(grid))
            return;

        SetLimit(grid, args.Degrees);
    }

    /// <summary>Limits how fast a ship turns, in degrees a second. Null, or a limit too slow to be one, clears it.</summary>
    public void SetLimit(EntityUid grid, float? degrees)
    {
        if (degrees is not { } limit || !float.IsFinite(limit) || limit < WGTurnLimitComponent.MinDegrees)
        {
            RemComp<WGTurnLimitComponent>(grid);
            return;
        }

        limit = MathF.Min(limit, MathHelper.RadiansToDegrees(ShuttleComponent.MaxAngularVelocity));
        var comp = EnsureComp<WGTurnLimitComponent>(grid);
        if (comp.Degrees.Equals(limit))
            return;

        comp.Degrees = limit;
        Dirty(grid, comp);
    }
}
