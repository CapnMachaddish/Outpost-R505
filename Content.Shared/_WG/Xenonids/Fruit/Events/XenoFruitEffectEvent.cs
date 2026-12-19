using Robust.Shared.Serialization;

namespace Content.Shared._WG.Xenonids.Fruit.Events;

// Events for fruits that need them
[Serializable, NetSerializable]
public sealed partial class XenoFruitEffectRegenEvent : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }
}

[Serializable, NetSerializable]
public sealed partial class XenoFruitEffectPlasmaEvent : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }
}
