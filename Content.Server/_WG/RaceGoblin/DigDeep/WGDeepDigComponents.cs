using Content.Shared.EntityTable;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceGoblin.DigDeep;

/// <summary>Climbs into bins to see what was thrown out by mistake.</summary>
[RegisterComponent]
public sealed partial class WGDeepDiggerComponent : Component
{
    [DataField]
    public TimeSpan DigTime = TimeSpan.FromSeconds(15);

    /// <summary>The wait after a dig that reached the bottom, whichever bin is next.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(5);

    [DataField]
    public ProtoId<EntityTablePrototype> Finds = "WGGoblinDeepDig";

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("storageRustle");

    [DataField]
    public TimeSpan SoundEvery = TimeSpan.FromSeconds(2.5);

    /// <summary>How far off the digging is heard, in tiles.</summary>
    [DataField]
    public float SoundRange = 8f;
}

/// <summary>
/// A bin that came with its map, so people have thrown things into it. One that was built, unpacked or spawned later has
/// nothing at the bottom. It is worked out anew whenever a map is loaded, so it isn't saved.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGDeepBinComponent : Component
{
    /// <summary>Someone has been to the bottom of it.</summary>
    [ViewVariables]
    public bool Dug;

    /// <summary>The grid it came with. It pays only while it stands there.</summary>
    [ViewVariables]
    public EntityUid? Home;
}

/// <summary>A ship that somebody owns or once owned. Its bins never pay, or a bought ship would be a supply of them.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGOnceOwnedShipComponent : Component;
