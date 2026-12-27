using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVox.NestKit;

/// <summary>A flatpack that only unpacks in a small sealed room with no pipes in the way.</summary>
[RegisterComponent, Access(typeof(WGNestKitSystem))]
public sealed partial class WGNestKitPackComponent : Component
{
    /// <summary>The most tiles the room may have.</summary>
    [DataField]
    public int MaxRoom = 60;

    /// <summary>The tiles that must have no pipes, from the flatpack's own.</summary>
    [DataField(required: true)]
    public List<Vector2i> Tiles = new();
}

/// <summary>What the flatpack unpacks into: sets out its pieces, then goes.</summary>
[RegisterComponent, Access(typeof(WGNestKitSystem))]
public sealed partial class WGNestKitComponent : Component
{
    [DataField(required: true)]
    public List<WGNestPiece> Pieces = new();
}

/// <summary>One piece of a nest, in tiles from the kit.</summary>
[DataDefinition]
public sealed partial class WGNestPiece
{
    [DataField(required: true)]
    public EntProtoId Id;

    [DataField]
    public Vector2 Offset;

    [DataField]
    public Direction Facing = Direction.South;

    /// <summary>Whether it is fastened to its tile, as a canister is to its port.</summary>
    [DataField]
    public bool Anchor;
}

/// <summary>
/// The vent or the scrubber of a nest. It stands still unless a powered nest alarm it is linked to hangs on a wall of the
/// sealed room it is in.
/// </summary>
[RegisterComponent, Access(typeof(WGNestKitSystem))]
public sealed partial class WGNestMachineComponent : Component
{
    /// <summary>Whether an alarm watches over it.</summary>
    [DataField]
    public bool Watched;

    /// <summary>Whether it is switched on for the time an alarm watches over it.</summary>
    [DataField]
    public bool Wanted = true;

    /// <summary>The most tiles its room may have.</summary>
    [DataField]
    public int MaxRoom = 60;
}

/// <summary>A nest's air alarm in its wrapping. Used on a wall, it hangs there and starts the machines.</summary>
[RegisterComponent, Access(typeof(WGNestKitSystem))]
public sealed partial class WGNestAlarmPackComponent : Component
{
    [DataField]
    public EntProtoId Alarm = "WGNestAirAlarm";

    [DataField]
    public TimeSpan HangTime = TimeSpan.FromSeconds(3);
}

/// <summary>An air alarm that tells people who breathe oxygen about the air in a nest.</summary>
[RegisterComponent, Access(typeof(WGNestKitSystem))]
public sealed partial class WGNestAlarmComponent : Component
{
    /// <summary>The least oxygen, in kPa, that people can breathe.</summary>
    [DataField]
    public float LeastOxygen = 16f;

    /// <summary>The most oxygen, as a share of the air, that doesn't poison a Vox.</summary>
    [DataField]
    public float MostOxygen = 0.02f;
}
