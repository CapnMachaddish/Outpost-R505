using Content.Server._Mono.NPC.HTN.Operators;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;

namespace Content.Server._Mono.Shuttles;

public sealed partial class ShuttleConsoleAutopilotSystem
{
    /// <summary>Tells those at a helm that its autopilot has no safe way on and is stopping the ship.</summary>
    public void WgTellNoPath(EntityUid console)
    {
        _popup.PopupEntity(Loc.GetString("wg-autopilot-no-path-braking"), console, PopupType.LargeCaution);
    }

    /// <summary>Clears a helm's autopilot destination and says it found no safe way there, in place of the arrival message.</summary>
    public void WgSwitchOffNoPath(EntityUid console)
    {
        if (!TryComp<ShuttleConsoleComponent>(console, out var helm))
            return;

        if (TryComp<HTNComponent>(console, out var htn))
        {
            htn.Blackboard.SetValue(ShipMoveToOperator.WgDoneRaisedKey, true);
            htn.Blackboard.Remove<EntityCoordinates>(helm.AutopilotTargetKey);
            htn.Blackboard.Remove<Angle>(helm.AutopilotRotationKey);
        }

        _audio.PlayPvs(helm.AutopilotDoneSound, console);
        _popup.PopupEntity(Loc.GetString("wg-autopilot-no-path-off"), console, PopupType.LargeCaution);
    }
}
