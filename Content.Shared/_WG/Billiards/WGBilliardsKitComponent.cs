using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Billiards;

/// <summary>What a multi-piece table's flatpack unpacks into: each piece set out at its tile, then the kit goes.</summary>
[RegisterComponent]
public sealed partial class WGBilliardsKitComponent : Component
{
    [DataField(required: true)]
    public List<WGBilliardsKitPiece> Pieces = new();
}

/// <summary>One piece of a <see cref="WGBilliardsKitComponent"/>, in tiles from the kit.</summary>
[DataDefinition]
public sealed partial class WGBilliardsKitPiece
{
    [DataField(required: true)]
    public EntProtoId Id;

    [DataField]
    public Vector2 Offset;
}
