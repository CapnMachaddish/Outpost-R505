using System.Collections;
using System.Reflection;
using Content.Shared._WG.Inspector;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server._WG.Inspector;

public sealed partial class WGInspectorSystem
{
    /// <summary>Changes one value, or the entries of a list. Everything is checked before anything is written.</summary>
    public WGInspectorOutcome TryChange(ICommonSession user, WGInspectorChangeRequest request)
    {
        if (!TryBegin(user, request.Entity, out var found, out var refusal))
            return refusal;

        var uid = found.Value;
        if (request.Text is null || request.Key is null || !TryResolve(uid, request.Path, out var target))
            return Refuse("wg-inspector-refuse-path");

        // The place of an entry can belong to another one by now.
        if (target.InList && request.Expected != null && request.Expected != (Text(target.Last.Value).Text ?? string.Empty))
            return Refuse("wg-inspector-refuse-changed");

        return request.Op switch
        {
            WGInspectorOp.Set => Set(user, target, request.Text, request.Null),
            WGInspectorOp.Add => AddEntry(user, target, request.Key, request.Text),
            WGInspectorOp.Remove => RemoveEntry(user, target),
            _ => Refuse("wg-inspector-refuse-path"),
        };
    }

    private WGInspectorOutcome Set(ICommonSession user, Target target, string text, bool isNull)
    {
        var old = target.Last.Value;
        if (!TrySet(target, text, isNull, out var written, out var oldText, out var newText, out var reason))
        {
            // It was tried, and a setter can have done something before it refused.
            if (written)
                Audit(user, target, "set, not kept", oldText, isNull ? Loc.GetString("wg-inspector-none") : text);

            return new WGInspectorOutcome(false, reason);
        }

        if (!written)
            return Done("wg-inspector-done-same");

        Audit(user, target, "set", oldText, newText);
        var uid = target.Uid;
        var path = target.Path;
        Remember(user, uid, Label(path), oldText, newText, undoer => UndoSet(undoer, uid, path, old, newText));
        return newText.Length == 0
            ? Done("wg-inspector-done-emptied", ("field", Label(path)))
            : Done("wg-inspector-done-set", ("field", Label(path)), ("value", Shorten(newText)));
    }

    /// <summary>
    /// Writes a text to a value that was found. Refuses what can't be written or read, and what the game doesn't keep.
    /// Nothing is written if the value already reads so; <paramref name="written"/> says whether a write was tried.
    /// </summary>
    private bool TrySet(Target target, string text, bool isNull, out bool written, out string oldText, out string newText, out string reason)
    {
        written = false;
        var last = target.Last;
        oldText = newText = Show(last.Value);
        if (!last.Writable
            || !CanRead(last.Type)
            || last.Value != null && !_format.TrySimple(last.Value, out _)
            || Text(last.Value).Cut)
        {
            reason = Loc.GetString("wg-inspector-refuse-readonly");
            return false;
        }

        if (!TryParse(last.Type, last.Member, text, isNull, out var value, out reason))
            return false;

        var wanted = Show(value);
        if (wanted == oldText && (value == null) == (last.Value == null))
            return true;

        written = true;
        if (!TryWrite(target, value, last.Value, out reason))
            return false;

        // A setter can round or clamp the value, or not take it at all.
        newText = TryResolve(target.Uid, target.Path, out var after) ? Show(after.Last.Value) : wanted;
        if (newText != oldText || wanted == oldText)
            return true;

        reason = Loc.GetString("wg-inspector-refuse-kept");
        return false;
    }

    /// <summary>Writes a value, and puts the old one back if the write fails half way.</summary>
    private bool TryWrite(Target target, object? value, object? old, out string reason)
    {
        reason = string.Empty;
        try
        {
            Write(target, value);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Writing {target.Path} on {ToPrettyString(target.Uid)} failed: {e}");
        }

        reason = Loc.GetString("wg-inspector-refuse-failed");
        try
        {
            if (TryResolve(target.Uid, target.Path, out var after) && Show(after.Last.Value) != Show(old))
                Write(after, old);
        }
        catch (Exception e)
        {
            Log.Error($"Putting {target.Path} on {ToPrettyString(target.Uid)} back failed: {e}");
        }

        return false;
    }

    private WGInspectorOutcome UndoSet(ICommonSession user, EntityUid uid, WGInspectorPath path, object? old, string newText)
    {
        if (TerminatingOrDeleted(uid) || !TryResolve(uid, path, out var target) || !target.Last.Writable)
            return Refuse("wg-inspector-refuse-undo-gone");

        var current = Show(target.Last.Value);
        if (target.InList && current != newText)
            return Refuse("wg-inspector-refuse-undo-changed");

        if (!TryWrite(target, old, target.Last.Value, out var reason))
            return new WGInspectorOutcome(false, reason);

        Audit(user, target, "undo", current, Show(old));
        return Done("wg-inspector-done-undo");
    }

