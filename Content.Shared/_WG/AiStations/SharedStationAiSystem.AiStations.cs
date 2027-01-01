using Content.Shared._Crescent.Dispenser;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Market;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AiStations;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Cargo;
using Content.Shared.Holopad;
using Content.Shared.Popups;
using Content.Shared.VendingMachines;
using Content.Shared.Wires;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>
    /// Whether a machine stands on a station that doesn't answer to this AI, or to the AI driving this cyborg. A counter
    /// for visitors on a station with no faction serves anyone.
    /// </summary>
    public bool WGStationRefuses(EntityUid actor, EntityUid target)
    {
        return WGStationMachineForeign(actor, target) && !WGIsOpenCounter(target);
    }

    /// <summary>Whether a machine is another side's to an AI, counters included. A holopad carries a voice, so it isn't one.</summary>
    private bool WGStationMachineForeign(EntityUid actor, EntityUid target)
    {
        return HasComp<StationAiWhitelistComponent>(target)
            && !HasComp<HolopadComponent>(target)
            && WGStationForeign(actor, target);
    }

    /// <summary>Whether something is what any visiting customer uses, on a station with no faction.</summary>
    private bool WGIsOpenCounter(EntityUid target)
    {
        return Transform(target).GridUid is { } grid
            && TryComp<WGAiStationLockComponent>(grid, out var station)
            && station.Factions.Count == 0
            && (HasComp<VendingMachineComponent>(target) // Vending machines and cargo traders.
                || HasComp<DispenserComponent>(target) // Cargo turn-in chutes.
                || HasComp<ShipyardConsoleComponent>(target)
                || HasComp<BankATMComponent>(target) // Personal accounts, not a station's.
                || HasComp<WGDrydockConsoleComponent>(target)
                // The pallet sale and market consoles' components are the server's, but their window keys are shared.
                || _uiSystem.HasUi(target, CargoPalletConsoleUiKey.Sale)
                || _uiSystem.HasUi(target, MarketConsoleUiKey.Default));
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
    /// a broadcast from one is an announcement to the station. A counter's wires are no customer's business.
    /// </summary>
    private bool WGStationStopsMessage(ref BoundUserInterfaceMessageAttempt ev)
    {
        var refused = ev.Message is HolopadStartBroadcastMessage
            ? WGStationForeign(ev.Actor, ev.Target)
            : ev.UiKey is WiresUiKey
                ? WGStationMachineForeign(ev.Actor, ev.Target)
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
