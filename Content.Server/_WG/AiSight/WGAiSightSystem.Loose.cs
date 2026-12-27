using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.AiSight;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Map;

namespace Content.Server._WG.AiSight;

/// <summary>
/// An AI whose core is loose has no eye and looks out of the core itself, on any ship or none. Its ship's
/// cameras don't count for it then. People round it who aren't within its few tiles, or are behind a wall, get a layer of
/// their own (<see cref="WGAiSightLayer.Far"/>) that only its eye doesn't take, so another AI aboard isn't affected. An AI that
/// sleeps, as its core has no power, sees nobody at all.
/// </summary>
public sealed partial class WGAiSightSystem
{
    /// <summary>How far round a core people are looked at, in tiles. More than a client is sent at a zoom of 1.</summary>
    private const float LooseReach = 35f;

    [Dependency] private ExamineSystemShared _examine = default!;

    /// <summary>AIs that look out of their core.</summary>
    private readonly HashSet<EntityUid> _loose = new();
    private readonly HashSet<EntityUid> _looseNow = new();

    /// <summary>People who carry the layer now.</summary>
    private readonly HashSet<EntityUid> _far = new();
    private readonly HashSet<EntityUid> _farNow = new();
    private readonly HashSet<EntityUid> _beside = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly List<MapCoordinates> _looseAt = new();
    private TimeSpan _nextLoose;

    /// <summary>Takes in who looks out of a core now, as <see cref="FindAwake"/> found them.</summary>
    private void UpdateLoose()
    {
        if (_loose.SetEquals(_looseNow))
            return;

        var before = new List<EntityUid>(_loose);
        _loose.Clear();
        _loose.UnionWith(_looseNow);
        foreach (var ai in before)
        {
            RefreshEye(ai);
        }

        foreach (var ai in _loose)
        {
            RefreshEye(ai);
        }

        LookFromCores();
    }

    private bool IsRoundLooseCore(MapCoordinates place)
    {
        foreach (var at in _looseAt)
        {
            if (at.InRange(place, LooseReach))
                return true;
        }

        return false;
    }

    /// <summary>Shows each AI without an eye who is beside its core, unless it sleeps, and keeps everybody else round it from being sent.</summary>
    private void LookFromCores()
    {
        _nextLoose = _timing.CurTime + LookInterval;
        _farNow.Clear();
        _beside.Clear();
        _looseAt.Clear();
        foreach (var ai in _loose)
        {
            if (TerminatingOrDeleted(ai) || !_stationAi.WGTryGetCore(ai, out var core))
                continue;

            var at = _transform.GetMapCoordinates(core.Owner);
            if (at.MapId == MapId.Nullspace)
                continue;

            _looseAt.Add(at);
            var asleep = HasComp<WGAiAsleepComponent>(ai);
            _mobs.Clear();
            _lookup.GetEntitiesInRange(at, LooseReach, _mobs, LookupFlags.All);
            foreach (var mob in _mobs)
            {
                if (!IsSomebody(mob))
                    continue;

                if (!asleep && _examine.InRangeUnOccluded(at, _transform.GetMapCoordinates(mob.Owner), SharedStationAiSystem.WGNearSight, null))
                    _beside.Add(mob);
                else
                    _farNow.Add(mob);
            }
        }

        _farNow.ExceptWith(_beside);
        foreach (var person in new List<EntityUid>(_far))
        {
            if (_farNow.Contains(person))
                continue;

            _far.Remove(person);
            if (!TerminatingOrDeleted(person))
                _visibility.RemoveLayer(person, (ushort) WGAiSightLayer.Far);
        }

        foreach (var person in _farNow)
        {
            if (_far.Add(person))
                _visibility.AddLayer(person, (ushort) WGAiSightLayer.Far);
        }
    }
}
