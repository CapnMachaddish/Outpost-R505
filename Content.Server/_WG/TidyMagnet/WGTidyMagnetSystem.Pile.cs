using System.Numerics;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Disposal.Components;
using Content.Shared.Item;
using Content.Shared.Toilet.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.TidyMagnet;

/// <summary>
/// The piles tidy magnets make: how much is on them, and sending the least valuable item of a full one to a disposal unit.
/// </summary>
public sealed partial class WGTidyMagnetSystem
{
    /// <summary>Time a pile no magnet asks for is remembered.</summary>
    private static readonly TimeSpan PileMemory = TimeSpan.FromMinutes(1);

    /// <summary>Time between two searches for a disposal unit.</summary>
    private static readonly TimeSpan UnitSearchTime = TimeSpan.FromMinutes(1);

    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), WGTidyPile> _piles = new();
    private readonly List<(EntityUid Grid, Vector2i Tile)> _oldPiles = new();
    private readonly HashSet<Entity<ItemComponent>> _onPile = new();
    private readonly HashSet<Entity<DisposalUnitComponent>> _units = new();

    private WGTidyPile PileAt(EntityUid grid, Vector2i tile, TimeSpan now)
    {
        if (!_piles.TryGetValue((grid, tile), out var pile))
            _piles[(grid, tile)] = pile = new WGTidyPile();

        pile.Used = now;
        return pile;
    }

    /// <summary>Forgets the piles whose magnets are gone, off or linked elsewhere.</summary>
    private void ForgetPiles(TimeSpan now)
    {
        _oldPiles.Clear();
        foreach (var (key, pile) in _piles)
        {
            if (now - pile.Used > PileMemory)
                _oldPiles.Add(key);
        }

        foreach (var key in _oldPiles)
        {
            _piles.Remove(key);
        }
    }

    /// <summary>Whether a pile is at its limit, with what this magnet has on the way to it.</summary>
    private bool PileIsFull(WGTidyMagnetComponent magnet, WGTidyPile pile)
    {
        var coming = 0;
        foreach (var hold in magnet.Pulling.Values)
        {
            if (hold.Purpose == WGTidyPurpose.Target)
                coming++;
        }

        return pile.Items.Count + coming >= PileLimit(magnet);
    }

    /// <summary>
    /// Counts a pile again, unless another magnet just did, and puts what is new on it to the rules and prices it, a few
    /// items at a time. Between two counts the magnets keep the number up to date themselves. Returns whether every item
    /// on it is known.
    /// </summary>
    private bool LookOverPile(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGTidyPile pile, TidyTarget target, TimeSpan now)
    {
        var magnet = ent.Comp1;
        if (pile.Refreshed != TimeSpan.MinValue && now - pile.Refreshed < ScanInterval(magnet) / 2)
            return true;

        pile.Refreshed = now;
        pile.Scan++;
        _onPile.Clear();
        Lookups++;
        _lookup.GetEntitiesInRange(_transform.ToMapCoordinates(target.Coordinates), 0.75f, _onPile,
            LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        var judged = 0;
        foreach (var (item, _) in _onPile)
        {
            if (!_xformQuery.TryComp(item, out var xform) || xform.ParentUid != target.Coordinates.EntityId || xform.Anchored ||
                xform.LocalPosition.Floored() != target.Tile)
                continue;

            var position = xform.LocalPosition;
            if (!pile.Items.TryGetValue(item, out var seen))
                pile.Items[item] = seen = new WGTidySeen { Position = position, Since = now };

            seen.Scan = pile.Scan;
            if ((seen.Position - position).LengthSquared() > MovedDistance * MovedDistance)
            {
                seen.Position = position;
                seen.Since = now;
                seen.Verdict = null;
            }

            if (seen.Verdict == null && judged < MaxJudged)
            {
                judged++;
                seen.Verdict = Judge(magnet, item);
            }
        }

        _done.Clear();
        foreach (var (item, seen) in pile.Items)
        {
            if (seen.Scan != pile.Scan)
                _done.Add(item);
        }

        foreach (var item in _done)
        {
            pile.Items.Remove(item);
        }

        return judged < MaxJudged;
    }

    /// <summary>
    /// Starts moving the least valuable item of a full pile to the disposal unit. Returns why it can't, or null if room is
    /// on its way.
    /// </summary>
    private WGTidyMagnetStatus? MakeRoom(Entity<WGTidyMagnetComponent, TransformComponent> ent, Entity<MapGridComponent> grid,
        TidyTarget target, TimeSpan now)
    {
        var magnet = ent.Comp1;
        if (!OverflowOn(magnet) || target.Pile is not { } pile)
            return WGTidyMagnetStatus.TargetFull;

        foreach (var hold in magnet.Pulling.Values)
        {
            if (hold.Purpose == WGTidyPurpose.Overflow)
                return null;
        }

        if (FindUnit(ent, grid, target, now) is not { } unit)
            return WGTidyMagnetStatus.NoDisposal;

        // Nothing is snatched from under the hands of somebody looking through the pile.
        var place = _transform.ToMapCoordinates(target.Coordinates);
        GatherPeople(place, magnet.PeopleRange + 1f, null, grid);
        if (NearPeople(place.Position, magnet.PeopleRange))
            return WGTidyMagnetStatus.PileWatched;

        for (var tries = 0; tries < MaxTries; tries++)
        {
            if (Cheapest(magnet, pile, now) is not { } found)
                return WGTidyMagnetStatus.PileKept;

            // What was found out when it came is checked once more before it goes for good.
            var verdict = Judge(magnet, found.Item);
            if (verdict.MayDispose && UnitTakes(unit, found.Item))
            {
                found.Seen.Verdict = verdict;
                Hold(ent, found.Item, WGTidyPurpose.Overflow, now);
                return null;
            }

            found.Seen.Verdict = verdict with { MayDispose = false };
        }

        return WGTidyMagnetStatus.PileKept;
    }

    /// <summary>The least valuable item on a pile that may go and lay there long enough, found in one pass.</summary>
    private (EntityUid Item, WGTidySeen Seen)? Cheapest(WGTidyMagnetComponent magnet, WGTidyPile pile, TimeSpan now)
    {
        var lying = LyingTime(magnet);
        (EntityUid Item, WGTidySeen Seen)? best = null;
        var price = float.PositiveInfinity;
        foreach (var (item, seen) in pile.Items)
        {
            if (seen.Verdict is not { MayDispose: true } verdict || !(verdict.Price < price) || now - seen.Since < lying ||
                TerminatingOrDeleted(item) || HasComp<WGOreMagnetPulledComponent>(item))
                continue;

            best = (item, seen);
            price = verdict.Price;
        }

        return best;
    }

    /// <summary>Puts an item whose hold came due from the pile into the disposal unit, if it still lies there and may go.</summary>
    private void SendOff(Entity<WGTidyMagnetComponent, TransformComponent> ent, Entity<MapGridComponent> grid, TidyTarget target,
        EntityUid item, TimeSpan now)
    {
        var magnet = ent.Comp1;
        if (target.Pile is not { } pile || !_xformQuery.TryComp(item, out var xform) || xform.ParentUid != grid.Owner ||
            xform.LocalPosition.Floored() != target.Tile || FindUnit(ent, grid, target, now) is not { } unit)
            return;

        var verdict = Judge(magnet, item);
        if (!verdict.MayDispose || !UnitTakes(unit, item))
            return;

        GatherPeople(_transform.GetMapCoordinates(item), magnet.PeopleRange + 1f, null, grid);
        if (NearPeople(item, magnet.PeopleRange))
            return;

        Deliver(ent, UnitTarget(unit), item, verdict, now);
        if (!TerminatingOrDeleted(item) && xform.ParentUid == grid.Owner)
            return;

        pile.Items.Remove(item);
        // The next item needn't wait for the room that was just made.
        magnet.NextPickup = now;
    }

    /// <summary>
    /// The disposal unit for what a magnet throws away: the linked one, else the nearest to the pile that has room. Null
    /// while there is none.
    /// </summary>
    private EntityUid? FindUnit(Entity<WGTidyMagnetComponent, TransformComponent> ent, Entity<MapGridComponent> grid,
        TidyTarget target, TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        if (magnet.OverflowUnit is { } linked)
        {
            if (IsUnit(ent, grid, linked))
                return UnitHasRoom(linked) ? linked : null;

            magnet.OverflowUnit = null;
        }

        if (magnet.NearestUnit is { } known && IsUnit(ent, grid, known) && UnitHasRoom(known))
            return known;

        if (now < magnet.NextUnitSearch)
            return null;

        magnet.NextUnitSearch = now + UnitSearchTime;
        magnet.NearestUnit = null;
        _units.Clear();
        Lookups++;
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid, xform), magnet.TargetRange, _units,
            LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate);
        var nearest = float.PositiveInfinity;
        foreach (var (unit, comp) in _units)
        {
            // Not a toilet, a mail chute, or a unit made for something else.
            if (unit == target.Uid || comp.Whitelist != null || HasComp<ToiletComponent>(unit) ||
                HasComp<MailingUnitComponent>(unit) || !IsUnit(ent, grid, unit) || !UnitHasRoom(unit))
                continue;

            var distance = (Transform(unit).LocalPosition - target.Coordinates.Position).LengthSquared();
            if (distance >= nearest)
                continue;

            nearest = distance;
            magnet.NearestUnit = unit;
        }

        return magnet.NearestUnit;
    }

    /// <summary>Whether something is a disposal unit, bolted to the magnet's own grid and in its reach.</summary>
    private bool IsUnit(Entity<WGTidyMagnetComponent, TransformComponent> ent, EntityUid grid, EntityUid unit)
    {
        return !TerminatingOrDeleted(unit) && HasComp<DisposalUnitComponent>(unit) && _xformQuery.TryComp(unit, out var xform) &&
               xform.Anchored && xform.ParentUid == grid &&
               (xform.LocalPosition - ent.Comp2.LocalPosition).Length() <= ent.Comp1.TargetRange;
    }

    private bool UnitHasRoom(EntityUid unit)
    {
        return Comp<DisposalUnitComponent>(unit).Container.ContainedEntities.Count < DisposalLimit;
    }

    private bool UnitTakes(EntityUid unit, EntityUid item)
    {
        return _disposal.CanInsert(unit, Comp<DisposalUnitComponent>(unit), item);
    }

    private TidyTarget UnitTarget(EntityUid unit)
    {
        var xform = Transform(unit);
        return new TidyTarget(TidyTargetKind.Disposal, unit, xform.LocalPosition.Floored(), xform.Coordinates);
    }
}
