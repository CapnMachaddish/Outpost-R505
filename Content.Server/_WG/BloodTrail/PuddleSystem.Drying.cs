using System.Numerics;
using Content.Server._WG.BloodTrail;
using Content.Server.Decals;
using Content.Server.Forensics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Fluids.Components;
using Robust.Shared.Map;

namespace Content.Server.Fluids.EntitySystems;

public sealed partial class PuddleSystem
{
    [Dependency] private DecalSystem _dryDecals = default!;
    [Dependency] private WGBloodDecalSystem _bloodAge = default!;
    private readonly Dictionary<EntityUid, TimeSpan> _drying = new();
    private readonly Queue<(EntityUid Puddle, TimeSpan Due)> _dryQueue = new();

    private static bool Trace(Solution mix) => mix.Volume > 0 && mix.Volume <= 5 && mix.Contents.Count == 1 &&
        mix.Contents[0].Reagent is { Prototype: "Blood", Data: null or { Count: 0 } };

    private void ScheduleBlood(EntityUid uid, Solution mix)
    {
        _drying.Remove(uid);
        if (!Trace(mix) || _dryQueue.Count >= 2048)
            return;
        var due = _timing.CurTime + TimeSpan.FromSeconds(35);
        _drying[uid] = due;
        _dryQueue.Enqueue((uid, due));
    }

    /// <summary>Only replace plain blood with a cleanable stain. Keep samples with forensic evidence intact.</summary>
    private void DryBlood()
    {
        for (var i = 0; i < 16 && _dryQueue.TryPeek(out var entry) && entry.Due <= _timing.CurTime; i++)
        {
            _dryQueue.Dequeue();
            var uid = entry.Puddle;
            if (_drying.GetValueOrDefault(uid) != entry.Due)
                continue;
            _drying.Remove(uid);
            if (!TryComp<PuddleComponent>(uid, out var puddle) || TerminatingOrDeleted(uid) ||
                !_solutionContainerSystem.TryGetSolution(uid, puddle.SolutionName, out var holder, out var mix) ||
                !Trace(mix) || TryComp<ForensicsComponent>(uid, out var data) &&
                (data.DNAs.Count + data.Fibers.Count + data.Fingerprints.Count + data.Residues.Count > 0))
                continue;
            var xf = Transform(uid);
            if (xf.GridUid is not { } grid || xf.ParentUid != grid)
                continue;
            var centre = xf.LocalPosition;
            var tint = mix.GetColor(_prototypeManager).WithAlpha(0.65f);
            var coord = new EntityCoordinates(grid, centre - new Vector2(0.5f));
            if (_dryDecals.WGAtDecalLimit(grid, coord.Position, 0.6f, 3, "WGWolfmedBloodFloor",
                    static (prefix, decal) => decal.Id.StartsWith(prefix, StringComparison.Ordinal)) ||
                !_dryDecals.TryAddDecal("WGWolfmedBloodFloor1", coord, out var id, tint, _random.NextAngle(), cleanable: true))
                continue;
            _bloodAge.Track(grid, id, centre, tint);
            _solutionContainerSystem.SplitSolution(holder.Value, mix.Volume);
        }
    }
}
