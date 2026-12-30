using System.Linq;
using Content.Server._Rat.Overwatch;
using Content.Server.Administration.Logs;
using Content.Server.Power.EntitySystems;
using Content.Shared._Rat.Overwatch;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Lets an AI force emergency access on another ship's airlock for the crewmate it watches by body camera. It takes
/// <see cref="OverrideTime"/> while the door beeps, and everything it needs is checked again every second and at the end.
/// </summary>
public sealed partial class WGAiDoorSystem : EntitySystem
{
    /// <summary>How long forcing a door takes.</summary>
    public static readonly TimeSpan OverrideTime = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan BeepInterval = TimeSpan.FromSeconds(1);
    private static readonly SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Machines/Nuke/general_beep.ogg");

    /// <summary>The slot a body camera is worn in, as the overwatch console reads it.</summary>
    private const string CameraSlot = "neck";

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OverwatchSystem _overwatch = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAirlockSystem _airlocks = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    /// <summary>
    /// Whether an AI may help whoever it watches: someone living, whom the overwatch console it watches from would offer
    /// it, with a body camera that is on.
    /// </summary>
    public bool MayWatch(RatOverwatchWatchingComponent watching, EntityUid person)
    {
        return watching.Console is { } console
            && _overwatch.WGOffers(console, person)
            && !_mobState.IsDead(person)
            && _inventory.TryGetSlotEntity(person, CameraSlot, out var worn)
            && TryComp<SurveillanceCameraComponent>(worn, out var camera)
            && camera.Active;
    }

    /// <summary>Starts forcing a door's emergency access. False, with a word to the AI, when it can't.</summary>
    public bool TryStart(EntityUid ai, EntityUid door)
    {
        if (!CanOverride(ai, door, out var watched))
        {
            Tell(ai, "wg-ai-door-out-of-reach");
            return false;
        }

        if (EntityQuery<WGAiDoorOverrideComponent>().Any(running => running.Ai == ai) || HasComp<WGAiDoorOverrideComponent>(door))
        {
            Tell(ai, "wg-ai-door-busy");
            return false;
        }

        var comp = AddComp<WGAiDoorOverrideComponent>(door);
        comp.Ai = ai;
        comp.Watched = watched;
        comp.Ends = _timing.CurTime + OverrideTime;
        comp.NextBeep = _timing.CurTime;

        // At the cursor: the AI is looking through a camera far from its core.
        _popup.PopupCursor(Loc.GetString("wg-ai-door-started", ("seconds", (int) OverrideTime.TotalSeconds)), ai);
        _popup.PopupEntity(Loc.GetString("wg-ai-door-warning"), door, PopupType.LargeCaution);
        _adminLog.Add(LogType.WGShipAi, LogImpact.Medium,
            $"{ToPrettyString(ai):player} started forcing emergency access on {ToPrettyString(door):door}, watching {ToPrettyString(watched):watched}");
        return true;
    }

    /// <summary>
    /// Whether an AI with a player could force this door now: another ship's powered airlock, still shut to the public, with its AI
    /// wire whole, beside the crewmate the AI is watching.
    /// </summary>
    private bool CanOverride(EntityUid ai, EntityUid door, out EntityUid watched)
    {
        watched = default;
        return !TerminatingOrDeleted(ai)
            && !TerminatingOrDeleted(door)
            && _stationAi.WGCanAct(ai)
            && HasComp<ActorComponent>(_stationAi.WGBodyOf(ai))
            && !_stationAi.WGIsOwn(ai, door)
            && TryComp<AirlockComponent>(door, out var airlock)
            && !airlock.EmergencyAccess
            && TryComp<StationAiWhitelistComponent>(door, out var machine)
            && machine.Enabled
            && _power.IsPowered(door)
            && _stationAi.WGNearWatched(ai, door, out watched);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGAiDoorOverrideComponent>();
        while (query.MoveNext(out var door, out var comp))
        {
            if (now < comp.NextBeep && now < comp.Ends)
                continue;

            if (!CanOverride(comp.Ai, door, out var watched) || watched != comp.Watched)
            {
                Tell(comp.Ai, "wg-ai-door-lost");
                RemCompDeferred(door, comp);
                continue;
            }

            if (now < comp.Ends)
            {
                comp.NextBeep = now + BeepInterval;
                _audio.PlayPvs(Beep, door);
                continue;
            }

            RemCompDeferred(door, comp);
            _airlocks.SetEmergencyAccess((door, Comp<AirlockComponent>(door)), true, comp.Ai);
            _adminLog.Add(LogType.WGShipAi, LogImpact.High,
                $"{ToPrettyString(comp.Ai):player} forced emergency access on {ToPrettyString(door):door}, watching {ToPrettyString(watched):watched}");
        }
    }

    private void Tell(EntityUid ai, LocId message)
    {
        if (!TerminatingOrDeleted(ai))
            _popup.PopupCursor(Loc.GetString(message), ai, PopupType.MediumCaution);
    }
}
