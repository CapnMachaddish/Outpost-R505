#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.BalanceClasses;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.IntegrationTests.Tests._WG.BalanceClasses;

/// <summary>Items that fight the same and so are measured once.</summary>
public sealed class WGBalanceSubject
{
    public required WGBalanceGroupPrototype Group;
    public required List<EntProtoId> Items;
    public required string Hash;
    public required EntProtoId Fighter;
    public WGBalanceByHand ByHand;

    /// <summary>Those of <see cref="Items"/> that a person said are no weapons.</summary>
    public readonly HashSet<EntProtoId> NotWeapons = new();

    /// <summary>Whether anything in it is a weapon, whatever it measures at.</summary>
    public bool HasWeapon => NotWeapons.Count < Items.Count;

    /// <summary>The item that stands for the others in the arena.</summary>
    public EntProtoId First => Items[0];

    /// <summary>The ID of its row in the results.</summary>
    public string RowId => $"WGBalanceOf{First.Id}";
}

/// <summary>
/// Finds the items of each group and which of them are the same thing, by the YAML of the components that matter and
/// of the ammunition those name.
/// </summary>
public sealed class WGBalanceCatalogue
{
    /// <summary>Raised by hand when the arena's own code changes what it would measure.</summary>
    private const int ArenaVersion = 1;

    /// <summary>What of the arena's bodies, armor and walls decides how fast they fall.</summary>
    private static readonly HashSet<string> BodyComponents =
    [
        "Armor", "ArmorThickness", "Bloodstream", "Body", "Damageable", "Destructible", "Fixtures", "MeleeReceivedMultiplier",
        "MobThresholds", "Stamina", "StaminaDamageResistance", "WGMeleeCombatant", "WGMeleeStatModifiers", "WoundHost",
    ];

    private readonly TestPair _pair;
    private readonly IPrototypeManager _prototypes;
    private readonly IComponentFactory _factory;
    private readonly Dictionary<(string Group, string Id), (string Text, HashSet<string> Named)> _texts = new();

    private Dictionary<string, bool>? _notWeapons;

    /// <summary>Components that are in neither list of their group, with an item that has each.</summary>
    public readonly SortedDictionary<string, string> Unknown = new(StringComparer.Ordinal);

    public WGBalanceCatalogue(TestPair pair)
    {
        _pair = pair;
        _prototypes = pair.Server.ProtoMan;
        _factory = pair.Server.EntMan.ComponentFactory;
    }

    /// <summary>Every item of a group, look-alikes together, in a steady order. Server thread only.</summary>
    public List<WGBalanceSubject> Subjects(WGBalanceGroupPrototype group)
    {
        var rules = Rules(group);
        var alike = new Dictionary<string, WGBalanceSubject>();
        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>().OrderBy(p => p.ID, StringComparer.Ordinal))
        {
            if (!Belongs(group, proto))
                continue;

            var chain = Chain(group, proto.ID);
            var fighter = group.Fighters.Where(f => proto.Components.ContainsKey(f.Key)).Select(f => f.Value)
                .DefaultIfEmpty(group.Fighter).First();
            var text = new StringBuilder(rules).AppendLine(fighter.Id);
            foreach (var id in chain)
            {
                text.AppendLine(Text(group, id).Text);
            }

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..12].ToLowerInvariant();
            if (alike.TryGetValue(hash, out var known))
            {
                known.Items.Add(proto.ID);
                continue;
            }

