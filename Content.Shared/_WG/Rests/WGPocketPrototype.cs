using System.Numerics;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.PlanetPois;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Rests;

/// <summary>A kind of pocket: the star system found behind a Rest's rift, and where in it the way back stands.</summary>
[Prototype("wgPocket")]
public sealed partial class WGPocketPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The star and the worlds round it. A world whose type has a planet surface can be landed on.</summary>
    [DataField(required: true)]
    public ProtoId<StarSystemPrototype> System;

    /// <summary>What the pocket's map is called.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>How far from its star the way back stands, in metres. The wrecks lie round it.</summary>
    [DataField]
    public float RiftDistance = 3500f;

    /// <summary>The backdrop behind it.</summary>
    [DataField]
    public string Parallax = "MonkeNebula";

    /// <summary>Which pieces of the Coda's song fill it and its worlds (the wgCodaSong source); none when unset.</summary>
    [DataField]
    public string? Song;

    /// <summary>How wrong its singers are, 0 to 1.</summary>
    [DataField]
    public float SongTurned;

    /// <summary>How near the song sounds, 0 to 1, in the pocket and on its worlds.</summary>
    [DataField]
    public float SongNear = 0.45f;

    /// <summary>How likely a Rest's pocket is this one, among those no other Rest on its map has.</summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>Where its star is seen from the sector, circling the black hole; none for a pocket not seen.</summary>
    [DataField]
    public WGSectorStarOrbit? Orbit;

    /// <summary>The colour its rift glows and shows as on a scanner; the rift's own violet when unset.</summary>
    [DataField]
    public Color? RiftColor;

    /// <summary>Named hulls found adrift in it, such as those of the navy that was lost there; none when empty.</summary>
    [DataField]
    public List<ProtoId<VesselPrototype>> Derelicts = new();

    [DataField]
    public int MinDerelicts = 1;

    [DataField]
    public int MaxDerelicts = 2;

    /// <summary>How a derelict is found: what is left of its crew and its hold.</summary>
    [DataField]
    public ProtoId<WGWreckThemePrototype> DerelictTheme = "WGWreckThemeAdrift";
}

/// <summary>A pocket's star as the sector sees it: far off, circling the black hole.</summary>
[DataDefinition]
public sealed partial class WGSectorStarOrbit
{
    /// <summary>How far from the black hole it circles, in kilometres.</summary>
    [DataField]
    public float Radius = 100f;

    /// <summary>How long one turn takes, in minutes.</summary>
    [DataField]
    public float Period = 60f;

    /// <summary>Where on its circle it stands when the server starts, in degrees.</summary>
    [DataField]
    public float Phase;

    /// <summary>Its drawn radius, in metres for each solar radius.</summary>
    [DataField]
    public float Size = WGSectorStars.Scale;
}

/// <summary>Where the pockets' stars stand in the sector's sky, the same on the server and every client.</summary>
public static class WGSectorStars
{
    /// <summary>The share of the way from a viewer to a star at which it is drawn: from the middle the stars stand 25 to 50 m off, clear of the black hole's disc.</summary>
    public const float Parallax = 0.0002f;

    /// <summary>A star's drawn radius, in metres for each solar radius.</summary>
    public const float Scale = 0.45f;

    /// <summary>Where a star stands on its orbit round a centre after so many seconds of server time.</summary>
    public static Vector2 PositionAt(WGSectorStarOrbit orbit, Vector2 centre, double seconds)
    {
        var turns = orbit.Period > 0f ? seconds / (orbit.Period * 60.0) : 0.0;
        var angle = orbit.Phase * Math.PI / 180.0 + turns * 2.0 * Math.PI;
        return centre + new Vector2((float) Math.Cos(angle), (float) Math.Sin(angle)) * orbit.Radius * 1000f;
    }

    /// <summary>Where a star is drawn for a viewer: a share of the way from the eye to where it stands.</summary>
    public static Vector2 SeenAt(Vector2 eye, Vector2 star, float parallax = Parallax)
    {
        return eye + (star - eye) * parallax;
    }
}