    private WGInspectorOutcome AddEntry(ICommonSession user, Target target, string keyText, string text)
    {
        var last = target.Last;
        if (last.Value is not IEnumerable list || !last.EntriesWritable || list is Array && !last.Writable)
            return Refuse("wg-inspector-refuse-readonly");

        var element = ElementType(list.GetType());
        var keyType = KeyType(list.GetType());
        if (!CanRead(element) || keyType != null && !CanRead(keyType))
            return Refuse("wg-inspector-refuse-readonly");

        object? key = null;
        if (keyType != null)
        {
            if (!TryParse(keyType, null, keyText, false, out key, out var keyReason))
                return Refuse("wg-inspector-refuse-key", ("reason", keyReason));

            if (key == null || ((IDictionary) list).Contains(key))
                return Refuse("wg-inspector-refuse-key-used", ("key", Shorten(keyText)));
        }

        if (!TryParse(element, null, text, false, out var value, out var reason))
            return new WGInspectorOutcome(false, reason);

        if (_format.TrySimple(value!, out var valueText) && WGInspectorMembers.IsAddress(valueText))
            return Refuse("wg-inspector-refuse-readonly");

        return ChangeEntries(user, target, "add", string.Empty, Show(value), () =>
        {
            switch (list)
            {
                case Array array:
                    var longer = Array.CreateInstance(element, array.Length + 1);
                    array.CopyTo(longer, 0);
                    longer.SetValue(value, array.Length);
                    Write(target, longer);
                    return true;
                case IDictionary dictionary:
                    dictionary.Add(key!, value);
                    return true;
                case IList items:
                    items.Add(value);
                    return true;
                default:
                    return CallSet(list, "Add", value) is true;
            }
        });
    }

    private WGInspectorOutcome RemoveEntry(ICommonSession user, Target entry)
    {
        if (!entry.IsEntry || entry.Links.Count < 2)
            return Refuse("wg-inspector-refuse-path");

        var last = entry.Last;
        var path = entry.Path;
        var listPath = new WGInspectorPath { Component = path.Component, Steps = path.Steps[..^1] };
        if (!TryResolve(entry.Uid, listPath, out var target)
            || target.Last.Value is not IEnumerable list
            || !target.Last.EntriesWritable
            || list is Array && !target.Last.Writable
            || !CanRead(last.Type))
            return Refuse("wg-inspector-refuse-readonly");

        return ChangeEntries(user, target, "remove", Show(last.Value), string.Empty, () =>
        {
            switch (list)
            {
                case Array array:
                    var shorter = Array.CreateInstance(last.Type, array.Length - 1);
                    Array.Copy(array, 0, shorter, 0, last.Index);
                    Array.Copy(array, last.Index + 1, shorter, last.Index, array.Length - last.Index - 1);
                    Write(target, shorter);
                    return true;
                case IDictionary dictionary:
                    dictionary.Remove(last.Key!);
                    return true;
                case IList items:
                    items.RemoveAt(last.Index);
                    return true;
                default:
                    return CallSet(list, "Remove", last.Value) is true;
            }
        });
    }

    /// <summary>Runs a change to a list's entries and keeps the list as it was, to put it back.</summary>
    private WGInspectorOutcome ChangeEntries(ICommonSession user, Target target, string action, string old, string @new, Func<bool> change)
    {
        var list = (IEnumerable) target.Last.Value!;
        var before = Copy(list);
        try
        {
            if (!change())
                return Refuse("wg-inspector-refuse-kept");
        }
        catch (Exception e)
        {
            Log.Error($"Changing the entries of {target.Path} on {ToPrettyString(target.Uid)} failed: {e}");
            return Refuse("wg-inspector-refuse-failed");
        }

        MarkDirty(target);
        Audit(user, target, action, old, @new);

        var uid = target.Uid;
        var path = target.Path;
        var after = TryResolve(uid, path, out var changed) && changed.Last.Value is IEnumerable now ? Copy(now) : null;
        var what = action == "add"
            ? Loc.GetString("wg-inspector-history-entry-added", ("field", Label(path)), ("entry", Shorten(@new)))
            : Loc.GetString("wg-inspector-history-entry-removed", ("field", Label(path)), ("entry", Shorten(old)));
        Remember(user, uid, what, string.Empty, string.Empty, undoer => UndoEntries(undoer, uid, path, list, before, after));
        return Done(action == "add" ? "wg-inspector-done-entry-added" : "wg-inspector-done-entry-removed", ("field", Label(path)));
    }

