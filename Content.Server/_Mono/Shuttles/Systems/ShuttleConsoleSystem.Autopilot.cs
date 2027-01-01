using Content.Server._Mono.NPC.HTN.Operators;
using Content.Server.NPC.HTN;
using Content.Shared.Popups;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.Shuttles;
using Content.Shared.Shuttles.Components; // WOLFGATE(Shuttles)
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._Mono.Shuttles;

public sealed partial class ShuttleConsoleAutopilotSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!; // WOLFGATE(LiveFixes)
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShuttleConsoleComponent, ShuttleConsoleAutopilotPositionMessage>(OnAutopilotMessage);
        SubscribeLocalEvent<ShuttleConsoleComponent, SteeringDoneEvent>(OnSteeringDone);
    }

    private void OnAutopilotMessage(Entity<ShuttleConsoleComponent> ent, ref ShuttleConsoleAutopilotPositionMessage args)
    {
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        // WOLFGATE(LiveFixes) START: the client can still show a map that was just deleted
        if (!_map.MapExists(args.Coordinates.MapId))
            return;
        // WOLFGATE END

        // WOLFGATE(Shuttles) START: a ship nobody may pilot, such as the bus, takes no autopilot either
        if (HasComp<PreventPilotComponent>(Transform(ent).GridUid))
        {
            _popup.PopupEntity(Loc.GetString("shuttle-console-prevent"), ent, args.Actor, PopupType.Medium);
            return;
        }
        // WOLFGATE END

        var blackboard = htn.Blackboard;
        blackboard.SetValue(ent.Comp.AutopilotTargetKey, _transform.ToCoordinates(args.Coordinates));
        blackboard.SetValue(ent.Comp.AutopilotRotationKey, args.Angle + MathF.PI);
    }

    private void OnSteeringDone(Entity<ShuttleConsoleComponent> ent, ref SteeringDoneEvent args)
    {
        _audio.PlayPvs(ent.Comp.AutopilotDoneSound, ent);
        _popup.PopupEntity(Loc.GetString("shuttle-console-autopilot-popup-done"), ent, PopupType.Medium);
    }
}
