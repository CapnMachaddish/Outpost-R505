using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.SprayPainting;

[Serializable, NetSerializable]
public sealed class SprayPainterDecalPickedMessage : BoundUserInterfaceMessage
{
    public readonly string? Id;

    public SprayPainterDecalPickedMessage(string? id)
    {
        Id = id;
    }
}

[Serializable, NetSerializable]
public sealed class SprayPainterPaintColorMessage : BoundUserInterfaceMessage
{
    public readonly Color Color;

    public SprayPainterPaintColorMessage(Color color)
    {
        Color = color;
    }
}

[Serializable, NetSerializable]
public sealed class SprayPainterRemovePaintMessage : BoundUserInterfaceMessage
{
    public readonly bool Remove;

    public SprayPainterRemovePaintMessage(bool remove)
    {
        Remove = remove;
    }
}

[Serializable, NetSerializable]
public sealed class SprayPainterAllowDuplicateDecalsMessage : BoundUserInterfaceMessage
{
    public readonly bool Allow;

    public SprayPainterAllowDuplicateDecalsMessage(bool allow)
    {
        Allow = allow;
    }
}

[Serializable, NetSerializable]
public sealed partial class SprayPaintingDoAfterEvent : DoAfterEvent
{
    [DataField]
    public Color Color;

    [DataField]
    public bool Clear;

    public SprayPaintingDoAfterEvent(Color color, bool clear = false)
    {
        Color = color;
        Clear = clear;
    }

    public override DoAfterEvent Clone() => this;
}
