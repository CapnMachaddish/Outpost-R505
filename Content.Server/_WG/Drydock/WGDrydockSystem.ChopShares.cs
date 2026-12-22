using Content.Server._WG.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Robust.Server.Physics;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Pieces of a ship at a chop shop. A piece joins the ship's station and so reads as the same vessel, so each split divides
/// the ship's one payout between the hull and its pieces by their tiles.
/// </summary>
public sealed partial class WGDrydockSystem
{
    private void InitializeChopShares()
    {
        SubscribeLocalEvent<GridSplitEvent>(OnShipSplit);
        SubscribeLocalEvent<WGChopShareComponent, EntityTerminatingEvent>(OnPieceLost);
        SubscribeLocalEvent<ShipSoldEvent>(OnChoppedShipSold);
    }

    private void OnShipSplit(ref GridSplitEvent args)
    {
        var hull = args.Grid;
        // A grid with no list price is paid by the fittings each piece holds, which already divides it.
        if (TerminatingOrDeleted(hull) || !TryComp<WGChopShareComponent>(hull, out var held) && ListPrice(hull) == null)
            return;

        var value = held?.Value ?? ChopValue(hull);
        held ??= AddComp<WGChopShareComponent>(hull);

        // A voucher ship's owner can't break it, but nothing marks its pieces as theirs. A hull a chop shop has started on
        // has its payout fixed. Both keep all of their share.
        var keeps = CompOrNull<ShuttleDeedComponent>(hull)?.PurchasedWithVoucher == true
                    || CompOrNull<WGHulkComponent>(hull)?.ChopTotal != null;
        var tiles = FilledTiles(hull);
        foreach (var piece in args.NewGrids)
        {
            tiles += FilledTiles(piece);
        }

        var share = held.Share;
        foreach (var piece in args.NewGrids)
        {
            if (piece == hull || TerminatingOrDeleted(piece))
                continue;

            var part = EnsureComp<WGChopShareComponent>(piece);
            part.Hull = held.Hull ?? hull;
            part.Value = value;
            part.Share = keeps || tiles == 0 ? 0.0 : share * FilledTiles(piece) / tiles;
            held.Share -= part.Share;
        }
    }

    /// <summary>
    /// A piece shot to bits, tidied away or joined back on leaves its share to the hull, as tiles lost from the hull itself
    /// don't lower its pay. One a drydock has worked on doesn't.
    /// </summary>
    private void OnPieceLost(Entity<WGChopShareComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Hull is not { } hull || TerminatingOrDeleted(hull) || HasComp<WGHulkComponent>(ent)
            || !TryComp<WGChopShareComponent>(hull, out var held))
            return;

        held.Share = Math.Min(1.0, held.Share + ent.Comp.Share);
    }

    /// <summary>Books a chop shop's payment on the ship it was for, even when it was for a piece.</summary>
    private void NoteChopPaid(EntityUid ship, int amount)
    {
        var hull = CompOrNull<WGChopShareComponent>(ship)?.Hull ?? ship;
        if (!TerminatingOrDeleted(hull))
            EnsureComp<WGChopShareComponent>(hull).Paid += amount;
    }

    /// <summary>Gives a repaired hull back the shares of its pieces, except those a drydock has worked on.</summary>
    public void ReturnShares(EntityUid hull)
    {
        if (!TryComp<WGChopShareComponent>(hull, out var held) || held.Hull != null)
            return;

        var pieces = AllEntityQuery<WGChopShareComponent>();
        while (pieces.MoveNext(out var uid, out var part))
        {
            if (part.Hull != hull || TerminatingOrDeleted(uid) || HasComp<WGHulkComponent>(uid))
                continue;

            held.Share = Math.Min(1.0, held.Share + part.Share);
            part.Share = 0.0;
        }
    }

    /// <summary>A sold ship is paid for, so its pieces have nothing left to claim.</summary>
    private void OnChoppedShipSold(ref ShipSoldEvent args)
    {
        var pieces = AllEntityQuery<WGChopShareComponent>();
        while (pieces.MoveNext(out var uid, out var part))
        {
            if (part.Hull != args.Shuttle)
                continue;

            part.Share = 0.0;
            if (TryComp<WGHulkComponent>(uid, out var hulk) && hulk.ChopTotal != null)
                hulk.ChopTotal = hulk.ChopPaid;
        }
    }

    private int FilledTiles(EntityUid grid)
    {
        return TryComp<MapGridComponent>(grid, out var comp) ? _map.GetFilledTileCount((grid, comp)) : 0;
    }
}
