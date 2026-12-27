using System.Collections;
using System.Globalization;
using System.Text;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Inspector;

/// <summary>
/// Turns values into the text the Inspector shows. The server and the client both use it, so that equal values read the
/// same on both sides. An object that isn't a plain value is only named by its type: its own ToString can print anything.
/// </summary>
public sealed class WGInspectorFormat
{
    /// <summary>The longest text sent for one value. A longer one is cut and can't be edited.</summary>
    public const int MaxText = 2000;

    /// <summary>How many entries of a list are written out in its own row.</summary>
    private const int MaxListed = 50;

    private const int MaxCounted = 10000;

    /// <summary>Types that turned out to have no text form, so that they aren't tried on every refresh.</summary>
    private readonly HashSet<Type> _withoutText = new();

    private readonly IEntityManager _entities;
    private readonly ISerializationManager _serialization;

    public WGInspectorFormat(IEntityManager entities, ISerializationManager serialization)
    {
        _entities = entities;
        _serialization = serialization;
    }

    /// <summary>The text of any value.</summary>
    public WGInspectorValue Format(object? value)
    {
        if (value == null)
            return new WGInspectorValue { Null = true };

        if (TrySimple(value, out var text))
            return Shorten(text);

        if (value is IEnumerable list)
        {
            try
            {
                return FormatList(list);
            }
            catch (Exception)
            {
                // Such as an immutable array that was never set.
                return new WGInspectorValue { Text = TypeName(value.GetType()) };
            }
        }

        return new WGInspectorValue { Text = TypeName(value.GetType()) };
    }

    /// <summary>The text of a plain value, such as a number, an entity or a colour; false for lists and objects.</summary>
    public bool TrySimple(object value, out string text)
    {
        switch (value)
        {
            case string s:
                text = s;
                return true;
            case bool b:
                text = b ? "true" : "false";
                return true;
            case char c:
                text = c.ToString();
                return true;
            case Enum e:
                text = e.ToString();
                return true;
            case EntityUid uid:
                text = Net(uid).ToString();
                return true;
            case NetEntity net:
                text = net.ToString();
                return true;
            case EntityCoordinates coordinates:
                text = Coordinates(Net(coordinates.EntityId), coordinates.X, coordinates.Y);
                return true;
            case NetCoordinates coordinates:
                text = Coordinates(coordinates.NetEntity, coordinates.X, coordinates.Y);
                return true;
            case NetUserId user:
                text = user.ToString();
                return true;
            case IPrototype prototype:
                text = prototype.ID;
                return true;
            case GameTick tick:
                text = tick.Value.ToString(CultureInfo.InvariantCulture);
                return true;
            case FormattedMessage message:
                text = message.ToMarkup();
                return true;
        }

        text = string.Empty;
        var type = value.GetType();
        if (!type.IsValueType || _withoutText.Contains(type))
            return false;

        if ((type.IsPrimitive || value is decimal) && value is IFormattable number)
        {
            text = number.ToString(null, CultureInfo.InvariantCulture);
            return true;
        }

        if (type.IsGenericType)
        {
            var generic = type.GetGenericTypeDefinition();
            if (generic != typeof(ProtoId<>) && generic != typeof(EntProtoId<>))
                return false;
        }

        try
        {
            if (_serialization.WriteValue(type, value, true) is ValueDataNode node)
            {
                text = node.Value;
                return true;
            }
        }
        catch (Exception)
        {
            // Nothing can write this type.
        }

        _withoutText.Add(type);
        return false;
    }

    /// <summary>The network id of an entity, or the invalid one if it is gone.</summary>
    public NetEntity Net(EntityUid uid)
    {
        return _entities.TryGetNetEntity(uid, out var net) ? net.Value : NetEntity.Invalid;
    }

