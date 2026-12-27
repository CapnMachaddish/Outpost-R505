using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Liquids;

/// <summary>Completes a hole at the original tile even when the tool moves.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCutIceEvent : DoAfterEvent
{
    public NetEntity Grid;
    public Vector2i Cell;

    public override DoAfterEvent Clone() => this;

    public override bool IsDuplicate(DoAfterEvent other)
    {
        return other is WGCutIceEvent cut && cut.Grid == Grid && cut.Cell == Cell;
    }
}
