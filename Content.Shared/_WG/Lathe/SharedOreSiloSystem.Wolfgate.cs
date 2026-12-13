namespace Content.Shared.Materials.OreSilo;

public abstract partial class SharedOreSiloSystem
{
    /// <summary>
    /// Whether a powered silo can reach a client on its own grid within the given range.
    /// </summary>
    public bool CanTransmit(Entity<TransformComponent?> silo, EntityUid client, float range)
    {
        if (!Resolve(silo, ref silo.Comp))
            return false;

        if (!_powerReceiver.IsPowered(silo.Owner))
            return false;

        if (_transform.GetGrid(client) != _transform.GetGrid(silo.Owner))
            return false;

        return _transform.InRange((silo.Owner, silo.Comp), client, range);
    }

    /// <summary>
    /// Links a client to a silo as the silo's window does, without the power or range check (the caller has its own
    /// rules), moving the client's stored materials into the silo; widens the silo's range to at least
    /// <paramref name="range"/> when given. False when the client is already linked or isn't a silo client. Used when
    /// a commanded ship (ShipCommand) fits its lathes out at spawn.
    /// </summary>
    public bool TryLinkClient(Entity<OreSiloComponent?> silo, EntityUid client, float? range = null)
    {
        if (!Resolve(silo, ref silo.Comp) || !_clientQuery.TryComp(client, out var clientComp) || clientComp.Silo != null)
            return false;

        if (range is { } wider && wider > silo.Comp.Range)
            silo.Comp.Range = wider;

        WGMoveStock(client, silo);

        silo.Comp.Clients.Add(client);
        Dirty(silo.Owner, silo.Comp);
        clientComp.Silo = silo;
        Dirty(client, clientComp);
        return true;
    }

    /// <summary>Moves a client's own materials into a silo, leaving whatever the silo won't take in the client.</summary>
    private void WGMoveStock(EntityUid client, EntityUid silo)
    {
        foreach (var (material, amount) in _materialStorage.GetStoredMaterials(client, true))
        {
            if (amount > 0
                && _materialStorage.CanChangeMaterialAmount(silo, material, amount)
                && _materialStorage.TryChangeMaterialAmount(client, material, -amount, localOnly: true))
                _materialStorage.TryChangeMaterialAmount(silo, material, amount);
        }
    }
}
