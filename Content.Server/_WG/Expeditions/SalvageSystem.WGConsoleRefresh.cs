using Content.Shared.Salvage.Expeditions;

namespace Content.Server.Salvage;

public sealed partial class SalvageSystem
{
    /// <summary>
    /// Refreshes an expedition console whenever it is opened or re-anchored, so a stale empty state never sticks.
    /// </summary>
    private void InitializeWGConsoleRefresh()
    {
        SubscribeLocalEvent<SalvageExpeditionConsoleComponent, BoundUIOpenedEvent>(OnWGConsoleOpened);
        SubscribeLocalEvent<SalvageExpeditionConsoleComponent, AnchorStateChangedEvent>(OnWGConsoleAnchor);
    }

    private void OnWGConsoleOpened(Entity<SalvageExpeditionConsoleComponent> console, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, SalvageConsoleUiKey.Expedition))
            return;

        // A station whose offers lapsed without regenerating gets them now instead of an empty board.
        if (_station.GetOwningStation(console) is { } station &&
            TryComp<SalvageExpeditionDataComponent>(station, out var data) &&
            !data.Claimed &&
            data.Missions.Count == 0 &&
            data.NextOffer <= _timing.CurTime)
        {
            data.NextOffer = _timing.CurTime + TimeSpan.FromSeconds(_cooldown);
            if (!WgTryOfferPlanetMissions(station, data))
                GenerateMissions(data);
            UpdateConsoles(station, data);
        }

        UpdateConsole(console);
    }

    private void OnWGConsoleAnchor(Entity<SalvageExpeditionConsoleComponent> console, ref AnchorStateChangedEvent args)
    {
        UpdateConsole(console);
    }
}
