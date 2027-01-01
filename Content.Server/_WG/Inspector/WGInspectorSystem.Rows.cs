using System.Collections;
using System.Linq;
using Content.Shared._WG.Inspector;

namespace Content.Server._WG.Inspector;

public sealed partial class WGInspectorSystem
{
    private const int MaxRows = 1500;
    private const int MaxEntries = 300;
    private const int MaxPins = 40;
    private const int MaxOptions = 100;

    /// <summary>The rank of a component that a search only finds a value in: after every name.</summary>
    private const int ValueRank = 100;

    /// <summary>The components of an entity, and with a search or the filter on, which of them match.</summary>
    private List<WGInspectorComponentRow> Components(EntityUid uid, WGInspectorViewRequest request)
    {
        var rows = new List<WGInspectorComponentRow>();
        var original = MetaData(uid).EntityPrototype?.Components;
        var search = (request.Search ?? string.Empty).Trim();
        if (search.Length > MaxName)
            search = search[..MaxName];

        foreach (var component in AllComps(uid))
        {
            if (component.Deleted || !Factory.TryGetRegistration(component.GetType(), out var registration))
                continue;

            var row = new WGInspectorComponentRow
            {
                Name = registration.Name,
                Fields = _members.Of(registration.Type).Count(member => !member.Engine),
                Origin = original == null || original.ContainsKey(registration.Name) || IsFixed(registration.Type)
                    ? WGInspectorOrigin.Prototype
                    : WGInspectorOrigin.Added,
                CanRemove = !IsFixed(registration.Type),
            };

            if (search.Length > 0)
            {
                row.Rank = Rank(registration.Name, component, search);
                row.Hit = row.Rank != WGInspectorFormat.NoRank;
            }

            if (row.Hit && request.OnlyDifferent)
                row.Hit = row.Origin == WGInspectorOrigin.Added || IsDifferent(uid, registration.Name, component);

            rows.Add(row);
        }

        if (original != null)
        {
            foreach (var name in original.Keys)
            {
                if (!Factory.TryGetRegistration(name, out var registration) || HasComp(uid, registration.Type))
                    continue;

                var rank = search.Length == 0 ? 0 : WGInspectorFormat.ComponentRank(registration.Name, search);
                rows.Add(new WGInspectorComponentRow
                {
                    Name = registration.Name,
                    Origin = WGInspectorOrigin.Missing,
                    Hit = rank != WGInspectorFormat.NoRank,
                    Rank = rank,
                });
            }
        }

        rows.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    /// <summary>
    /// How well a search fits a component: by its name, by the best of its fields' names, or last of all by a value.
    /// </summary>
    private int Rank(string name, IComponent component, string search)
    {
        // Every component has the engine's fields, so they would find all of them.
        var members = _members.Of(component.GetType()).Where(member => !member.Engine).ToList();
        var best = WGInspectorFormat.ComponentRank(name, search);
        foreach (var member in members)
        {
            best = Math.Min(best, WGInspectorFormat.FieldRank(member.Name, search));
        }

        if (best != WGInspectorFormat.NoRank)
            return best;

        foreach (var member in members)
        {
            if (Read(member, component) is { } value
                && !_members.IsHidden(value.GetType())
                && Text(value).Text is { } text
                && text.Contains(search, StringComparison.OrdinalIgnoreCase))
                return ValueRank;
        }

        return WGInspectorFormat.NoRank;
    }

    /// <summary>Whether any field a prototype sets has another value than the entity's own prototype gives it.</summary>
    private bool IsDifferent(EntityUid uid, string name, IComponent component)
    {
        if (Original(uid, name) is not { } original || original.GetType() != component.GetType())
            return false;

        return _members.Of(component.GetType())
            .Any(member => member.Source is { } source && Differ(Read(source, component), Read(source, original)));
    }

    private void AddRows(
        List<WGInspectorRow> rows,
        EntityUid uid,
        ComponentRegistration registration,
        IComponent component,
        IEnumerable<WGInspectorPath> open,
        bool canChange)
    {
        var opened = new HashSet<string>();
        foreach (var path in open)
        {
            opened.Add(path.Key);
        }

        AddMembers(rows,
            component,
            Original(uid, registration.Name),
            new WGInspectorPath { Component = registration.Name },
            opened,
            canChange,
            canChange);
    }

    /// <summary>
    /// Adds a row for each member of an object, and the rows below those that are open. <paramref name="writable"/> is
    /// about this object, <paramref name="allowed"/> about the viewer and the component as a whole.
    /// </summary>
    private void AddMembers(
        List<WGInspectorRow> rows,
        object owner,
        object? original,
        WGInspectorPath path,
        HashSet<string> open,
        bool writable,
        bool allowed)
    {
        if (original?.GetType() != owner.GetType())
            original = null;

        foreach (var member in _members.Of(owner.GetType()))
        {
            if (rows.Count >= MaxRows)
                return;

            var value = Read(member, owner);
            if (value != null && _members.IsHidden(value.GetType()))
                continue;

            // Decided by the field of the component, for everything below it too.
            var may = path.Steps.Length > 0 || MayChange(owner.GetType(), member.Name);
            var canSet = may && writable && member.Access && member.Settable;
            var canList = may && writable && member.Access && value != null && TakesChanges(value);
            var row = Describe(path.Below(member.Name), member.Name, member.Type, member, value, canSet, canList);
            row.Engine = member.Engine;
            object? originalValue = null;
            if (original != null && member.Source is { } source)
            {
                originalValue = Read(source, original);
                row.Differs = Differ(source == member ? value : Read(source, owner), originalValue);
                row.Original = Text(originalValue);
            }

            rows.Add(row);
            AddBelow(rows, row, value, originalValue, open, canSet, canList, allowed && may);
        }
    }

    /// <summary>Adds the rows below one that is open.</summary>
    private void AddBelow(
        List<WGInspectorRow> rows,
        WGInspectorRow row,
        object? value,
        object? original,
        HashSet<string> open,
        bool canSet,
        bool canList,
        bool allowed)
    {
        if (!row.CanOpen || value == null || row.Path.Steps.Length >= MaxDepth || !open.Contains(row.Path.Key))
            return;

        row.Opened = true;
        if (row.Kind == WGInspectorKind.List && value is IEnumerable list)
            AddEntries(rows, list, row.Path, open, canSet, canList, allowed);
        else
            AddMembers(rows, value, original, row.Path, open, value.GetType().IsValueType ? canSet : allowed, allowed);
    }

    /// <summary>Adds a row for each entry of a list.</summary>
    private void AddEntries(
        List<WGInspectorRow> rows,
        IEnumerable list,
        WGInspectorPath path,
        HashSet<string> open,
        bool canSet,
        bool canList,
        bool allowed)
    {
        var element = ElementType(list.GetType());
        var canRemove = canList && CanRead(element) && (list is not Array || canSet);
        var count = 0;
        if (list is IDictionary dictionary)
        {
            // A key two entries share the text of leads to neither.
            var keys = new Dictionary<string, object?>();
            var twice = new HashSet<string>();
            foreach (var key in dictionary.Keys)
            {
                if (keys.Count >= MaxEntries)
                    break;

                if (_format.TrySimple(key, out var text) && !keys.TryAdd(text, key))
                    twice.Add(text);
            }

            foreach (var (text, key) in keys.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!twice.Contains(text) && !WGInspectorMembers.IsAddress(text) && !AddEntry($"@{text}", text, dictionary[key!]))
                    return;
            }

            return;
        }

        if (list is IList items)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (!AddEntry($"#{i}", (i + 1).ToString(), items[i]))
                    return;
            }

