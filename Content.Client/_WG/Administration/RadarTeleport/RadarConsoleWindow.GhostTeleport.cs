using Content.Client._WG.Administration.RadarTeleport;
using Robust.Shared.Input;

namespace Content.Client.Shuttles.UI;

public sealed partial class RadarConsoleWindow
{
    /// <summary>Set by a press on the scanner and spent by the one teleport it makes.</summary>
    private bool _wgGhostTeleportArmed;

    /// <summary>
    /// A ghost's click on the plain mass scanner teleports it there (#1518), once per press: the scanner repeats its
    /// click while the button is held, for the gun consoles' autofire, and again on release. Attached only for a ghost,
    /// since any click handler takes a living player's planet signals and radar menu.
    /// </summary>
    private void WgAttachGhostTeleport()
    {
        var teleport = IoCManager.Resolve<IEntityManager>().System<RadarTeleportSystem>();
        // The BUI builds the window only for the local entity that opened it and drops it when that entity detaches.
        if (!teleport.IsGhost())
            return;

        RadarScreen.OnKeyBindDown += args =>
        {
            if (args.Function == EngineKeyFunctions.UIClick)
                _wgGhostTeleportArmed = true;
        };
        RadarScreen.OnRadarClick += coords =>
        {
            if (!_wgGhostTeleportArmed)
                return;

            _wgGhostTeleportArmed = false;
            teleport.RequestGhostTeleport(RadarScreen.WgConsoleEntity, coords);
        };
    }
}
