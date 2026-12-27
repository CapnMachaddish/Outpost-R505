using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Inspector;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Content.Server._WG.Inspector;

public sealed partial class WGInspectorSystem
{
    /// <summary>The longest text read as a value.</summary>
    private const int MaxInput = WGInspectorFormat.MaxText;

    /// <summary>How deep lists and objects may stand in each other in a text.</summary>
    private const int MaxNesting = 16;

    /// <summary>
    /// Reads a text as a value of a type. Anything that doesn't fit is refused with a reason, before anything is written.
    /// </summary>
    private bool TryParse(Type type, WGInspectorMember? member, string text, bool isNull, out object? value, out string reason)
    {
        value = null;
        reason = string.Empty;
        var underlying = Nullable.GetUnderlyingType(type);
        if (isNull)
        {
            if (underlying != null || !type.IsValueType && member is { Nullable: true })
                return true;

            reason = Loc.GetString("wg-inspector-refuse-null");
            return false;
        }

        if (text.Length > MaxInput)
        {
            reason = Loc.GetString("wg-inspector-refuse-long", ("max", MaxInput));
            return false;
        }

        type = underlying ?? type;
        if (_members.IsHidden(type))
        {
            reason = Loc.GetString("wg-inspector-refuse-type", ("type", type.Name));
            return false;
        }

        if (PrototypeType(type, member) is { } prototype && !TryParsePrototype(prototype, text, out value, out reason))
            return false;

        if (typeof(IPrototype).IsAssignableFrom(type))
        {
            if (value == null)
                reason = Loc.GetString("wg-inspector-refuse-type", ("type", type.Name));

            return value != null;
        }

        value = null;
        if (type == typeof(string))
        {
            value = text;
            return true;
        }

        var trimmed = text.Trim();
        if (type == typeof(bool))
        {
            if (bool.TryParse(trimmed, out var flag))
            {
                value = flag;
                return true;
            }

            reason = Loc.GetString("wg-inspector-refuse-bool");
            return false;
        }

        if (type.IsEnum)
            return TryParseEnum(type, trimmed, out value, out reason);

        if (type == typeof(EntityUid) || type == typeof(NetEntity))
        {
            if (!TryParseEntity(trimmed, out var net, out var uid, out reason))
                return false;

            value = type == typeof(NetEntity) ? net : uid;
            return true;
        }

        if (type == typeof(EntityCoordinates) || type == typeof(NetCoordinates))
        {
            if (!TryParseCoordinates(trimmed, out var net, out var uid, out var position, out reason))
                return false;

            value = type == typeof(NetCoordinates) ? new NetCoordinates(net, position) : new EntityCoordinates(uid, position);
            return true;
        }

        if (TryParseNumber(type, trimmed, out value, out var isNumber, out reason) || isNumber)
            return value != null;

        return TryParseNode(type, text, out value, out reason);
    }

    private bool TryParsePrototype(Type prototype, string text, out object? value, out string reason)
    {
        value = null;
        reason = string.Empty;
        if (!ProtoMan.TryGetKindFrom(prototype, out var kind))
        {
            reason = Loc.GetString("wg-inspector-refuse-type", ("type", prototype.Name));
            return false;
        }

        if (ProtoMan.TryIndex(prototype, text, out var found))
        {
            value = found;
            return true;
        }

        reason = Loc.GetString("wg-inspector-refuse-prototype", ("kind", kind), ("id", Shorten(text)));
        return false;
    }

    private bool TryParseEnum(Type type, string text, out object? value, out string reason)
    {
        value = null;
        reason = string.Empty;
        var flags = type.IsDefined(typeof(FlagsAttribute), false);
        var names = Enum.GetNames(type);

        // Only names: a bare number could be a value the enum doesn't have.
        var parts = flags ? text.Split(',', StringSplitOptions.TrimEntries) : new[] { text };
        if (parts.All(part => names.Contains(part, StringComparer.OrdinalIgnoreCase)) && Enum.TryParse(type, text, true, out value))
            return true;

        value = null;
        if (flags && text == "0")
        {
            value = Enum.ToObject(type, 0);
            return true;
        }

        reason = Loc.GetString("wg-inspector-refuse-enum", ("names", Shorten(string.Join(", ", names))));
        return false;
    }

    private bool TryParseEntity(string text, out NetEntity net, out EntityUid uid, out string reason)
    {
        net = NetEntity.Invalid;
        uid = EntityUid.Invalid;
        reason = string.Empty;
        if (text == "0")
            return true;

        if (!NetEntity.TryParse(text, out net))
        {
            reason = Loc.GetString("wg-inspector-refuse-entity-number");
            return false;
        }

        if (TryGetEntity(net, out var found) && Exists(found))
        {
            uid = found.Value;
            return true;
        }

        reason = Loc.GetString("wg-inspector-refuse-entity", ("entity", net.ToString()));
        return false;
    }

    private bool TryParseCoordinates(string text, out NetEntity net, out EntityUid uid, out Vector2 position, out string reason)
    {
        net = NetEntity.Invalid;
        uid = EntityUid.Invalid;
        position = default;
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 3 || !TryFinite(parts[1], out var x) || !TryFinite(parts[2], out var y))
        {
            reason = Loc.GetString("wg-inspector-refuse-coordinates");
            return false;
        }

        position = new Vector2(x, y);
        if (!TryParseEntity(parts[0], out net, out uid, out reason))
            return false;

        if (HasComp<TransformComponent>(uid))
            return true;

