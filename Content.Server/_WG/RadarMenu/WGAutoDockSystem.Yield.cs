using Content.Server._Mono.NPC.HTN;
using Content.Server._Mono.NPC.HTN.Operators;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Shared.Shuttles.Components;

namespace Content.Server._WG.RadarMenu;

public sealed partial class WGAutoDockSystem
{
    /// <summary>
    /// Switches off any autopilot, docking or orbit trip flying a ship, as its pilot has set a flight mode by hand.
    /// Its steering stops at once, since it would set the mode again on its next update. Not during FTL, when the helm
    /// lifts the park mode by itself.
    /// </summary>
    public void YieldToPilot(EntityUid ship, EntityUid pilot)
    {
        if (HasComp<FTLComponent>(ship))
            return;

        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship || !HasComp<ShipSteererComponent>(uid) && !AutopilotEngaged(uid))
                continue;

            StopAutopilot(uid);
            // The planner would otherwise announce an arrival as it finds its target gone.
            if (TryComp<HTNComponent>(uid, out var htn))
                htn.Blackboard.SetValue(ShipMoveToOperator.WgDoneRaisedKey, true);

            RemComp<WGAutoDockComponent>(uid);
            RemComp<WGAutoOrbitComponent>(uid);
            _steering.Stop(uid);
            Tell(uid, pilot, "wg-radar-menu-autopilot-cancelled");
        }
    }
}
