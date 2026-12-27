using Content.Server.Doors.Systems;
using Content.Shared._WG.Inspector;
using Content.Shared.Doors.Components;

namespace Content.Server._WG.Inspector.Cards;

/// <summary>A door's state and bolts, through the door system.</summary>
public sealed partial class WGInspectorDoorCard : WGInspectorCard
{
    public override string Component => "Door";
    public override string Title => "wg-inspector-card-door";

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        if (!Entities.TryGetComponent<DoorComponent>(uid, out var door))
            return;

        var state = door.State;
        var line = new WGInspectorCardLine
        {
            Text = Loc.GetString("wg-inspector-card-door-state", ("state", WGInspectorFormat.Words(state.ToString()))),
        };
        if (state == DoorState.Closed)
            line.Buttons.Add(Button("open", string.Empty, "wg-inspector-card-door-open", "door-open"));
        else if (state == DoorState.Open)
            line.Buttons.Add(Button("close", string.Empty, "wg-inspector-card-door-close", "door-closed"));

        lines.Add(line);

        if (!Entities.TryGetComponent<DoorBoltComponent>(uid, out var bolts))
            return;

        lines.Add(new WGInspectorCardLine
        {
            Text = Loc.GetString(bolts.BoltsDown ? "wg-inspector-card-door-bolted" : "wg-inspector-card-door-unbolted"),
            Buttons =
            {
                bolts.BoltsDown
                    ? Button("unbolt", string.Empty, "wg-inspector-card-door-unbolt", "lock-open")
                    : Button("bolt", string.Empty, "wg-inspector-card-door-bolt", "lock"),
            },
        });
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        if (!Entities.TryGetComponent<DoorComponent>(uid, out var door))
            return Refuse("wg-inspector-refuse-gone");

        if (request.Action is "open" or "close")
        {
            var open = request.Action == "open";
            var old = door.State;
            if (!Move(uid, open))
                return Refuse("wg-inspector-card-door-stuck");

            return new WGInspectorCardOutcome(
                true,
                Loc.GetString(open ? "wg-inspector-card-door-opened" : "wg-inspector-card-door-shut"),
                $"{old}",
                $"{door.State}",
                () => Move(uid, !open));
        }

        var down = request.Action == "bolt";
        if (!Bolt(uid, down))
            return Refuse("wg-inspector-card-door-unpowered");

        return new WGInspectorCardOutcome(
            true,
            Loc.GetString(down ? "wg-inspector-card-door-bolted" : "wg-inspector-card-door-unbolted"),
            down ? "unbolted" : "bolted",
            down ? "bolted" : "unbolted",
            () => Bolt(uid, !down));
    }

    /// <summary>Opens or shuts the door whatever its bolts and power say; a welded one stays as it is.</summary>
    private bool Move(EntityUid uid, bool open)
    {
        if (!Entities.TryGetComponent<DoorComponent>(uid, out var door))
            return false;

        var doors = Sys<DoorSystem>();
        if (open && door.State is DoorState.Closed or DoorState.Closing)
            doors.StartOpening(uid, door);
        else if (!open && door.State is DoorState.Open or DoorState.Opening)
            doors.StartClosing(uid, door);
        else
            return false;

        return true;
    }

    private bool Bolt(EntityUid uid, bool down)
    {
        return Entities.TryGetComponent<DoorBoltComponent>(uid, out var bolts)
            && Sys<DoorSystem>().TrySetBoltDown((uid, bolts), down);
    }
}