    private WGInspectorOutcome UndoEntries(
        ICommonSession user,
        EntityUid uid,
        WGInspectorPath path,
        IEnumerable original,
        List<object?> before,
        List<object?>? after)
    {
        if (TerminatingOrDeleted(uid) || !TryResolve(uid, path, out var target) || target.Last.Value is not IEnumerable list || !target.Last.EntriesWritable)
            return Refuse("wg-inspector-refuse-undo-gone");

        // Someone, or the game, changed it since: putting the old list back would lose that.
        if (after == null || !SameEntries(Copy(list), after))
            return Refuse("wg-inspector-refuse-undo-changed");

        var current = Show(list);
        try
        {
            switch (list)
            {
                case Array:
                    // The change made a new array and left the old one alone.
                    if (!target.Last.Writable)
                        return Refuse("wg-inspector-refuse-undo-gone");

                    Write(target, original);
                    break;
                case IDictionary dictionary:
                    dictionary.Clear();
                    foreach (var entry in before)
                    {
                        var pair = (DictionaryEntry) entry!;
                        dictionary.Add(pair.Key, pair.Value);
                    }

                    break;
                case IList items:
                    items.Clear();
                    foreach (var entry in before)
                    {
                        items.Add(entry);
                    }

                    break;
                default:
                    CallSet(list, "Clear");
                    foreach (var entry in before)
                    {
                        CallSet(list, "Add", entry);
                    }

                    break;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Undoing the entries of {path} on {ToPrettyString(uid)} failed: {e}");
            return Refuse("wg-inspector-refuse-failed");
        }

        MarkDirty(target);
        Audit(user, target, "undo", current, TryResolve(uid, path, out var restored) ? Show(restored.Last.Value) : string.Empty);
        return Done("wg-inspector-done-undo");
    }

    /// <summary>Whether two copies of a list have the same entries in the same places.</summary>
    private static bool SameEntries(List<object?> a, List<object?> b)
    {
        if (a.Count != b.Count)
            return false;

        for (var i = 0; i < a.Count; i++)
        {
            var same = a[i] is DictionaryEntry left && b[i] is DictionaryEntry right
                ? Equals(left.Key, right.Key) && Equals(left.Value, right.Value)
                : Equals(a[i], b[i]);
            if (!same)
                return false;
        }

        return true;
    }

    /// <summary>The entries of a list as they are now; of a dictionary, keys and values.</summary>
    private static List<object?> Copy(IEnumerable list)
    {
        var copy = new List<object?>();
        if (list is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                copy.Add(entry);
            }

            return copy;
        }

        foreach (var entry in list)
        {
            copy.Add(entry);
        }

        return copy;
    }

    /// <summary>Calls a method of a set, whose type is only known here.</summary>
    private static object? CallSet(IEnumerable set, string method, params object?[] arguments)
    {
        var type = SetInterface(set.GetType()) ?? throw new InvalidOperationException($"{set.GetType()} is not a set.");

        // ISet has its own Add, which says whether the entry was new; the rest comes from ICollection.
        var from = method == "Add" ? type : typeof(ICollection<>).MakeGenericType(type.GetGenericArguments());
        return from.GetMethod(method, BindingFlags.Instance | BindingFlags.Public)!.Invoke(set, arguments);
    }

    /// <summary>A value as the log and the history have it.</summary>
    private string Show(object? value)
    {
        return Show(Text(value));
    }

    private string Show(WGInspectorValue value)
    {
        if (value.Null)
            return Loc.GetString("wg-inspector-none");

        var text = value.Text ?? string.Empty;
        if (value.Count is not { } count)
            return text;

        return text.Length == 0
            ? Loc.GetString("wg-inspector-entries-only", ("count", count))
            : Loc.GetString("wg-inspector-entries", ("count", count), ("entries", text));
    }

    /// <summary>A path as the history has it: the component, then the way to the field.</summary>
    private static string Label(WGInspectorPath path)
    {
        var steps = new List<string> { WGInspectorFormat.Words(path.Component) };
        foreach (var step in path.Steps)
        {
            steps.Add(step.Length > 0 && step[0] is '#' or '@' or '=' ? step[1..] : WGInspectorFormat.Words(step));
        }

        return string.Join(" / ", steps);
    }

    private void Audit(ICommonSession user, Target target, string action, string old, string @new)
    {
        _adminLog.Add(LogType.WGInspector, LogImpact.High,
            $"{user:actor} changed {target.Path.ToString():path} of {ToPrettyString(target.Uid):target} ({action:action}) from \"{old:old}\" to \"{@new:new}\"");
    }
}
