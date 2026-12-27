using Content.Server._WG.ShipPa;
using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.DockingTube;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._WG.BoardingTube;

// Telling the ship a boarding tube has latched on to.
public sealed partial class WGBoardingTubeSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private ShipPaSystem _pa = default!;

    private const string AlarmKey = "WGBoardingTube";

    private static readonly Color AlarmColor = Color.FromHex("#ff6040");

    /// <summary>Which side of a ship a way out of it faces. A ship's bow is to the north of its own grid.</summary>
    private string SideName(Vector2i outside)
    {
        return Loc.GetString((outside.X, outside.Y) switch
        {
            (0, > 0) => "wg-boarding-tube-side-bow",
            (0, < 0) => "wg-boarding-tube-side-stern",
            (> 0, _) => "wg-boarding-tube-side-starboard",
            _ => "wg-boarding-tube-side-port",
        });
    }

    /// <summary>Sets off the klaxon on a ship and tells everyone aboard where it is being cut into.</summary>
    private void SoundAlarm(Entity<WGBoardingTubeComponent> ent, WGDockingTubeStylePrototype style)
    {
        if (ent.Comp.Target is not { } target)
            return;

        if (style.KlaxonSound is { } klaxon)
        {
            if (_pa.CountSpeakers(target).Online > 0)
                _pa.StartAlarm(target, AlarmKey, klaxon, color: AlarmColor);
            else
                _audio.PlayGlobal(klaxon, Filter.Empty().AddInGrid(target), true);
        }

        Announce(target, Loc.GetString("wg-boarding-tube-pa", ("side", SideName(ent.Comp.Outside)), ("seconds", (int) (ent.Comp.LatchTime + ent.Comp.Need).TotalSeconds)));
    }

    private void StopAlarm(EntityUid target)
    {
        _pa.StopAlarm(target, AlarmKey);
    }

    /// <summary>Speaks to a ship over its speakers, or straight to everyone aboard if none of them works.</summary>
    private void Announce(EntityUid ship, string message)
    {
        if (!_pa.Announce(ship, message, color: AlarmColor))
            _chat.DispatchFilteredAnnouncement(Filter.Empty().AddInGrid(ship), message, ship, _pa.GetShipName(ship), playSound: false, colorOverride: AlarmColor);
    }

    /// <summary>Shows a popup at each powered helm of a ship.</summary>
    private void FlagHelms(EntityUid ship, string message)
    {
        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship && _power.IsPowered(uid))
                _popup.PopupEntity(message, uid, PopupType.LargeCaution);
        }
    }
}