        reason = Loc.GetString("wg-inspector-refuse-coordinates");
        return false;
    }

    private static bool TryFinite(string text, out float value)
    {
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
    }

    /// <summary>Reads the number types. <paramref name="isNumber"/> says whether the type is one of them at all.</summary>
    private bool TryParseNumber(Type type, string text, out object? value, out bool isNumber, out string reason)
    {
        const NumberStyles whole = NumberStyles.Integer;
        const NumberStyles any = NumberStyles.Float;
        var culture = CultureInfo.InvariantCulture;
        isNumber = true;
        value = null;
        reason = string.Empty;
        string? range = null;
        switch (Type.GetTypeCode(type))
        {
            case TypeCode.Single:
                value = float.TryParse(text, any, culture, out var f) && float.IsFinite(f) ? f : null;
                break;
            case TypeCode.Double:
                value = double.TryParse(text, any, culture, out var d) && double.IsFinite(d) ? d : null;
                break;
            case TypeCode.Decimal:
                value = decimal.TryParse(text, any, culture, out var m) ? m : null;
                break;
            case TypeCode.Byte:
                value = byte.TryParse(text, whole, culture, out var u8) ? u8 : null;
                range = Range(byte.MinValue, byte.MaxValue);
                break;
            case TypeCode.SByte:
                value = sbyte.TryParse(text, whole, culture, out var i8) ? i8 : null;
                range = Range(sbyte.MinValue, sbyte.MaxValue);
                break;
            case TypeCode.Int16:
                value = short.TryParse(text, whole, culture, out var i16) ? i16 : null;
                range = Range(short.MinValue, short.MaxValue);
                break;
            case TypeCode.UInt16:
                value = ushort.TryParse(text, whole, culture, out var u16) ? u16 : null;
                range = Range(ushort.MinValue, ushort.MaxValue);
                break;
            case TypeCode.Int32:
                value = int.TryParse(text, whole, culture, out var i32) ? i32 : null;
                range = Range(int.MinValue, int.MaxValue);
                break;
            case TypeCode.UInt32:
                value = uint.TryParse(text, whole, culture, out var u32) ? u32 : null;
                range = Range(uint.MinValue, uint.MaxValue);
                break;
            case TypeCode.Int64:
                value = long.TryParse(text, whole, culture, out var i64) ? i64 : null;
                range = Range(long.MinValue, long.MaxValue);
                break;
            case TypeCode.UInt64:
                value = ulong.TryParse(text, whole, culture, out var u64) ? u64 : null;
                range = Range(ulong.MinValue, ulong.MaxValue);
                break;
            default:
                isNumber = false;
                return false;
        }

        if (value != null)
            return true;

        reason = range == null ? Loc.GetString("wg-inspector-refuse-number") : range;
        return false;

        string Range(object min, object max)
        {
            return Loc.GetString("wg-inspector-refuse-whole",
                ("min", Convert.ToString(min, culture)!),
                ("max", Convert.ToString(max, culture)!));
        }
    }

    /// <summary>Reads everything else the way prototypes are read, checked first by the same rules as the linter.</summary>
    private bool TryParseNode(Type type, string text, out object? value, out string reason)
    {
        value = null;
        reason = string.Empty;
        try
        {
            DataNode node = new ValueDataNode(text.Trim());
            if (!type.IsValueType)
            {
                if (!IsPlain(text))
                {
                    reason = Loc.GetString("wg-inspector-refuse-yaml", ("max", MaxNesting));
                    return false;
                }

                var stream = new YamlStream();
                stream.Load(new StringReader(text));
                if (stream.Documents.Count != 1)
                {
                    reason = Loc.GetString("wg-inspector-refuse-format", ("type", type.Name));
                    return false;
                }

                node = stream.Documents[0].RootNode.ToDataNode();
            }

            if (_serialization.ValidateNode(type, node).GetErrors().FirstOrDefault() is { } error)
            {
                reason = Loc.GetString("wg-inspector-refuse-format-why", ("type", type.Name), ("why", Shorten(error.ErrorReason)));
                return false;
            }

            value = _serialization.Read(type, node, notNullableOverride: true);
        }
        catch (Exception)
        {
            // Not every reader checks before it reads.
            value = null;
        }

        if (value != null && IsFinite(value))
            return true;

        value = null;
        reason = Loc.GetString("wg-inspector-refuse-format", ("type", type.Name));
        return false;
    }

    /// <summary>Whether a text has no anchors or aliases, which can grow without end, and isn't nested too deep.</summary>
    private static bool IsPlain(string text)
    {
        var parser = new Parser(new StringReader(text));
        var depth = 0;
        while (parser.MoveNext())
        {
            switch (parser.Current)
            {
                case AnchorAlias:
                case NodeEvent { Anchor.IsEmpty: false }:
                    return false;
                case MappingStart or SequenceStart when ++depth > MaxNesting:
                    return false;
                case MappingEnd or SequenceEnd:
                    depth--;
                    break;
            }
        }

        return true;
    }

    /// <summary>Whether a position, size or angle has only real numbers in it. Anything else breaks physics for everyone.</summary>
    private static bool IsFinite(object value)
    {
        return value switch
        {
            Vector2 v => float.IsFinite(v.X) && float.IsFinite(v.Y),
            Angle a => double.IsFinite(a.Theta),
            Box2 b => float.IsFinite(b.Left) && float.IsFinite(b.Bottom) && float.IsFinite(b.Right) && float.IsFinite(b.Top),
            _ => true,
        };
    }

    private static string Shorten(string text)
    {
        return text.Length <= 200 ? text : $"{text[..200]}...";
    }
}
