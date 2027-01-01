using System.Collections;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Content.Shared._WG.Inspector;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Utility;
using Robust.Shared.ViewVariables;

namespace Content.Server._WG.Inspector;

/// <summary>A field or property the Inspector shows.</summary>
public sealed class WGInspectorMember
{
    public required string Name { get; init; }
    public required MemberInfo Info { get; init; }
    public required Type Type { get; init; }

    /// <summary>Whether View Variables may write it.</summary>
    public required bool Access { get; init; }

    /// <summary>Whether it can be assigned at all.</summary>
    public required bool Settable { get; init; }

    /// <summary>Whether a prototype sets it.</summary>
    public required bool Data { get; init; }

    /// <summary>
    /// What a prototype sets of this value, to compare with the original: itself, or the field behind it. Null if a
    /// prototype has no say in it.
    /// </summary>
    public WGInspectorMember? Source { get; set; }
    public required bool Nullable { get; init; }

    /// <summary>The kind of prototype its serializer says it names, for plain strings.</summary>
    public required Type? Prototype { get; init; }

    /// <summary>Whether it is one that every component has, for the engine to keep track of it.</summary>
    public bool Engine => Info.DeclaringType == typeof(Component);

    public object? Get(object owner)
    {
        return Info is FieldInfo field ? field.GetValue(owner) : ((PropertyInfo) Info).GetValue(owner);
    }

    public void Set(object owner, object? value)
    {
        if (Info is FieldInfo field)
            field.SetValue(owner, value);
        else
            ((PropertyInfo) Info).SetValue(owner, value);
    }
}

/// <summary>
/// Which fields of a type the Inspector shows, and which types and names it never sends: connections and accounts,
/// addresses, secrets, and the game's own services.
/// </summary>
public sealed class WGInspectorMembers
{
    private static readonly string[] HiddenNamespaces =
    {
        "System.Net",
        "System.IO",
        "System.Reflection",
        "System.Threading",
        "System.Data",
        "Microsoft.",
        "Npgsql",
        "Robust.Shared.Network",
        "Robust.Server.Player",
        "Robust.Shared.Configuration",
        "Robust.Shared.IoC",
        "Robust.Shared.Log",
        "Content.Server.Database",
    };

    private static readonly Type[] HiddenTypes =
    {
        typeof(ICommonSession),
        typeof(SessionData),
        typeof(INetChannel),
        typeof(IPAddress),
        typeof(EndPoint),
        typeof(Type),
        typeof(Delegate),
        typeof(IEntitySystem),
        typeof(IEntityManager),
    };

