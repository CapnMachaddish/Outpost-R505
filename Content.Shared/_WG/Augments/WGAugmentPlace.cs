using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.BodyRig;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Shared._WG.Augments;

/// <summary>
/// A place an augment goes: a slot, and which of the body's limbs there. A custom body can have several; the first is
/// 0 and is the only one other bodies have. Written as "LeftArm", and "LeftArm#2" for the second.
/// </summary>
[Serializable, NetSerializable, CopyByRef]
public readonly record struct WGAugmentPlace(WGAugmentSlot Slot, byte Index = 0) : IComparable<WGAugmentPlace>
{
    private const char Separator = '#';

    public static implicit operator WGAugmentPlace(WGAugmentSlot slot) => new(slot);

    public int CompareTo(WGAugmentPlace other)
    {
        var slot = Slot.CompareTo(other.Slot);
        return slot != 0 ? slot : Index.CompareTo(other.Index);
    }

    public override string ToString() => Numbered(Slot.ToString(), Index);

    public static bool TryParse(string text, out WGAugmentPlace place)
    {
        place = default;
        if (!TryNumber(text, out var name, out var index)
            || !Enum.TryParse<WGAugmentSlot>(name, out var slot)
            || !Enum.IsDefined(slot))
            return false;

        place = new WGAugmentPlace(slot, index);
        return true;
    }

    /// <summary>A name with the number of the limb it is for, left out for the first.</summary>
    internal static string Numbered(string name, byte index) => index == 0 ? name : $"{name}{Separator}{index + 1}";

    /// <summary>Takes a name and its number apart; false for a number no limb has.</summary>
    internal static bool TryNumber(string text, [NotNullWhen(true)] out string? name, out byte index)
    {
        name = text;
        index = 0;
        var at = text.IndexOf(Separator);
        if (at < 0)
            return true;

        name = text[..at];
        if (!byte.TryParse(text[(at + 1)..], out var number) || number < 2 || number > BodyRigRules.MaxPartsCap)
            return false;

        index = (byte) (number - 1);
        return true;
    }
}

/// <summary>An augment and which of the body's limbs in its slot it is for. Written as the augment, with "#2" for the second.</summary>
[Serializable, NetSerializable, CopyByRef]
public readonly record struct WGAugmentPick(ProtoId<WGAugmentPrototype> Augment, byte Index = 0)
{
    public static implicit operator WGAugmentPick(ProtoId<WGAugmentPrototype> augment) => new(augment);

    public static implicit operator WGAugmentPick(string augment) => new(augment);

    public override string ToString() => WGAugmentPlace.Numbered(Augment.Id, Index);

    public static bool TryParse(string text, out WGAugmentPick pick)
    {
        pick = default;
        if (!WGAugmentPlace.TryNumber(text, out var id, out var index) || id.Length == 0)
            return false;

        pick = new WGAugmentPick(id, index);
        return true;
    }
}

/// <summary>Reads and writes places and picks as text, as exported characters hold them.</summary>
[TypeSerializer]
public sealed class WGAugmentPlaceSerializer : ITypeSerializer<WGAugmentPlace, ValueDataNode>, ITypeSerializer<WGAugmentPick, ValueDataNode>
{
    ValidationNode ITypeValidator<WGAugmentPlace, ValueDataNode>.Validate(ISerializationManager serializationManager,
        ValueDataNode node,
        IDependencyCollection dependencies,
        ISerializationContext? context)
    {
        return WGAugmentPlace.TryParse(node.Value, out _)
            ? new ValidatedValueNode(node)
            : new ErrorNode(node, $"{node.Value} is not a place for an augment.");
    }

    ValidationNode ITypeValidator<WGAugmentPick, ValueDataNode>.Validate(ISerializationManager serializationManager,
        ValueDataNode node,
        IDependencyCollection dependencies,
        ISerializationContext? context)
    {
        return WGAugmentPick.TryParse(node.Value, out _)
            ? new ValidatedValueNode(node)
            : new ErrorNode(node, $"{node.Value} is not an augment.");
    }

    public WGAugmentPlace Read(ISerializationManager serializationManager,
        ValueDataNode node,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx,
        ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<WGAugmentPlace>? instanceProvider = null)
    {
        return WGAugmentPlace.TryParse(node.Value, out var place)
            ? place
            : throw new InvalidMappingException($"{node.Value} is not a place for an augment.");
    }

    public WGAugmentPick Read(ISerializationManager serializationManager,
        ValueDataNode node,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx,
        ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<WGAugmentPick>? instanceProvider = null)
    {
        return WGAugmentPick.TryParse(node.Value, out var pick)
            ? pick
            : throw new InvalidMappingException($"{node.Value} is not an augment.");
    }

    public DataNode Write(ISerializationManager serializationManager,
        WGAugmentPlace value,
        IDependencyCollection dependencies,
        bool alwaysWrite = false,
        ISerializationContext? context = null)
    {
        return new ValueDataNode(value.ToString());
    }

    public DataNode Write(ISerializationManager serializationManager,
        WGAugmentPick value,
        IDependencyCollection dependencies,
        bool alwaysWrite = false,
        ISerializationContext? context = null)
    {
        return new ValueDataNode(value.ToString());
    }
}
