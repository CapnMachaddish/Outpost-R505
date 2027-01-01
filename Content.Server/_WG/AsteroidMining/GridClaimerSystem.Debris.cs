using Content.Server.Atmos.EntitySystems;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems.Debris;
using Content.Server.Worldgen.Systems.GC;

namespace Content.Server._Mono.GridClaimer;

public sealed partial class GridClaimerSystem
{
    [Dependency] private AtmosphereSystem _wgAtmos = default!;
    [Dependency] private DebrisFeaturePlacerSystem _wgDebris = default!;

    private void WGInitializeDebris()
    {
        SubscribeLocalEvent<ClaimableGridComponent, TryCancelGC>(OnTryCancelGC);
    }

    /// <summary>Keeps a claimed grid that was already queued for collection when its chunk last unloaded.</summary>
    private void OnTryCancelGC(Entity<ClaimableGridComponent> ent, ref TryCancelGC args)
    {
        args.Cancelled |= ent.Comp.Claimed;
    }

    /// <summary>Takes a newly claimed grid off its world chunk and gives it an atmosphere, so a base on it is kept and holds air.</summary>
    /// <returns>Whether it was worldgen debris.</returns>
    private bool WGTakeGrid(Entity<ClaimableGridComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return false;

        var debris = HasComp<OwnedDebrisComponent>(ent);
        ent.Comp.WGFieldDebris = _wgDebris.GetDebrisOwner(ent) != null;
        _wgDebris.ReleaseDebris(ent);
        _wgAtmos.WgGiveAtmosphere(ent);
        return debris;
    }

    /// <summary>Hands a grid nobody claims any more to the world chunk it is in, so it unloads with it again.</summary>
    private void WGReturnGrid(Entity<ClaimableGridComponent> ent)
    {
        if (!ent.Comp.WGFieldDebris || TerminatingOrDeleted(ent))
            return;

        ent.Comp.WGFieldDebris = false;
        _wgDebris.ReturnDebris(ent);
    }
}
