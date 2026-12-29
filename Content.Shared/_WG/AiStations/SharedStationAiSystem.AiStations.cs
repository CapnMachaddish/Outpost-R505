using Content.Shared._Mono.Company;
using Content.Shared._WG.AiStations;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Holopad;
using Content.Shared.Popups;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>
    /// Whether a machine stands on a station that doesn't answer to this AI, or to the AI driving this cyborg. A holopad
    /// carries the AI's voice, so it isn't one.
    /// </summary>
    public bool WGStationRefuses(EntityUid actor, EntityUid target)
    {
        return HasComp<StationAiWhitelistComponent>(target)
            && !HasComp<HolopadComponent>(target)
            && WGStationForeign(actor, target);
    }

    /// <summary>
    /// Whether something is on another side's station to the AI behind an actor. Never its own core, and never for an
    /// admin.
    /// </summary>
    public bool WGStationForeign(EntityUid actor, EntityUid target)
    {
        if (Transform(target).GridUid is not { } grid
            || !TryComp<WGAiStationLockComponent>(grid, out var station)
            || WGAiIn(actor) is not { } ai
            || _admin.IsAdmin(actor)
            || WGTryGetCore(ai, out var core) && core.Owner == target
            || station.Admitted.Contains(GetNetEntity(ai)))
            return false;

        var family = WGCompanyFamily.Of(CompOrNull<CompanyComponent>(ai)?.CompanyName.Id);
        return !station.Factions.Contains(family);
    }

    /// <summary>Refuses an AI that acts on another side's station, with a word to it. True if it did.</summary>
    public bool WGRefuseStation(EntityUid actor, EntityUid target)
    {
        if (!WGStationRefuses(actor, target))
            return false;

        WGTellStationRefusal(actor);
        return true;
    }

    /// <summary>Tells an AI's player that a station doesn't answer, at most once in a while.</summary>
    public void WGTellStationRefusal(EntityUid actor)
    {
        // The server alone says it: a client doesn't know which AI drives a cyborg.
        if (_net.IsClient
            || _lastDeviceNotRespondingPopup.TryGetValue(actor, out var last)
            && (_timing.CurTime - last).TotalSeconds < DeviceNotRespondingCooldown)
            return;

        _lastDeviceNotRespondingPopup[actor] = _timing.CurTime;
        _popup.PopupCursor(Loc.GetString("wg-ai-station-refused"), actor, PopupType.MediumCaution);
    }

    /// <summary>
    /// Stops what an AI presses in a window on another side's station, and shuts the window. A holopad carries calls, but
    /// a broadcast from one is an announcement to the station.
    /// </summary>
    private bool WGStationStopsMessage(ref BoundUserInterfaceMessageAttempt ev)
    {
        var refused = ev.Message is HolopadStartBroadcastMessage
            ? WGStationForeign(ev.Actor, ev.Target)
            : WGStationRefuses(ev.Actor, ev.Target);
        if (!refused)
            return false;

        ev.Cancel();
        if (_net.IsServer)
            _uiSystem.CloseUi(ev.Target, ev.UiKey, ev.Actor);

        WGTellStationRefusal(ev.Actor);
        return true;
    }
}
