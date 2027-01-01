using System.Collections;
using System.Reflection;
using Content.Shared._WG.Inspector;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.ViewVariables;

namespace Content.Server._WG.Inspector;

public sealed partial class WGInspectorSystem
{
    /// <summary>How far below a component a path may go.</summary>
    private const int MaxDepth = 8;

    /// <summary>
    /// Components the engine keeps in step with its own trees, contacts and grids, and the fields of each that may still
    /// be written. Anything else on them would break them: a transform that is its own parent stops the server.
    /// </summary>
    private static readonly Dictionary<Type, string[]> Guarded = new()
    {
        [typeof(TransformComponent)] = Array.Empty<string>(),
        [typeof(ContainerManagerComponent)] = Array.Empty<string>(),
        [typeof(FixturesComponent)] = Array.Empty<string>(),
        [typeof(JointComponent)] = Array.Empty<string>(),
        [typeof(JointRelayTargetComponent)] = Array.Empty<string>(),
        [typeof(UserInterfaceComponent)] = Array.Empty<string>(),
        [typeof(UserInterfaceUserComponent)] = Array.Empty<string>(),
        [typeof(MetaDataComponent)] = new[] { "EntityName", "EntityDescription" },
        [typeof(MapComponent)] = new[] { "LightingEnabled" },
        [typeof(MapGridComponent)] = new[] { "CanSplit" },
        [typeof(PhysicsComponent)] = new[] { "LinearDamping", "AngularDamping", "BodyStatus", "IgnoreGravity", "IgnorePaused" },
    };

    private readonly WGInspectorMembers _members = new();

    /// <summary>One step of a path that was found: a field of an object, or an entry of a list.</summary>
    private sealed class Link
    {
        public required object Owner;
        public WGInspectorMember? Member;
        public int Index = -1;
        public object? Key;
        public bool InSet;
        public required Type Type;
        public object? Value;
        public bool Writable;

        /// <summary>Whether the entries of the list this is may be changed.</summary>
        public bool EntriesWritable;
    }

    /// <summary>A value found by its path, with every step to it.</summary>
    private sealed class Target
    {
        public required EntityUid Uid;
        public required IComponent Component;
        public required ComponentRegistration Registration;
        public required WGInspectorPath Path;
        public readonly List<Link> Links = new();
        public Link Last => Links[^1];

        /// <summary>Whether the last step is an entry of a list, whose place can change under it.</summary>
        public bool IsEntry => Last.Member == null;

        /// <summary>Whether any step is an entry of a list.</summary>
        public bool InList => Links.Exists(link => link.Member == null);
    }

    /// <summary>Finds the value at a path. Fails for anything the Inspector wouldn't show.</summary>
    private bool TryResolve(EntityUid uid, WGInspectorPath path, out Target target)
    {
        target = default!;
        if (!IsSane(path)
            || !Factory.TryGetRegistration(path.Component, out var registration)
            || !EntityManager.TryGetComponent(uid, registration, out var component)
            || component.Deleted)
            return false;

        target = new Target { Uid = uid, Component = component, Registration = registration, Path = path };
        var writable = MayChange(registration.Type, path.Steps[0]);
        object? owner = component;
        foreach (var step in path.Steps)
        {
            if (owner == null || !TryStep(owner, step, target, writable, out var link))
                return false;

            target.Links.Add(link);
            owner = link.Value;
        }

        return true;
    }

    /// <summary>Whether a field of a component, and what is below it, may be written.</summary>
    private static bool MayChange(Type component, string member)
    {
        return !Guarded.TryGetValue(component, out var fields) || Array.IndexOf(fields, member) >= 0;
    }

    private bool TryStep(object owner, string step, Target target, bool writable, out Link link)
    {
        link = default!;
        if (step.Length == 0)
            return false;

        if (step[0] is '#' or '@' or '=')
            return owner is IEnumerable list && TryEntry(list, step, target, out link);

        var type = owner.GetType();
        if (target.Links.Count > 0 && !_members.CanOpen(type) || _members.Find(type, step) is not { } member)
            return false;

        // A struct is a copy, so writing into it only counts if it can be put back where it came from.
        if (type.IsValueType)
            writable = writable && target.Last.Writable;

        var value = Read(member, owner);
        if (value != null && _members.IsHidden(value.GetType()))
            return false;

        link = new Link
        {
            Owner = owner,
            Member = member,
            Type = member.Type,
            Value = value,
            Writable = writable && member.Access && member.Settable,
            EntriesWritable = writable && member.Access && value != null && TakesChanges(value),
        };
        return true;
    }

