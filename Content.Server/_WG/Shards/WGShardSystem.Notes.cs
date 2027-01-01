using System.Linq;
using System.Reflection;
using Content.Server._WG.Wolfmed.Damage;
using Content.Server.Speech.EntitySystems;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Actions;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server._WG.Shards;

/// <summary>
/// Much of what makes a body work is set up when it is made and never written to a file: which hands it has, which
/// button or organ an ability belongs to, and when that can be used again. A zone notes that down for each body and puts it
/// back.
/// </summary>
public sealed partial class WGShardSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VocalSystem _voices = default!;
    [Dependency] private WolfmedDegradationVisualsSystem _degradation = default!;
    [Dependency] private WolfmedTreatmentVisualsSystem _treatment = default!;
    [Dependency] private WoundDamageProjectionSystem _wounds = default!;

    private const BindingFlags AnyField = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>For each type of component, its fields that point at something.</summary>
    private readonly Dictionary<Type, Pointer[]> _pointers = new();

    /// <param name="Saved">Whether the file has it. Some are written over while the body is loaded all the same.</param>
    private readonly record struct Pointer(FieldInfo Field, bool Saved);

    private Pointer[] Pointers(Type type)
    {
        if (_pointers.TryGetValue(type, out var known))
            return known;

        // The engine sees to its own components.
        var found = new List<Pointer>();
        for (var at = type; at != null && at != typeof(Component) && at.Namespace?.StartsWith("Robust.") != true; at = at.BaseType)
        {
            found.AddRange(at.GetFields(AnyField)
                .Where(field => (field.FieldType == typeof(EntityUid) || field.FieldType == typeof(EntityUid?)) && !field.IsInitOnly)
                .Select(field => new Pointer(field, IsSaved(at, field))));
        }

        return _pointers[type] = found.ToArray();
    }

    private static bool IsSaved(Type type, FieldInfo field)
    {
        MemberInfo member = field;
        if (field.Name.StartsWith('<') && type.GetProperty(field.Name[1..field.Name.IndexOf('>')], AnyField) is { } property)
            member = property;
        return member.IsDefined(typeof(DataFieldBaseAttribute), true);
    }

    private static string Key(Type type, FieldInfo field) => $"{type.Name}.{field.Name}";

    /// <summary>Writes down what a body and everything in it would forget.</summary>
    private void Note(EntityUid body)
    {
        var parts = new HashSet<EntityUid>();
        Gather(body, parts);
        foreach (var uid in parts)
        {
            var links = new Dictionary<string, EntityUid>();
            foreach (var component in AllComps(uid))
            {
                var type = component.GetType();
                foreach (var (field, saved) in Pointers(type))
                {
                    if (field.GetValue(component) is EntityUid to && parts.Contains(to) && (!saved || IsButton(to)))
                        links[Key(type, field)] = to;
                }
            }

            var grips = new List<WGShardHandNote>();
            string? active = null;
            if (TryComp<HandsComponent>(uid, out var hands))
            {
                var all = hands.Hands;
                var order = hands.SortedHands;
                active = hands.ActiveHand?.Name;
                foreach (var name in order.Where(all.ContainsKey).Concat(all.Keys).Distinct())
                {
                    grips.Add(new WGShardHandNote { Name = name, Location = all[name].Location });
                }
            }

            var cooldown = _actions.TryGetActionData(uid, out var action, logError: false) && action.Cooldown is { } wait && wait.End > _timing.CurTime ? wait : ((TimeSpan Start, TimeSpan End)?) null;
            if (links.Count == 0 && grips.Count == 0 && cooldown == null)
            {
                RemComp<WGShardNotesComponent>(uid);
                continue;
            }

            var notes = EnsureComp<WGShardNotesComponent>(uid);
            notes.Links = links;
            notes.Hands = grips;
            notes.ActiveHand = active;
            notes.Cooled = cooldown == null ? TimeSpan.Zero : _timing.CurTime - cooldown.Value.Start;
            notes.Cooling = cooldown == null ? TimeSpan.Zero : cooldown.Value.End - _timing.CurTime;
        }
    }

    private void Gather(EntityUid uid, HashSet<EntityUid> parts)
    {
        parts.Add(uid);
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            Gather(child, parts);
        }
    }

    /// <summary>Whether something is the button of an ability.</summary>
    private bool IsButton(EntityUid uid) => _actions.TryGetActionData(uid, out _, logError: false);

    /// <summary>Puts back what was written down on one thing.</summary>
    private void Recall(Entity<WGShardNotesComponent> ent)
    {
        var (uid, notes) = ent;
        foreach (var component in AllComps(uid).ToList())
        {
            var type = component.GetType();
            var changed = false;
            foreach (var (field, _) in Pointers(type))
            {
                if (!notes.Links.TryGetValue(Key(type, field), out var to) || TerminatingOrDeleted(to))
                    continue;

                var now = field.GetValue(component) is EntityUid { Valid: true } found ? found : (EntityUid?) null;
                if (now == to)
                    continue;

                // Some abilities make their button when they start, whether there is one or not.
                if (now is { } second && !TerminatingOrDeleted(second))
                {
                    if (!IsButton(second) || Prototype(second)?.ID != Prototype(to)?.ID)
                        continue;

                    _actions.RemoveAction(second);
                    Del(second);
                }

                field.SetValue(component, to);
                changed = true;
            }

            if (changed && component.NetSyncEnabled)
                Dirty(uid, component);
        }

        if (TryComp<HandsComponent>(uid, out var hands))
        {
            foreach (var hand in notes.Hands)
            {
                _hands.AddHand(uid, hand.Name, hand.Location, hands);
            }

            _hands.WGSetOrder((uid, hands), notes.Hands.ConvertAll(hand => hand.Name));
            if (notes.ActiveHand is { } active)
                _hands.TrySetActiveHand(uid, active, hands);
        }

        if (notes.Cooling > TimeSpan.Zero)
            _actions.SetCooldown(uid, _timing.CurTime - notes.Cooled, _timing.CurTime + notes.Cooling);

        RemComp(uid, notes);
    }

    /// <summary>Has a body look and sound the way it is.</summary>
    private void Refresh(EntityUid body)
    {
        _voices.WGLoadSounds(body);
        if (HasComp<WoundHostComponent>(body))
            _wounds.RefreshBodyDamage(body);
        _degradation.Refresh(body);
        _treatment.Refresh(body);
    }
}