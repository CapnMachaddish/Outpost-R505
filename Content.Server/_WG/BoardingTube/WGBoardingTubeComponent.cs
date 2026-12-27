using Content.Server._WG.DockingTube;
using Robust.Shared.Map;
using System.Numerics;

namespace Content.Server._WG.BoardingTube;

/// <summary>How far a boarding tube has got with another ship.</summary>
public enum WGBoardingPhase : byte
{
    /// <summary>It has nothing in its grip.</summary>
    None,

    /// <summary>Pulling the last gap closed.</summary>
    Latching,

    /// <summary>Cutting through the wall.</summary>
    Cutting,

    /// <summary>The way is open.</summary>
    Open,
}

/// <summary>
/// Makes a docking tube a boarding tube: its end grips the bare hull of another ship and cuts a hole in it. The passage is a
/// <see cref="WGDockingTubeComponent"/> like any other.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGBoardingTubeComponent : Component
{
    /// <summary>Widest gap it closes between its end and a hull, in tiles.</summary>
    [DataField]
    public float Gap = 1.2f;

    /// <summary>Furthest out of square it takes a hull, in degrees.</summary>
    [DataField]
    public float Skew = 15f;

    /// <summary>Fastest the two ships may move against each other when it latches on, in metres a second.</summary>
    [DataField]
    public float MostSpeed = 1f;

    /// <summary>Fastest they may turn against each other, in degrees a second.</summary>
    [DataField]
    public float MostSpin = 3f;

    /// <summary>Time to pull the gap closed.</summary>
    [DataField]
    public TimeSpan LatchTime = TimeSpan.FromSeconds(3);

    /// <summary>Time to cut through an ordinary wall or a window.</summary>
    [DataField]
    public TimeSpan CutTime = TimeSpan.FromSeconds(25);

    /// <summary>Damage an ordinary wall takes. A tougher one takes longer to cut, in proportion.</summary>
    [DataField]
    public float CutHealth = 1800f;

    /// <summary>Most walls it goes through one behind the other. Windows only count alone.</summary>
    [DataField]
    public int MostWalls = 2;

    /// <summary>Longest any wall takes.</summary>
    [DataField]
    public TimeSpan MostCutTime = TimeSpan.FromSeconds(45);

    /// <summary>Time to pry it off from inside the other ship with a crowbar.</summary>
    [DataField]
    public TimeSpan PryTime = TimeSpan.FromSeconds(10);

    /// <summary>Time a ship is left alone by every boarding tube after one lets go of it.</summary>
    [DataField]
    public TimeSpan Rest = TimeSpan.FromSeconds(15);

    /// <summary>Time between two warnings at the other ship's helms.</summary>
    [DataField]
    public TimeSpan NoticeTime = TimeSpan.FromSeconds(10);

    /// <summary>Time between two looks at a ship in its grip.</summary>
    [DataField]
    public TimeSpan LookTime = TimeSpan.FromSeconds(0.5);

    // The rest isn't saved: a tube lets go before its ship is.

    [ViewVariables]
    public WGBoardingPhase Phase;

    /// <summary>The ship in its grip.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>The wall or window it cuts.</summary>
    [ViewVariables]
    public EntityUid? Wall;

    /// <summary>The tile of the outermost wall on its ship, and the way from it into space.</summary>
    [ViewVariables]
    public Vector2i Tile;

    [ViewVariables]
    public Vector2i Outside;

    /// <summary>How many walls there are to cut, and how many are gone.</summary>
    [ViewVariables]
    public int Walls = 1;

    [ViewVariables]
    public int Through;

    /// <summary>The tile of the innermost wall: the same one if there is only one.</summary>
    public Vector2i InnerTile => Tile - Outside * (Walls - 1);

    /// <summary>What marks the spot on the inside of the innermost wall: the cut, then the collar.</summary>
    [ViewVariables]
    public EntityUid? Mark;

    /// <summary>What seals the hole in the outer of two walls.</summary>
    [ViewVariables]
    public EntityUid? Sleeve;

    /// <summary>Where on the other hull it took hold and how that hull lay, and where and how it ends up.</summary>
    [ViewVariables]
    public (Vector2 At, float Turn) From;

    [ViewVariables]
    public (Vector2 At, float Turn) To;

    /// <summary>Cutting done and to do.</summary>
    [ViewVariables]
    public TimeSpan Done;

    [ViewVariables]
    public TimeSpan Need;

    /// <summary>The part of it that goes into the outermost wall.</summary>
    [ViewVariables]
    public TimeSpan First;

    [AutoPausedField]
    public TimeSpan LatchedAt;

    [AutoPausedField]
    public TimeSpan NextLook;

    [AutoPausedField]
    public TimeSpan NextNotice;

    /// <summary>Everyone logged as having come through its hole.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Seen = new();
}
