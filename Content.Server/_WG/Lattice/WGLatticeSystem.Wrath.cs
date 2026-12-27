using Content.Server._WG.Pyramid;
using Content.Server._WG.Remade.Ward;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Pyramid;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Lattice;

/// <summary>Sends the Lattice's effect events and sounds.</summary>
public sealed partial class WGLatticeSystem
{
    private void InitializeWrath()
    {
        SubscribeLocalEvent<WGLatticeGlyphVisualsComponent, WGPyramidMissileEndedEvent>(OnGlyphEnded);
        SubscribeLocalEvent<WGLatticeGlyphVisualsComponent, WGPyramidMissileBlastEvent>(OnGlyphBlast);
        SubscribeLocalEvent<WGWardComponent, WGWardShatteredEvent>(OnWardShattered);
    }

    /// <summary>The armoury's defaults, for a tear on a map with no Lattice profile.</summary>
    private static readonly WGLatticeArmoury DefaultArmoury = new();

    /// <summary>Tears reality at a point for every screen on its map, and for every ear near it.</summary>
    private void Tear(MapCoordinates at, WGLatticeTear kind)
    {
        if (at.MapId == MapId.Nullspace)
            return;

        RaiseNetworkEvent(new WGLatticeTearEvent(at.MapId, at.Position, kind), Filter.BroadcastMap(at.MapId));
        var armoury = _maps.TryGetMap(at.MapId, out var map) && TryGetMapProfile(map.Value, out var profile) ? profile.Armoury : DefaultArmoury;
        var (sound, range, loudest) = kind switch
        {
            WGLatticeTear.Shield => (armoury.TearShield, 220f, 4f),
            WGLatticeTear.Rift => (armoury.Rift, 450f, 6f),
            WGLatticeTear.Shatter => (armoury.Shatter, 700f, 9f),
            _ => (armoury.TearHull, 280f, 4f),
        };
        PlayAround(at, sound, range, loudest);
    }

    /// <summary>A glyph missile ends in the Lattice's tear, not the Pyramid's rupture.</summary>
    private void OnGlyphEnded(Entity<WGLatticeGlyphVisualsComponent> ent, ref WGPyramidMissileEndedEvent args)
    {
        args.Handled = true;
        Tear(new MapCoordinates(args.At, args.Map), args.Kind == WGPyramidRupture.Hull ? WGLatticeTear.Hull : WGLatticeTear.Shield);
    }

    /// <summary>A glyph never bursts at an anchor's own door, whatever hull it meets there.</summary>
    private void OnGlyphBlast(Entity<WGLatticeGlyphVisualsComponent> ent, ref WGPyramidMissileBlastEvent args)
    {
        if (NearAnchorStation(args.At, AnchorBlastClear))
            args.Cancelled = true;
    }

    /// <summary>A Ward breaking is reality reasserting itself round the Scion.</summary>
    private void OnWardShattered(Entity<WGWardComponent> ent, ref WGWardShatteredEvent args)
    {
        Tear(_transform.GetMapCoordinates(ent), WGLatticeTear.Shatter);
    }
}
