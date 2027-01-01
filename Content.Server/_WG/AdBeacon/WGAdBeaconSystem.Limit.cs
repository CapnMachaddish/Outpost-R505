using Content.Shared._WG.AdBeacon;
using Content.Shared._WG.EngineCompat;
using Content.Shared.Construction.Components;
using Content.Shared.Popups;

namespace Content.Server._WG.AdBeacon;

/// <summary>Keeps a ship to one anchored beacon, and so to one switched on. Stations have no limit.</summary>
public sealed partial class WGAdBeaconSystem
{
    [Dependency] private SharedWGReanchorSystem _reanchor = default!;

    private readonly List<EntityUid> _movedGrid = new();

    private void InitializeLimit()
    {
        SubscribeLocalEvent<WGAdBeaconComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGAdBeaconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<WGAdBeaconComponent, AnchorAttemptEvent>(OnAnchorAttempt);
    }

    private void OnMapInit(Entity<WGAdBeaconComponent> beacon, ref MapInitEvent args)
    {
        TurnAway(beacon);
    }

    private void OnAnchorChanged(Entity<WGAdBeaconComponent> beacon, ref AnchorStateChangedEvent args)
    {
        // The engine needs a beacon to stay anchored while its grid joins or leaves another.
        if (_reanchor.IsReanchoring(beacon))
        {
            if (args.Anchored)
                _movedGrid.Add(beacon);

            return;
        }

        if (!args.Anchored)
        {
            TrySetEnabled(beacon, false);
            return;
        }

        // A wrench can start before the other beacon is anchored.
        if (LifeStage(beacon) >= EntityLifeStage.MapInitialized)
            TurnAway(beacon);
    }

    private void OnAnchorAttempt(Entity<WGAdBeaconComponent> beacon, ref AnchorAttemptEvent args)
    {
        if (args.Cancelled || !ShipHasOtherBeacon(beacon))
            return;

        Refuse(beacon, args.User, "wg-ad-beacon-popup-one-per-ship");
        args.Cancel();
    }

    /// <summary>Applies the limit to beacons whose grid joined or left another.</summary>
    private void CheckMovedBeacons()
    {
        foreach (var beacon in _movedGrid)
        {
            if (!TerminatingOrDeleted(beacon))
                TurnAway(beacon);
        }

        _movedGrid.Clear();
    }

    /// <summary>Unanchors a beacon that came down on a ship with another.</summary>
    private void TurnAway(EntityUid beacon)
    {
        var xform = Transform(beacon);
        if (!xform.Anchored || !ShipHasOtherBeacon(beacon))
            return;

        _transform.Unanchor(beacon, xform);
        _popup.PopupEntity(Loc.GetString("wg-ad-beacon-popup-one-per-ship"), beacon, PopupType.MediumCaution);
    }

    private bool ShipHasOtherBeacon(EntityUid beacon)
    {
        if (Transform(beacon).GridUid is not { } ship || _playerShips.IsStation(ship))
            return false;

        var query = AllEntityQuery<WGAdBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var other, out _, out var xform))
        {
            if (other != beacon && xform.Anchored && xform.GridUid == ship && !TerminatingOrDeleted(other))
                return true;
        }

        return false;
    }
}
