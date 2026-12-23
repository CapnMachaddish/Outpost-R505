using Content.Shared.Silicons.StationAi;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiSystem
{
    /// <summary>Leaves only the slow emergency access in the menu of a door that isn't the AI's own.</summary>
    public void WGTrimDoorActions(EntityUid door, List<StationAiRadial> actions)
    {
        if (_player.LocalEntity is not { } ai || !HasComp<StationAiHeldComponent>(ai) || WGIsOwn(ai, door))
            return;

        actions.RemoveAll(action => action.Event is not StationAiEmergencyAccessEvent { EmergencyAccess: true });
        foreach (var action in actions)
        {
            action.Tooltip = Loc.GetString("wg-ai-door-force-tooltip");
        }
    }
}