    /// <summary>A type's name without its namespace, with the types it is made of.</summary>
    public static string TypeName(Type type)
    {
        if (type.IsArray && type.GetElementType() is { } element)
            return $"{TypeName(element)}[]";

        var name = type.Name;
        if (!type.IsGenericType)
            return name;

        var tick = name.IndexOf('`');
        if (tick > 0)
            name = name.Substring(0, tick);

        var arguments = new List<string>();
        foreach (var argument in type.GetGenericArguments())
        {
            arguments.Add(TypeName(argument));
        }

        var joined = string.Join(", ", arguments);
        return name == "Nullable" ? $"{joined}?" : $"{name}<{joined}>";
    }

    /// <summary>A name from the code in words: "_walkSpeed" becomes "Walk Speed".</summary>
    public static string Words(string name)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c == '_')
                continue;

            if (builder.Length == 0)
            {
                builder.Append(char.ToUpperInvariant(c));
                continue;
            }

            var last = name[i - 1];
            var startsWord = char.IsUpper(c) && (!char.IsUpper(last) || i + 1 < name.Length && char.IsLower(name[i + 1]));
            if (startsWord || last == '_')
                builder.Append(' ');

            builder.Append(last == '_' ? char.ToUpperInvariant(c) : c);
        }

        return builder.Length == 0 ? name : builder.ToString();
    }

    /// <summary>What <see cref="ComponentRank"/> and <see cref="FieldRank"/> give a name the search isn't in.</summary>
    public const int NoRank = int.MaxValue;

    /// <summary>How well a search fits a component's name: the lower, the better.</summary>
    public static int ComponentRank(string name, string search)
    {
        return Fit(name, search) is { } fit ? fit * 2 : NoRank;
    }

    /// <summary>The same for a field's name, which comes after a component that fits as well.</summary>
    public static int FieldRank(string name, string search)
    {
        return Fit(name, search) is { } fit ? fit * 2 + 1 : NoRank;
    }

    /// <summary>0 for the whole name, 1 for its start, 2 for a part of it, null for none; as written or in words.</summary>
    private static int? Fit(string name, string search)
    {
        const StringComparison compare = StringComparison.OrdinalIgnoreCase;
        var words = Words(name);
        if (name.Equals(search, compare) || words.Equals(search, compare))
            return 0;

        if (name.StartsWith(search, compare) || words.StartsWith(search, compare))
            return 1;

        return name.Contains(search, compare) || words.Contains(search, compare) ? 2 : null;
    }

    private WGInspectorValue FormatList(IEnumerable list)
    {
        var texts = new List<string>();
        var count = 0;
        var pairs = false;
        foreach (var item in list)
        {
            count++;
            if (count >= MaxCounted)
                break;

            if (pairs || count > MaxListed)
            {
                if (list is not ICollection sized)
                    continue;

                count = sized.Count;
                break;
            }

            if (item == null)
            {
                texts.Add("-");
                continue;
            }

            var type = item.GetType();
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            {
                // A dictionary is compared by its size: the client can't read keys and values apart.
                pairs = true;
                continue;
            }

            texts.Add(TrySimple(item, out var text) ? text : TypeName(type));
        }

        // The order of a set says nothing and differs between server and client.
        if (list is not IList)
        {
            // Which ones come first differs too, so a set too long to list is compared by its size.
            if (count > MaxListed)
                texts.Clear();

            texts.Sort(StringComparer.Ordinal);
        }

        var value = Shorten(pairs ? string.Empty : string.Join(", ", texts));
        value.Count = count;
        return value;
    }

    private static WGInspectorValue Shorten(string text)
    {
        return text.Length <= MaxText
            ? new WGInspectorValue { Text = text }
            : new WGInspectorValue { Text = text.Substring(0, MaxText), Cut = true };
    }

    private static string Coordinates(NetEntity parent, float x, float y)
    {
        var culture = CultureInfo.InvariantCulture;
        var position = $"{x.ToString(culture)}, {y.ToString(culture)}";
        return $"{parent}, {position}";
    }
}