    private static readonly Regex HiddenNames = new(
        "hwid|hardwareid|ipaddr|password|passphrase|connectionstring|credential|(auth|access|api|secret|session|login|bearer)_?(token|key)|^_?(ip|token)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly Dictionary<Type, WGInspectorMember[]> _members = new();
    private readonly Dictionary<Type, bool> _hidden = new();
    private readonly HashSet<(Type, string)> _handled = new();
    private readonly NullabilityInfoContext _nullability = new();

    /// <summary>
    /// Says that a member without a setter can be written after all, by a handler that is registered with View Variables.
    /// </summary>
    public void AddHandled(Type type, string member)
    {
        _handled.Add((type, member));
        _members.Remove(type);
    }

    /// <summary>The members of a type that View Variables shows and that may be sent, by name.</summary>
    public WGInspectorMember[] Of(Type type)
    {
        if (_members.TryGetValue(type, out var known))
            return known;

        var members = new List<WGInspectorMember>();
        var names = new HashSet<string>();
        foreach (var property in type.GetAllProperties())
        {
            // An override comes before what it overrides and wins.
            if (property.GetMethod != null && property.GetIndexParameters().Length == 0)
                Add(property, property.PropertyType, IsSettable(property));
        }

        foreach (var field in type.GetAllFields())
        {
            if (!field.IsBackingField())
                Add(field, field.FieldType, !field.IsInitOnly);
        }

        // "_entityName" and "EntityName" are one value to whoever reads the list. The one that can be set stays, and of two
        // that can, the property, since its setter or its system does what belongs to a change.
        var kept = new List<WGInspectorMember>();
        foreach (var same in members.GroupBy(member => WGInspectorFormat.Words(member.Name)))
        {
            var best = same
                .OrderByDescending(member => member.Access && member.Settable)
                .ThenByDescending(member => member.Info is PropertyInfo)
                .First();
            best.Source = best.Data ? best : same.FirstOrDefault(member => member.Data);
            kept.Add(best);
        }

        members = kept;
        members.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return _members[type] = members.ToArray();

        void Add(MemberInfo info, Type memberType, bool settable)
        {
            if (!ViewVariablesUtility.TryGetViewVariablesAccess(info, out var access)
                || HiddenNames.IsMatch(info.Name)
                || IsHidden(memberType)
                || !names.Add(info.Name))
                return;

            info.TryGetCustomAttribute<DataFieldAttribute>(out var data);
            members.Add(new WGInspectorMember
            {
                Name = info.Name,
                Info = info,
                Type = memberType,
                Access = access == VVAccess.ReadWrite,
                Settable = settable || _handled.Contains((type, info.Name)),
                Data = data != null,
                Nullable = IsNullable(info, memberType),
                Prototype = data?.CustomTypeSerializer is { IsGenericType: true } serializer
                            && serializer.Name.StartsWith("PrototypeIdSerializer", StringComparison.Ordinal)
                    ? serializer.GetGenericArguments()[0]
                    : null,
            });
        }
    }

    /// <summary>A member of a type by its name.</summary>
    public WGInspectorMember? Find(Type type, string name)
    {
        return Array.Find(Of(type), member => member.Name == name);
    }

    /// <summary>Whether values of a type are never sent, alone or inside a list.</summary>
    public bool IsHidden(Type type)
    {
        if (_hidden.TryGetValue(type, out var known))
            return known;

        var hidden = CheckHidden(type);
        _hidden[type] = hidden;
        return hidden;
    }

    /// <summary>Whether the parts of an object can be shown below it. Lists are handled apart.</summary>
    public bool CanOpen(Type type)
    {
        type = System.Nullable.GetUnderlyingType(type) ?? type;
        return !type.IsPrimitive
            && !type.IsEnum
            && type != typeof(string)
            && !IsHidden(type)
            && !IsList(type)
            && !typeof(IComponent).IsAssignableFrom(type)
            && !typeof(IPrototype).IsAssignableFrom(type)
            && Of(type).Length > 0;
    }

    /// <summary>Whether a type is a list, a dictionary or a set, whose entries are shown below it.</summary>
    public static bool IsList(Type type)
    {
        return typeof(IList).IsAssignableFrom(type)
            || typeof(IDictionary).IsAssignableFrom(type)
            || Array.Exists(type.GetInterfaces(), i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ISet<>));
    }

    /// <summary>Whether a text is a network address, which is never sent wherever it stands.</summary>
    public static bool IsAddress(string text)
    {
        return text.Length is >= 7 and <= 60
            && (text.Split('.').Length == 4 || text.Contains("::") || text.Split(':').Length >= 8)
            && (IPAddress.TryParse(text, out _) || IPEndPoint.TryParse(text, out _));
    }

    private bool CheckHidden(Type type)
    {
        // The id of an account is no secret to staff, and lives beside the types that are.
        if (type == typeof(NetUserId) || type == typeof(NetUserId?))
            return false;

        if (type.GetElementType() is { } element)
            return IsHidden(element);

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                if (argument != type && IsHidden(argument))
                    return true;
            }
        }

        foreach (var hidden in HiddenTypes)
        {
            if (hidden.IsAssignableFrom(type))
                return true;
        }

        var name = type.Namespace ?? string.Empty;
        foreach (var hidden in HiddenNamespaces)
        {
            if (name.StartsWith(hidden, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsSettable(PropertyInfo property)
    {
        return property.SetMethod is { } setter
            && !Array.Exists(setter.ReturnParameter.GetRequiredCustomModifiers(), modifier => modifier == typeof(IsExternalInit));
    }

    private bool IsNullable(MemberInfo info, Type type)
    {
        if (type.IsValueType)
            return System.Nullable.GetUnderlyingType(type) != null;

        var nullability = info is FieldInfo field ? _nullability.Create(field) : _nullability.Create((PropertyInfo) info);
        return nullability.ReadState == NullabilityState.Nullable;
    }
}