            alike.Add(hash, new WGBalanceSubject
            {
                Group = group,
                Items = [proto.ID],
                Hash = hash,
                Fighter = fighter,
                ByHand = ByHand(group, proto, chain),
            });
        }

        foreach (var subject in alike.Values)
        {
            subject.NotWeapons.UnionWith(subject.Items.Where(i => IsNotAWeapon(i)));
        }

        return alike.Values.OrderBy(s => s.First.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether a person said so of the item or, failing that, of its nearest parent.</summary>
    private bool IsNotAWeapon(string item)
    {
        if (_notWeapons == null)
        {
            _notWeapons = new Dictionary<string, bool>();
            foreach (var entry in _prototypes.EnumeratePrototypes<WGBalanceEntryPrototype>())
            {
                if (entry.NotAWeapon is not { } verdict)
                    continue;
                foreach (var id in entry.Items.Select(i => i.Id).Concat(entry.Parents))
                {
                    _notWeapons[id] = verdict;
                }
            }
        }

        foreach (var (id, _) in _prototypes.EnumerateAllParents<EntityPrototype>(item, includeSelf: true))
        {
            if (_notWeapons.TryGetValue(id, out var verdict))
                return verdict;
        }

        return false;
    }

    private bool Belongs(WGBalanceGroupPrototype group, EntityPrototype proto)
    {
        if (proto.Abstract || _pair.IsTestPrototype(proto) || group.Components.Any(c => !proto.Components.ContainsKey(c)) ||
            group.Without.Any(proto.Components.ContainsKey))
            return false;

        return group.Tags.Count == 0 ||
               proto.TryComp<Content.Shared.Tag.TagComponent>(out var tags, _factory) && group.Tags.All(tags.Tags.Contains);
    }

    /// <summary>The item, then everything its relevant components name: magazine, cartridge, projectile, power cell.</summary>
    private List<string> Chain(WGBalanceGroupPrototype group, string item)
    {
        var chain = new List<string> { item };
        for (var i = 0; i < chain.Count; i++)
        {
            foreach (var id in Text(group, chain[i]).Named.Order(StringComparer.Ordinal))
            {
                if (!chain.Contains(id))
                    chain.Add(id);
            }
        }

        return chain;
    }

    /// <summary>Whether the item, or what it shoots, is of a kind the arena leaves to people.</summary>
    private WGBalanceByHand ByHand(WGBalanceGroupPrototype group, EntityPrototype item, List<string> chain)
    {
        foreach (var id in chain)
        {
            var proto = _prototypes.Index<EntityPrototype>(id);
            // A power cell can blow up too, but nobody fires it at anyone.
            if (proto != item && !proto.Components.ContainsKey("Projectile"))
                continue;

            foreach (var (component, reason) in group.ByHand)
            {
                if (proto.Components.ContainsKey(component))
                    return reason;
            }
        }

        return WGBalanceByHand.None;
    }

    /// <summary>The part of a prototype that matters in a fight as text, and the entities it names.</summary>
    private (string Text, HashSet<string> Named) Text(WGBalanceGroupPrototype group, string id)
    {
        if (_texts.TryGetValue((group.ID, id), out var known))
            return known;

        var text = new StringBuilder();
        var named = new HashSet<string>();
        var here = _prototypes.Index<EntityPrototype>(id).Components;
        var also = group.RelevantWith.Where(r => here.ContainsKey(r.Key)).SelectMany(r => r.Value).ToHashSet();
        if (_prototypes.TryGetMapping(typeof(EntityPrototype), id, out var mapping) &&
            mapping.TryGet<SequenceDataNode>("components", out var components))
        {
            foreach (var (name, component) in components.OfType<MappingDataNode>()
                         .Select(c => (Name: ((ValueDataNode) c["type"]).Value, c)).OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                if (group.Ignored.Contains(name) && !also.Contains(name))
                    continue;
                if (!group.Relevant.Contains(name) && !also.Contains(name))
                    Unknown.TryAdd(name, id);
                // Only what matters leads on to more: what an item is made of or turns into is not its ammunition.
                Write(component, text, group.Relevant.Contains(name) ? named : null, group.IgnoredFields);
                text.AppendLine();
            }
        }

        return _texts[(group.ID, id)] = (text.ToString(), named);
    }

    private void Write(DataNode node, StringBuilder text, HashSet<string>? named, HashSet<string> ignored)
    {
        switch (node)
        {
            case MappingDataNode mapping:
                text.Append(mapping.Tag).Append('{');
                foreach (var key in mapping.Keys.Order(StringComparer.Ordinal))
                {
                    if (ignored.Contains(key))
                        continue;
                    text.Append(key).Append(':');
                    Write(mapping[key], text, key == "type" ? null : named, ignored);
                    text.Append(';');
                }

                text.Append('}');
                break;
            case SequenceDataNode sequence:
                text.Append(sequence.Tag).Append('[');
                foreach (var child in sequence)
                {
                    Write(child, text, named, ignored);
                    text.Append(',');
                }

                text.Append(']');
                break;
            case ValueDataNode value:
                text.Append(value.Value);
                if (named != null && value.Value.Length > 3 && _prototypes.HasIndex<EntityPrototype>(value.Value))
                    named.Add(value.Value);
                break;
        }
    }

    /// <summary>What every measurement of a group rests on besides the item: the fights, the bodies and the melee rules.</summary>
    private string Rules(WGBalanceGroupPrototype group)
    {
        var text = new StringBuilder().AppendLine($"arena {ArenaVersion} {group.Use} {group.MagazineSeconds}");
        var bodies = new SortedSet<string>(StringComparer.Ordinal) { group.Fighter };
        foreach (var id in group.Situations.Keys.Order())
        {
            var situation = _prototypes.Index(id);
            bodies.Add(situation.Target);
            bodies.UnionWith(situation.Armor.Values.Select(a => a.Id));
            Append<WGBalanceSituationPrototype>(id);
        }

        foreach (var body in bodies)
        {
            if (!_prototypes.TryGetMapping(typeof(EntityPrototype), body, out var mapping) ||
                !mapping.TryGet<SequenceDataNode>("components", out var components))
                continue;
            foreach (var component in components.OfType<MappingDataNode>()
                         .Where(c => BodyComponents.Contains(((ValueDataNode) c["type"]).Value))
                         .OrderBy(c => ((ValueDataNode) c["type"]).Value, StringComparer.Ordinal))
            {
                Write(component, text, null, group.IgnoredFields);
            }
        }

        Append<DamageModifierSetPrototype>("WGBalanceWallDefense");
        if (group.Use == WGBalanceUse.Melee)
        {
            foreach (var tuning in _prototypes.EnumeratePrototypes<WGMeleeTuningPrototype>().OrderBy(p => p.ID, StringComparer.Ordinal))
            {
                Append<WGMeleeTuningPrototype>(tuning.ID);
            }

            foreach (var mode in _prototypes.EnumeratePrototypes<WGMeleeModePrototype>().OrderBy(p => p.ID, StringComparer.Ordinal))
            {
                Append<WGMeleeModePrototype>(mode.ID);
            }
        }

        return text.ToString();

        void Append<T>(string id) where T : class, IPrototype
        {
            if (_prototypes.TryGetMapping(typeof(T), id, out var mapping))
                Write(mapping, text, null, group.IgnoredFields);
            text.AppendLine();
        }
    }
}