    private bool TryEntry(IEnumerable list, string step, Target target, out Link link)
    {
        link = default!;
        if (target.Links.Count == 0)
            return false;

        var parent = target.Last;
        var text = step[1..];
        if (WGInspectorMembers.IsAddress(text))
            return false;

        var element = ElementType(list.GetType());
        switch (step[0])
        {
            case '#' when list is IList items && int.TryParse(text, out var index) && index >= 0 && index < items.Count:
                if (list is Array { Rank: > 1 })
                    return false;

                link = new Link { Owner = list, Index = index, Type = element, Value = items[index], Writable = parent.EntriesWritable };
                break;
            case '@' when list is IDictionary dictionary && TryKey(dictionary, text, out var key):
                link = new Link { Owner = list, Key = key, Type = element, Value = dictionary[key], Writable = parent.EntriesWritable };
                break;
            case '=':
                foreach (var item in list)
                {
                    if (item == null || !_format.TrySimple(item, out var itemText) || itemText != text)
                        continue;

                    link = new Link { Owner = list, InSet = true, Type = element, Value = item };
                    break;
                }

                break;
        }

        if (link is null || link.Value != null && _members.IsHidden(link.Value.GetType()))
            return false;

        link.EntriesWritable = parent.EntriesWritable && !link.InSet && link.Value != null && TakesChanges(link.Value);
        return true;
    }

    /// <summary>A key of a dictionary by its text; false if no key, or more than one, reads so.</summary>
    private bool TryKey(IDictionary dictionary, string text, out object key)
    {
        key = default!;
        var found = false;
        foreach (var candidate in dictionary.Keys)
        {
            if (!_format.TrySimple(candidate, out var candidateText) || candidateText != text)
                continue;

            if (found)
                return false;

            key = candidate;
            found = true;
        }

        return found;
    }

    /// <summary>Whether entries can be added to and taken out of a list, or written in place.</summary>
    private static bool TakesChanges(object list)
    {
        if (list is Array { Rank: 1 })
            return true;

        if (list is IDictionary dictionary)
            return !dictionary.IsReadOnly;

        if (list is IList items)
            return !items.IsReadOnly && !items.IsFixedSize;

        return SetInterface(list.GetType()) is { } set
            && typeof(ICollection<>).MakeGenericType(set.GetGenericArguments()).GetProperty("IsReadOnly")?.GetValue(list) is false;
    }

