using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Events;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Planets;

/// <summary>
/// Deletes the corpses of wild animals nobody came back for. A dead animal leaves the living count, so another takes its
/// place, and each corpse is some thirty entities with its organs and solutions.
/// </summary>
public sealed partial class WGPlanetFaunaSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedMapSystem _map = default!;

    /// <summary>Metres from the nearest observer or body with a mind within which a corpse stays, as for a living animal.</summary>
    private const float CorpseRange = 96f;

    /// <summary>Most corpses deleted in one pass, five seconds apart.</summary>
    private const int CorpsesPerPass = 4;

    /// <summary>Ticks after a corpse was spawned in which what it came with was spawned too.</summary>
    private const uint BornWithSlack = 1;

    /// <summary>Dead wild animals and the ground each was born on.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _corpses = new();
    private readonly List<EntityUid> _corpsesGone = new();

    /// <summary>Where on planet ground the bodies with a mind are, their players connected or not.</summary>
    private readonly List<EntityCoordinates> _minded = new();
    private float _corpseRetire;

    private void InitializeCorpses()
    {
        Subs.CVar(_cfg, PlanetCVars.CorpseRetire, value => _corpseRetire = value, true);
        SubscribeLocalEvent<WGPlanetWildlifeComponent, PullStartedMessage>(OnPulled);
    }

    private void OnPulled(Entity<WGPlanetWildlifeComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            ent.Comp.Taken = true;
    }

    /// <summary>Starts watching an animal that died; one that was deleted is nothing to watch.</summary>
    private void NoteCorpse(EntityUid uid, EntityUid ground)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<WGPlanetWildlifeComponent>(uid, out var wildlife))
            return;

        wildlife.LastNearby = _timing.CurTime;
        _corpses[uid] = ground;
    }

    /// <summary>Deletes, a few a pass, the corpses nobody has been near for long enough and nobody has touched.</summary>
    private void RetireCorpses(IReadOnlyList<EntityCoordinates> observers)
    {
        _corpsesGone.Clear();
        FindMinded();
        var retired = 0;

        foreach (var (uid, ground) in _corpses)
        {
            // Gone, brought back to life, or somebody's: no longer watched.
            if (TerminatingOrDeleted(uid)
                || TerminatingOrDeleted(ground)
                || !TryComp<WGPlanetWildlifeComponent>(uid, out var wildlife)
                || wildlife.Taken
                || !TryComp<MobStateComponent>(uid, out var state)
                || state.CurrentState != MobState.Dead)
            {
                _corpsesGone.Add(uid);
                continue;
            }

            var xform = Transform(uid);
            if (xform.ParentUid != ground
                || _corpseRetire <= 0f
                || NearObserver(xform.Coordinates, observers, CorpseRange)
                || NearObserver(xform.Coordinates, _minded, CorpseRange))
            {
                wildlife.LastNearby = _timing.CurTime;
                continue;
            }

            if (retired >= CorpsesPerPass || (_timing.CurTime - wildlife.LastNearby).TotalSeconds < _corpseRetire)
                continue;

            // In a camp or a house somebody built: looked at again after another wait, as the floor may go.
            if (OnBuiltFloor(ground, xform.Coordinates))
            {
                wildlife.LastNearby = _timing.CurTime;
                continue;
            }

            _corpsesGone.Add(uid);
            if (HoldsForeign(uid, MetaData(uid).CreationTick.Value))
                continue;

            Log.Info($"Deleting the corpse {ToPrettyString(uid)} at {xform.Coordinates}: nobody near for {_corpseRetire:0} s.");
            QueueDel(uid);
            retired++;
        }

        foreach (var uid in _corpsesGone)
        {
            _corpses.Remove(uid);
        }
    }

    /// <summary>Lists the bodies with a mind that are on planet ground; one in a vehicle's cabin is where the vehicle is.</summary>
    private void FindMinded()
    {
        _minded.Clear();
        if (_corpses.Count == 0 || _corpseRetire <= 0f)
            return;

        var minds = AllEntityQuery<MindComponent>();
        while (minds.MoveNext(out _, out var mind))
        {
            if (mind.OwnedEntity is not { } body)
                continue;

            if (TryComp<VehicleInteriorOccupantComponent>(body, out var occupant) && Exists(occupant.Vehicle))
                body = occupant.Vehicle;

            if (TryComp(body, out TransformComponent? xform))
                AddObserver(xform, _minded);
        }
    }

    /// <summary>Whether a spot of planet ground is on or right beside a floor somebody built.</summary>
    private bool OnBuiltFloor(EntityUid ground, EntityCoordinates spot)
    {
        if (!TryComp<MapGridComponent>(ground, out var grid))
            return false;

        var tile = _map.LocalToTile(ground, grid, spot);
        return _atmos.WgHasBuiltTile(ground, tile - Vector2i.One, tile + Vector2i.One);
    }

    /// <summary>Whether anything in or on an entity is an item it was not spawned with, or has a mind.</summary>
    private bool HoldsForeign(EntityUid uid, uint born)
    {
        if (TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind)
            return true;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var made = MetaData(child).CreationTick.Value;
            if (HasComp<ItemComponent>(child) && (made < born || made > born + BornWithSlack))
                return true;

            if (HoldsForeign(child, born))
                return true;
        }

        return false;
    }
}
