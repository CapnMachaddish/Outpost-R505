using Content.Server._WG.Companies;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Drydock;
using Content.Shared.Ghost;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>Whose ship a berth holds and how long it has been empty, so nobody breaks up a parked ship by mistake.</summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>Company of a player or ship with no faction.</summary>
    private static readonly ProtoId<CompanyPrototype> NoFaction = "None";

    /// <summary>How often the grids players are aboard are noted.</summary>
    private static readonly TimeSpan VisitInterval = TimeSpan.FromSeconds(5);

    private TimeSpan _nextVisitCheck;

    /// <summary>Notes every grid a living or dead player character is aboard; ghosts don't count.</summary>
    private void UpdateVisits(TimeSpan curTime)
    {
        if (curTime < _nextVisitCheck)
            return;

        _nextVisitCheck = curTime + VisitInterval;
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } grid && !HasComp<GhostComponent>(uid))
                EnsureComp<WGShipVisitedComponent>(grid).LastAboard = curTime;
        }
    }

    /// <summary>Adds the ship's owner and its last visit to a console's state.</summary>
    private void AddOwnerState(WGDrydockConsoleState state, EntityUid ship)
    {
        state.ShipOwner = OwnerName(ship);
        if (TryComp<WGShipVisitedComponent>(ship, out var visited))
            state.MinutesEmpty = (int) (_timing.CurTime - visited.LastAboard).TotalMinutes;
    }

    /// <summary>Whose a ship is: a player's or a player company's, a faction's by its name, or nobody's.</summary>
    private string OwnerName(EntityUid ship)
    {
        if (HasComp<WGCompanyHangarShipComponent>(ship))
            return Loc.GetString("drydock-ui-owner-company");

        if (HasComp<ShuttleDeedComponent>(ship) || HasComp<ShipOwnershipComponent>(ship))
            return Loc.GetString("drydock-ui-owner-player");

        var faction = CompOrNull<CompanyComponent>(ship)?.CompanyName.Id;
        if (string.IsNullOrEmpty(faction) || faction == "None" || !_prototype.TryIndex<CompanyPrototype>(faction, out var company))
            return Loc.GetString("drydock-ui-owner-none");

        // Some factions are named by a string's ID and some by the name itself.
        return Loc.TryGetString(company.Name, out var name) ? name : company.Name;
    }

    /// <summary>The faction a ship flies for, or null.</summary>
    private string? ShipFaction(EntityUid ship)
    {
        var faction = CompOrNull<CompanyComponent>(ship)?.CompanyName.Id;
        return string.IsNullOrEmpty(faction) || faction == NoFaction ? null : faction;
    }
}
