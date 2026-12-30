using Content.Server._Mono.FireControl;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// The guns each ship mounts, listed for every ship in one walk: each gunner used to walk every ship gun on the server
/// to find its own, once a second and four times a second under missile fire.
/// </summary>
public sealed partial class WGGunnerDutySystem
{
    /// <summary>How long the list is used, so how late a gun just bolted down joins in.</summary>
    private static readonly TimeSpan MountsInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, List<EntityUid>> _mounts = new();
    private readonly List<EntityUid> _mounted = new();
    private TimeSpan _mountsListed = TimeSpan.MinValue;

    /// <summary>A gun was bolted down or taken off since the list was made.</summary>
    private bool _mountsStale;

    private void OnGunAnchored(Entity<FireControllableComponent> ent, ref AnchorStateChangedEvent args)
    {
        _mountsStale = true;
    }

    /// <summary>
    /// The guns bolted to a grid now, but for one mounted in the last second. Good until the next call.
    /// With <paramref name="fresh"/> that one counts too, for an answer that is kept.
    /// </summary>
    private List<EntityUid> Mounted(EntityUid grid, bool fresh = false)
    {
        var now = _timing.CurTime;
        // A ship it doesn't know may have come in since, guns and all, so that has it walk again.
        if (now >= _mountsListed + MountsInterval || now < _mountsListed || fresh && _mountsStale
            || now > _mountsListed && (fresh || !_mounts.ContainsKey(grid)))
        {
            _mountsListed = now;
            _mountsStale = false;
            foreach (var (ship, guns) in _mounts)
            {
                if (guns.Count == 0)
                    _mounts.Remove(ship);
                else
                    guns.Clear();
            }

            var query = EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
            while (query.MoveNext(out var gun, out _, out var xform))
            {
                if (xform.GridUid is not { } ship || !xform.Anchored)
                    continue;

                if (!_mounts.TryGetValue(ship, out var guns))
                    _mounts[ship] = guns = new List<EntityUid>();
                guns.Add(gun);
            }
        }

        _mounted.Clear();
        if (!_mounts.TryGetValue(grid, out var listed))
        {
            _mounts[grid] = new List<EntityUid>();
            return _mounted;
        }

        foreach (var gun in listed)
        {
            // One shot away or unbolted since is no gun of the ship any more.
            if (!TerminatingOrDeleted(gun) && TryComp(gun, out TransformComponent? xform) && xform.GridUid == grid && xform.Anchored)
                _mounted.Add(gun);
        }

        return _mounted;
    }
}
