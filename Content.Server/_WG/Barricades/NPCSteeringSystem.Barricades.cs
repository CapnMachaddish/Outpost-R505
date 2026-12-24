using Content.Shared._WG.Barricades;
using Content.Shared.Doors.Components;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCSteeringSystem
{
    [Dependency] private BarricadeAnchorSystem _wgBarricades = default!;

    /// <summary>
    /// Whether every closed door in the way is a folding barricade the NPC can't open. It climbs or smashes those;
    /// taken for doors, they would have it click at them for good.
    /// </summary>
    private bool WgOnlyShutBarricades(EntityUid uid, List<EntityUid> obstacles)
    {
        var any = false;
        foreach (var ent in obstacles)
        {
            if (!TryComp<DoorComponent>(ent, out var door) || door.State == DoorState.Open)
                continue;

            if (!_wgBarricades.ShutsOut(ent, uid))
                return false;

            any = true;
        }

        return any;
    }
}
