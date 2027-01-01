using System.Linq;
using Content.Shared._WG.Weapons.Ranged.Events;
using Robust.Shared.Physics;

namespace Content.Shared._WG.Weapons.Ranged.Systems;

/// <summary>Takes a ship gun's own grid out of what its beam can hit, as shells already pass through it.</summary>
public sealed partial class WGOwnHullBeamSystem : EntitySystem
{
    /// <summary>The hits left once the gun's own grid is passed over. A beam thrown back from another grid keeps them all.</summary>
    public IEnumerable<RayCastResults> SiftBeam(IEnumerable<RayCastResults> hits, EntityUid gun, EntityUid? shooter)
    {
        if (!TryComp(gun, out TransformComponent? xform) || xform.GridUid is not { } grid)
            return hits;

        // A reflected beam names whatever threw it back as its shooter.
        if (shooter is { } source && source != gun && CompOrNull<TransformComponent>(source)?.GridUid != grid)
            return hits;

        var ev = new WGOwnHullBeamEvent();
        RaiseLocalEvent(gun, ref ev);
        return ev.Passes ? hits.Where(hit => Transform(hit.HitEntity).GridUid != grid) : hits;
    }
}
