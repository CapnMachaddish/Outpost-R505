using Content.Server._CE.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Planets;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Planets.Flight;

/// <summary>Tells a shuttle console how much lift its ship has when its planet scan asks, so nothing is worked out unasked.</summary>
public sealed partial class WGConsoleLiftSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private ShuttleConsoleSystem _consoles = default!;

    /// <summary>Shortest time between two readings for one console, whoever asks.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    /// <summary>The smallest change in lift worth sending.</summary>
    private const float LiftEpsilon = 0.01f;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs => subs.Event<WGConsoleLiftRequestMessage>(OnRequest));
    }

    private void OnRequest(Entity<ShuttleConsoleComponent> ent, ref WGConsoleLiftRequestMessage args)
    {
        if (!TryComp<WGConsoleLiftComponent>(ent, out var comp) || _timing.CurTime >= comp.NextRefresh)
            Refresh(ent);
    }

    /// <summary>Works out the lift of the ship a console flies, and sends it if it changed.</summary>
    public void Refresh(EntityUid console)
    {
        if (_consoles.GetDroneConsole(console) is not { } helm || Transform(helm).GridUid is not { } grid || !HasComp<ShuttleComponent>(grid))
        {
            RemComp<WGConsoleLiftComponent>(console);
            return;
        }

        var lift = _zLevels.WgProspectiveLiftRatio(grid, 1f);
        var comp = EnsureComp<WGConsoleLiftComponent>(console);
        comp.NextRefresh = _timing.CurTime + RefreshInterval;
        if (comp.LiftAtOneGee.Equals(lift) || MathF.Abs(comp.LiftAtOneGee - lift) < LiftEpsilon)
            return;

        comp.LiftAtOneGee = lift;
        Dirty(console, comp);
    }
}
