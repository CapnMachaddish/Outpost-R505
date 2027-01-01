using Content.Server._Mono.Store.Components;
using Content.Shared._Mono.Store;
using Content.Shared._NF.Trade;
using Robust.Shared.Containers;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    /// <summary>
    /// Adds the currency injections of goods sold inside something on a pallet: underground crates in a mech, a trolley
    /// or another crate send their telecrystals as they do loose.
    /// </summary>
    private void WgContentsInjections(EntityUid holder, List<CurrencyInjection> injections)
    {
        if (!TryComp<ContainerManagerComponent>(holder, out var containers))
            return;

        foreach (var container in containers.Containers.Values)
        {
            foreach (var good in container.ContainedEntities)
            {
                if (TryComp<CurrencyInjectionOnSellComponent>(good, out var injection)
                    && (!injection.RequireCorrectDestination || !TryComp<TradeCrateComponent>(good, out var crate)
                        || _station.GetOwningStation(good) == crate.DestinationStation))
                    injections.Add(injection.Injection);

                WgContentsInjections(good, injections);
            }
        }
    }
}