            return;
        }

        var seen = new HashSet<string>();
        var looked = 0;
        foreach (var item in list)
        {
            if (++looked > MaxEntries)
                return;

            // The text is part of the path, so an address is left out altogether.
            if (item == null || !_format.TrySimple(item, out var text) || WGInspectorMembers.IsAddress(text) || !seen.Add(text))
                continue;

            if (!AddEntry($"={text}", string.Empty, item))
                return;
        }

        bool AddEntry(string step, string name, object? value)
        {
            if (++count > MaxEntries || rows.Count >= MaxRows)
                return false;

            if (value != null && _members.IsHidden(value.GetType()))
                return true;

            var inSet = step[0] == '=';
            var canWrite = canList && !inSet;
            var canListBelow = canList && !inSet && value != null && TakesChanges(value);
            var row = Describe(path.Below(step), name, element, null, value, canWrite, canListBelow);
            row.Depth = path.Steps.Length;
            row.CanRemove = canRemove;
            rows.Add(row);
            AddBelow(rows, row, value, null, open, canWrite, canListBelow, allowed);
            return true;
        }
    }

    /// <summary>The row of a pinned value, or null if there is nothing at its path any more.</summary>
    private WGInspectorRow? PinRow(EntityUid uid, WGInspectorPath path, bool canChange)
    {
        if (!TryResolve(uid, path, out var target))
            return null;

        var last = target.Last;
        var row = Describe(path, path.Steps[^1].TrimStart('#', '@', '='), last.Type, last.Member, last.Value,
            canChange && last.Writable, canChange && last.EntriesWritable);
        row.Depth = 0;
        row.CanOpen = false;
        row.CanAdd = false;

        if (target.Links.Count == 1
            && last.Member?.Source is { } source
            && Original(uid, target.Registration.Name) is { } original
            && original.GetType() == target.Component.GetType())
        {
            var value = Read(source, original);
            row.Differs = Differ(Read(source, target.Component), value);
            row.Original = Text(value);
        }

        return row;
    }

    /// <summary>Everything about a value that decides how it is shown and whether it can be changed.</summary>
    private WGInspectorRow Describe(
        WGInspectorPath path,
        string name,
        Type type,
        WGInspectorMember? member,
        object? value,
        bool canSet,
        bool canList)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;
        var simple = value != null && _format.TrySimple(value, out _);
        var row = new WGInspectorRow
        {
            Path = path,
            Name = name,
            Type = WGInspectorFormat.TypeName(type),
            Depth = path.Steps.Length - 1,
            Value = Text(value),
            Nullable = member?.Nullable ?? bare != type,
        };

        if (bare == typeof(bool))
        {
            row.Kind = WGInspectorKind.Bool;
        }
        else if (bare == typeof(Color))
        {
            row.Kind = WGInspectorKind.Color;
        }
        else if (bare.IsEnum)
        {
            var names = Enum.GetNames(bare);
            if (names.Length <= MaxOptions && !bare.IsDefined(typeof(FlagsAttribute), false))
            {
                row.Kind = WGInspectorKind.Enum;
                row.Options = names;
            }
        }
        else if (bare == typeof(EntityUid) || bare == typeof(NetEntity))
        {
            row.Kind = WGInspectorKind.Entity;
        }
        else if (PrototypeType(bare, member) is { } prototype)
        {
            row.Kind = WGInspectorKind.Prototype;
            row.ProtoKind = ProtoMan.TryGetKindFrom(prototype, out var kind) ? kind : null;
        }
        else if (bare.IsPrimitive && bare != typeof(char) || bare == typeof(decimal))
        {
            row.Kind = WGInspectorKind.Number;
        }
        else if (!simple && bare != typeof(string) && !_members.CanOpen(value?.GetType() ?? bare)
                 && (typeof(IEnumerable).IsAssignableFrom(bare) || value is IEnumerable))
        {
            row.Kind = WGInspectorKind.List;
            row.CanOpen = value is IDictionary or IList and not Array { Rank: > 1 } || value != null && SetInterface(value.GetType()) != null;
            var list = value?.GetType() ?? bare;
            var keys = KeyType(list);
            row.HasKeys = keys != null;
            row.CanAdd = canList
                && CanRead(ElementType(list))
                && (keys == null || CanRead(keys))
                && (value is not Array || canSet);
        }
        else if (!simple && _members.CanOpen(value?.GetType() ?? bare))
        {
            row.Kind = WGInspectorKind.Object;
            row.CanOpen = value != null;
        }

        FindLink(row, value);
        row.Editable = canSet
            && !row.Value.Cut
            && row.Kind is not (WGInspectorKind.List or WGInspectorKind.Object)
            && CanRead(type)
            && (value == null || simple);
        return row;
    }

    private void FindLink(WGInspectorRow row, object? value)
    {
        var uid = value switch
        {
            EntityUid entity => entity,
            NetEntity net when TryGetEntity(net, out var entity) => entity.Value,
            _ => EntityUid.Invalid,
        };

        if (!uid.IsValid() || !TryName(uid, out var name))
            return;

        row.Link = GetNetEntity(uid);
        row.LinkName = name;
    }

    /// <summary>Whether a text can be read as a type at all.</summary>
    private bool CanRead(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type != typeof(object) && !typeof(IComponent).IsAssignableFrom(type) && !_members.IsHidden(type);
    }

    /// <summary>A value's text, without what is never sent.</summary>
    private WGInspectorValue Text(object? value)
    {
        if (value is string text && WGInspectorMembers.IsAddress(text)
            || value is IEnumerable<string?> texts && texts.Any(entry => entry != null && WGInspectorMembers.IsAddress(entry)))
            return new WGInspectorValue { Text = Loc.GetString("wg-inspector-hidden"), Cut = true };

        return _format.Format(value);
    }
}
