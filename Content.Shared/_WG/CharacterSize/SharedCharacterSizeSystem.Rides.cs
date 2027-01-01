using Content.Shared._WG.RMCCore.Vents;
using Content.Shared.Buckle.Components;
using Content.Shared.IdentityManagement;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared._WG.CharacterSize;

public sealed partial class SharedCharacterSizeSystem
{
    [Dependency] private INetManager _net = default!;

    /// <summary>Whether one of the two rides on the other's shoulders now. They share a spot, so whatever one does starts inside the other.</summary>
    public bool AreRiding(EntityUid one, EntityUid other)
    {
        return Carries(one, other) || Carries(other, one);
    }

    private bool Carries(EntityUid carrier, EntityUid rider)
    {
        return HasComp<WGShoulderRideComponent>(carrier) && CompOrNull<BuckleComponent>(rider)?.BuckledTo == carrier;
    }

    /// <summary>Adds whoever rides on a body, or carries it, to a list of bodies to leave alone.</summary>
    public void AddRidePartner(EntityUid uid, HashSet<EntityUid> spared)
    {
        if (CompOrNull<BuckleComponent>(uid)?.BuckledTo is { } carrier && HasComp<WGShoulderRideComponent>(carrier))
            spared.Add(carrier);

        if (HasComp<WGShoulderRideComponent>(uid) && TryComp<StrapComponent>(uid, out var strap))
            spared.UnionWith(strap.BuckledEntities);
    }

    /// <summary>
    /// Whether <paramref name="user"/> may put a body into something. A carrier can't climb in by themselves with someone
    /// on their shoulders, and is told so. Others can put them in, which sets the rider down outside.
    /// </summary>
    public bool MayPutIn(EntityUid? user, EntityUid body)
    {
        if (user != body || !HasComp<WGShoulderRideComponent>(body))
            return true;

        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("wg-size-ride-climb-in"), body, body);

        return false;
    }

    /// <summary>Whether a carrier who closes a locker would shut themselves in.</summary>
    public bool ShutsSelfIn(EntityUid user, EntityCoordinates door, float range)
    {
        return HasComp<WGShoulderRideComponent>(user) && _shape.IsNear(user, _transform.ToMapCoordinates(door).Position, range)
            && !MayPutIn(user, user);
    }

    /// <summary>A carrier can't take a seat, or be put in one. Their own client knows it too, so it doesn't sit them down first.</summary>
    private void OnCarrierBuckle(Entity<WGShoulderRideComponent> ent, ref BuckleAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        args.Cancelled = true;
        if (!args.Popup || args.User is not { } user)
            return;

        var message = user == ent.Owner
            ? Loc.GetString("wg-size-ride-sit")
            : Loc.GetString("wg-size-ride-sit-other", ("carrier", Identity.Entity(ent, EntityManager)));
        _popup.PopupClient(message, user);
    }

    private void OnRideVent(Entity<WGShoulderRideComponent> ent, ref VentEnterAttemptEvent args)
    {
        if (!MayPutIn(ent, ent))
            args.Cancel();
    }
}
