using Content.Shared._CE.ZLevels.Flight;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceMoth;

/// <summary>Keeps a moth with bare wings on the ground. A jetpack needs no wings and works as ever.</summary>
public sealed partial class WGBareWingsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWingDustComponent, CEStartFlightAttemptEvent>(OnStartFlight);
    }

    private void OnStartFlight(Entity<WGWingDustComponent> ent, ref CEStartFlightAttemptEvent args)
    {
        if (args.Cancelled || _timing.CurTime >= ent.Comp.BareUntil)
            return;

        args.Cancel();
        // Only the server starts flights, so the client can't predict this.
        _popup.PopupEntity(Loc.GetString("wg-wing-dust-bare"), ent, ent);
    }
}