    /// <summary>The ISet interface of a type, or null if it isn't a set.</summary>
    private static Type? SetInterface(Type type)
    {
        return Array.Find(type.GetInterfaces(), i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ISet<>));
    }

    /// <summary>What a list is of; for a dictionary, its values.</summary>
    private static Type ElementType(Type list)
    {
        if (list.IsArray)
            return list.GetElementType()!;

        if (FindInterface(list, typeof(IDictionary<,>)) is { } dictionary)
            return dictionary.GetGenericArguments()[1];

        return FindInterface(list, typeof(IEnumerable<>))?.GetGenericArguments()[0] ?? typeof(object);
    }

    /// <summary>What the keys of a dictionary are, or null for any other list.</summary>
    private static Type? KeyType(Type list)
    {
        return FindInterface(list, typeof(IDictionary<,>))?.GetGenericArguments()[0];
    }

    private static Type? FindInterface(Type type, Type generic)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == generic)
            return type;

        return Array.Find(type.GetInterfaces(), i => i.IsGenericType && i.GetGenericTypeDefinition() == generic);
    }

    /// <summary>Reads a member; a getter that fails reads as no value.</summary>
    private static object? Read(WGInspectorMember member, object owner)
    {
        try
        {
            return member.Get(owner);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes a value where a path ends. A field of the component itself goes through the engine's path, so that systems
    /// which registered a handler for it hear of it. A struct on the way is put back into what holds it.
    /// </summary>
    private void Write(Target target, object? value)
    {
        for (var i = target.Links.Count - 1; i >= 0; i--)
        {
            var link = target.Links[i];
            if (i == 0)
            {
                WriteMember(target, link, value);
                return;
            }

            if (link.Member != null)
                link.Member.Set(link.Owner, value);
            else if (link.Index >= 0)
                ((IList) link.Owner)[link.Index] = value;
            else if (link.Key != null)
                ((IDictionary) link.Owner)[link.Key] = value;

            if (!link.Owner.GetType().IsValueType)
                break;

            value = link.Owner;
        }

        MarkDirty(target);
    }

    private void WriteMember(Target target, Link link, object? value)
    {
        ViewVariablesPath? handler = null;
        try
        {
            handler = _vvm.ResolvePath($"/entity/{target.Uid}/{target.Path.Component}/{link.Member!.Name}");
        }
        catch (AmbiguousMatchException)
        {
            // Two members share the name; the one shown is written directly.
        }

        if (handler != null && handler.Type == link.Type)
        {
            handler.Set(value);

            // The engine marks a plain field itself, but not what a system does in its handler.
            if (handler is ViewVariablesFakePath)
                MarkDirty(target);

            return;
        }

        link.Member!.Set(link.Owner, value);
        MarkDirty(target);
    }

    /// <summary>
    /// The name and description of an entity have no setters. They are written by their system, which tells clients and
    /// whatever follows a rename.
    /// </summary>
    private void InitializeHandlers()
    {
        _vvm.GetTypeHandler<MetaDataComponent>()
            .AddPath(nameof(MetaDataComponent.EntityName), (_, meta) => meta.EntityName, (uid, value, meta) => _metaData.SetEntityName(uid, value, meta))
            .AddPath(nameof(MetaDataComponent.EntityDescription), (_, meta) => meta.EntityDescription, (uid, value, meta) => _metaData.SetEntityDescription(uid, value, meta));
        _members.AddHandled(typeof(MetaDataComponent), nameof(MetaDataComponent.EntityName));
        _members.AddHandled(typeof(MetaDataComponent), nameof(MetaDataComponent.EntityDescription));
    }

    private void ShutdownHandlers()
    {
        _vvm.GetTypeHandler<MetaDataComponent>()
            .RemovePath(nameof(MetaDataComponent.EntityName))
            .RemovePath(nameof(MetaDataComponent.EntityDescription));
    }

    private void MarkDirty(Target target)
    {
        if (target.Registration.NetID != null && !target.Component.Deleted)
            Dirty(target.Uid, target.Component);
    }

    /// <summary>The component a prototype gives its entities, to compare with.</summary>
    private IComponent? Original(EntityUid uid, string component)
    {
        return MetaData(uid).EntityPrototype is { } prototype && prototype.Components.TryGetComponent(component, out var original)
            ? original
            : null;
    }

    /// <summary>Whether two values differ, looking into lists and objects.</summary>
    private bool Differ(object? a, object? b, int depth = 0)
    {
        if (a == null || b == null)
            return a != b && !(IsEmptyList(a) && IsEmptyList(b));

        if (ReferenceEquals(a, b))
            return false;

        if (_format.TrySimple(a, out var textA))
            return !_format.TrySimple(b, out var textB) || textA != textB;

        if (a.GetType() != b.GetType())
            return true;

        if (depth >= MaxDepth)
            return false;

        if (a is IDictionary dictionaryA && b is IDictionary dictionaryB)
        {
            if (dictionaryA.Count != dictionaryB.Count)
                return true;

            foreach (var key in dictionaryA.Keys)
            {
                if (!dictionaryB.Contains(key) || Differ(dictionaryA[key], dictionaryB[key], depth + 1))
                    return true;
            }

            return false;
        }

        if (a is IList listA && b is IList listB && a is not Array { Rank: > 1 })
        {
            if (listA.Count != listB.Count)
                return true;

            for (var i = 0; i < listA.Count; i++)
            {
                if (Differ(listA[i], listB[i], depth + 1))
                    return true;
            }

            return false;
        }

        if (a is IEnumerable && !_members.CanOpen(a.GetType()))
            return !WGInspectorValue.Same(_format.Format(a), _format.Format(b));

        foreach (var member in _members.Of(a.GetType()))
        {
            if (member.Source is { } source && Differ(Read(source, a), Read(source, b), depth + 1))
                return true;
        }

        return false;
    }

    /// <summary>A list that was never made says the same as one with nothing in it.</summary>
    private static bool IsEmptyList(object? value)
    {
        return value == null || value is ICollection { Count: 0 };
    }

    /// <summary>The kind of prototype a value of this type names.</summary>
    private static Type? PrototypeType(Type type, WGInspectorMember? member)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(EntProtoId))
            return typeof(EntityPrototype);

        if (type.IsGenericType)
        {
            var generic = type.GetGenericTypeDefinition();
            if (generic == typeof(ProtoId<>))
                return type.GetGenericArguments()[0];

            if (generic == typeof(EntProtoId<>))
                return typeof(EntityPrototype);
        }

        if (typeof(IPrototype).IsAssignableFrom(type) && !type.IsAbstract)
            return type;

        return type == typeof(string) ? member?.Prototype : null;
    }
}
