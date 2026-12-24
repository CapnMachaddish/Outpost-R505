using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDwarf;

/// <summary>A forge that a <see cref="WGSmithComponent"/> body can hammer metal at.</summary>
[RegisterComponent, Access(typeof(WGForgeWorkSystem))]
public sealed partial class WGForgeComponent : Component
{
    /// <summary>The metal on it now.</summary>
    [ViewVariables]
    public EntityUid? Piece;
}

/// <summary>A body that knows how to work metal by hand.</summary>
[RegisterComponent, Access(typeof(WGForgeWorkSystem))]
public sealed partial class WGSmithComponent : Component
{
    [DataField]
    public EntProtoId PiecePrototype = "WGForgePiece";

    /// <summary>Blows each piece needs, about 45 seconds' worth.</summary>
    [DataField]
    public int Blows = 10;

    /// <summary>Blows on time for a piece to come out at all, and for a fine one.</summary>
    [DataField]
    public int PlainHits = 5;

    [DataField]
    public int FineHits = 9;

    /// <summary>How far from the brightest glow a blow is still on time, in seconds.</summary>
    [DataField]
    public float Window = 0.35f;

    /// <summary>The least and the most seconds between one glow and the next.</summary>
    [DataField]
    public float MinGap = 3.4f;

    [DataField]
    public float MaxGap = 5.4f;

    /// <summary>How far the smith can stand from the metal, in tiles.</summary>
    [DataField]
    public float Reach = 2f;

    /// <summary>The metal this body is working on.</summary>
    [ViewVariables]
    public EntityUid? Piece;
}

/// <summary>Something hammered out by hand, and how well.</summary>
[RegisterComponent, Access(typeof(WGForgeWorkSystem))]
public sealed partial class WGForgedGoodComponent : Component
{
    [DataField]
    public bool Fine;
}
