using Content.Server.NPC.HTN;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Numob;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Whitelist;
using Content.Shared.Zombies;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Matches mobs to their family and gives mobs whose family converts them the mob AI.</summary>
public sealed partial class MobFamilySystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private NumobSystem _numob = default!;

    private readonly List<EntityUid> _pending = new();
    private readonly HashSet<EntityUid> _refactioned = new();
    private readonly List<MobFamilyPrototype> _families = new();
    private readonly Dictionary<string, HashSet<string>> _parents = new();
    private readonly HashSet<(string, string)> _reportedTies = new();
    private readonly HashSet<string> _roots = new();
    private readonly HashSet<string> _keepRoots = new();
    private readonly List<string> _keepParents = new();
    private readonly List<EntityWhitelist> _keepWhitelists = new();
    private readonly Dictionary<string, Dictionary<string, MobFamilyRelation>> _relations = new();
    private bool _convert;
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NpcFactionMemberComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<NpcFactionMemberComponent, EntityZombifiedEvent>(OnZombified);
        SubscribeLocalEvent<NpcFactionMemberComponent, NpcFactionsChangedEvent>(OnFactionsChanged);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        // Both are read as each mob spawns: switching them leaves the mobs already spawned as they are.
        Subs.CVar(_cfg, NumobCVars.NumobConvert, value => _convert = value, true);
        Subs.CVar(_cfg, NumobCVars.NumobEnabled, value => _enabled = value, true);
        Reload();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        Reload();
    }

    /// <summary>Loads the convert roots and the families by priority, and logs names that do not exist.</summary>
    private void Reload()
    {
        _families.Clear();
        _parents.Clear();
        _reportedTies.Clear();
        _roots.Clear();
        _keepRoots.Clear();
        _keepParents.Clear();
        _keepWhitelists.Clear();
        _relations.Clear();

        foreach (var list in _proto.EnumeratePrototypes<MobConvertRootsPrototype>())
        {
            foreach (var root in list.Roots)
            {
                if (_proto.HasIndex<HTNCompoundPrototype>(root))
                    _roots.Add(root);
                else
                    Log.Error($"Mob convert roots {list.ID} names the HTN compound {root}, which does not exist.");
            }

            foreach (var root in list.KeepRoots)
            {
                _keepRoots.Add(root);
            }

            _keepParents.AddRange(list.KeepParents);
            if (list.KeepWhitelist != null)
                _keepWhitelists.Add(list.KeepWhitelist);
        }

        foreach (var family in _proto.EnumeratePrototypes<MobFamilyPrototype>())
        {
            _families.Add(family);

            foreach (var parent in family.Parents)
            {
                if (!_proto.TryGetMapping(typeof(EntityPrototype), parent, out _))
                    Log.Error($"Mob family {family.ID} names the parent prototype {parent}, which does not exist.");
            }

            LoadRelations(family);
        }

        _families.Sort((a, b) =>
        {
            var order = b.Priority.CompareTo(a.Priority);
            return order != 0 ? order : string.CompareOrdinal(a.ID, b.ID);
        });
    }

    /// <summary>Indexes a family's relation lists, logging families that do not exist or are listed twice.</summary>
    private void LoadRelations(MobFamilyPrototype family)
    {
        if (family.HostileTo.Count == 0 && family.AlliedWith.Count == 0 && family.Spares.Count == 0)
            return;

        var relations = new Dictionary<string, MobFamilyRelation>();
        void Add(List<ProtoId<MobFamilyPrototype>> ids, MobFamilyRelation relation)
        {
            foreach (var id in ids)
            {
                if (!_proto.HasIndex(id))
                    Log.Error($"Mob family {family.ID} names the family {id}, which does not exist.");
                else if (!relations.TryAdd(id.Id, relation))
                    Log.Error($"Mob family {family.ID} lists the family {id} as both {relations[id.Id]} and {relation}; {relations[id.Id]} is used.");
            }
        }

        Add(family.HostileTo, MobFamilyRelation.Hostile);
        Add(family.AlliedWith, MobFamilyRelation.Allied);
        Add(family.Spares, MobFamilyRelation.Spared);
        _relations[family.ID] = relations;
    }

    /// <summary>The relations the mob's family lists by family ID, or null when it lists none or numob doesn't run the mob.</summary>
    public IReadOnlyDictionary<string, MobFamilyRelation>? Relations(EntityUid mob)
    {
        if (_relations.Count == 0 || CompOrNull<NumobComponent>(mob)?.ActiveFamily is not { } family)
            return null;

        return _relations.GetValueOrDefault(family.Id);
    }

    /// <summary>How the mob's family stands toward the other's, for two mobs numob runs.</summary>
    public MobFamilyRelation Relation(EntityUid mob, EntityUid other)
    {
        return Relations(mob) is { } relations ? Relation(relations, other) : MobFamilyRelation.None;
    }

    /// <summary>How a family with these relations stands toward the other mob's family.</summary>
    public MobFamilyRelation Relation(IReadOnlyDictionary<string, MobFamilyRelation> relations, EntityUid other)
    {
        return CompOrNull<NumobComponent>(other)?.ActiveFamily is { } family
            ? relations.GetValueOrDefault(family.Id)
            : MobFamilyRelation.None;
    }

    private void OnMapInit(Entity<NpcFactionMemberComponent> ent, ref MapInitEvent args)
    {
        Queue(ent);
    }

    /// <summary>Queues a mob that turns zombie for conversion. <see cref="NumobSystem"/> moves one it runs.</summary>
    private void OnZombified(Entity<NpcFactionMemberComponent> ent, ref EntityZombifiedEvent args)
    {
        Queue(ent);
    }

    /// <summary>Picks the family again when a spawned mob's factions change and that would change its family.</summary>
    private void OnFactionsChanged(Entity<NpcFactionMemberComponent> ent, ref NpcFactionsChangedEvent args)
    {
        // Picked at the next update, so factions cleared and set again in one go are judged once, as they end up.
        if (LifeStage(ent) >= EntityLifeStage.MapInitialized)
            _refactioned.Add(ent);
    }

    /// <summary>
    /// Picks the family again for mobs whose factions changed. A mob numob runs keeps its family when the new one is
    /// the same, or when its new factions name none and only the catch-all would take it.
    /// </summary>
    private void ReresolveRefactioned()
    {
        foreach (var uid in _refactioned)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            // The group key reads the lowest faction: re-key now rather than at the next poll.
            _groups.Refresh(uid);
            var family = Find(uid);
            if (TryComp<NumobComponent>(uid, out var numob) && numob.ActiveRoot != null
                && (family?.ID == numob.ActiveFamily?.Id || numob.ActiveFamily != null && IsCatchAll(family)))
                continue;

            Reresolve(uid);
        }

        _refactioned.Clear();
    }

    /// <summary>Whether the family takes any mob, matching on no faction, parent or whitelist.</summary>
    private static bool IsCatchAll(MobFamilyPrototype? family)
    {
        return family == null || family.Factions.Count == 0 && family.Parents.Count == 0 && family.Whitelist == null;
    }

    /// <summary>
    /// Picks the mob's family again after its factions changed: a mob numob runs moves to the new family's traits
    /// and root, and any other is queued for conversion as if it had just spawned.
    /// </summary>
    public void Reresolve(EntityUid uid)
    {
        if (TryComp<NumobComponent>(uid, out var numob))
            _numob.Reresolve((uid, numob));
        else
            Queue(uid);
    }

    /// <summary>
    /// Queues an HTN mob without Numob for conversion. A family with <c>always</c> converts whatever the cvars say;
    /// any other only with both on, or on a map with <see cref="NumobConvertMapComponent"/>.
    /// </summary>
    private void Queue(EntityUid uid)
    {
        if (HasComp<HTNComponent>(uid) && !HasComp<NumobComponent>(uid))
            _pending.Add(uid);
    }

    /// <summary>Whether the switches let a family that isn't <c>always</c> convert the mob now.</summary>
    private bool MayConvert(EntityUid uid)
    {
        return _enabled && (_convert || HasComp<NumobConvertMapComponent>(Transform(uid).MapUid));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_refactioned.Count > 0)
            ReresolveRefactioned();

        if (_pending.Count == 0)
            return;

        foreach (var uid in _pending)
        {
            if (Deleted(uid)
                || HasComp<NumobComponent>(uid)
                || !TryComp<HTNComponent>(uid, out var htn)
                || Find(uid) is not { Convert: true } family
                // A family that always converts is a module's own, so the kept list does not hold its mobs back.
                || !family.Always && (!MayConvert(uid) || IsKept(uid, htn))
                || IsExcluded(uid, family))
                continue;

            if (!family.KeepRoot
                && !_roots.Contains(htn.RootTask.Task)
                && !family.Roots.Contains(htn.RootTask.Task))
            {
                Log.Debug($"{ToPrettyString(uid)} is in mob family {family.ID} but runs {htn.RootTask.Task}, which is not a convert root. Left alone.");
                continue;
            }

            AddComp(uid, _factory.GetComponent<NumobComponent>());
        }

        _pending.Clear();
    }

    /// <summary>The highest-priority family that matches the mob, logging a tie once.</summary>
    public MobFamilyPrototype? Find(EntityUid uid)
    {
        MobFamilyPrototype? best = null;
        foreach (var family in _families)
        {
            if (best != null && family.Priority < best.Priority)
                break;

            if (!Matches(uid, family))
                continue;

            if (best == null)
            {
                best = family;
                continue;
            }

            if (_reportedTies.Add((best.ID, family.ID)))
                Log.Error($"Mob families {best.ID} and {family.ID} both match {ToPrettyString(uid)} at priority {best.Priority}. {best.ID} is used.");
        }

        return best;
    }

    /// <summary>
    /// The highest-priority family that matches a prototype's own factions and parents, and would convert it.
    /// Whitelist families never match, since a whitelist needs a spawned entity.
    /// </summary>
    public MobFamilyPrototype? FindForPrototype(EntityPrototype prototype)
    {
        var factions = prototype.TryGetComponent<NpcFactionMemberComponent>(out var member, _factory)
            ? member.Factions
            : null;

        foreach (var family in _families)
        {
            if (family.Whitelist != null)
                continue;

            if (family.Factions.Count > 0 || family.Parents.Count > 0)
            {
                var inFaction = false;
                if (factions != null)
                {
                    foreach (var faction in family.Factions)
                    {
                        if (factions.Contains(faction))
                        {
                            inFaction = true;
                            break;
                        }
                    }
                }

                if (!inFaction && !HasParent(prototype.ID, family.Parents))
                    continue;
            }

            return family.Convert && !HasParent(prototype.ID, family.Exclude) ? family : null;
        }

        return null;
    }

    /// <summary>Whether the mob fits the family's factions, parents or whitelist, or the family sets none.</summary>
    private bool Matches(EntityUid uid, MobFamilyPrototype family)
    {
        if (IsCatchAll(family))
            return true;

        if (_faction.IsMemberOfAny(uid, family.Factions))
            return true;

        if (MetaData(uid).EntityPrototype is { } prototype && HasParent(prototype.ID, family.Parents))
            return true;

        return family.Whitelist != null && _whitelist.IsWhitelistPass(family.Whitelist, uid);
    }

    /// <summary>Whether the mob is one no family converts: by its root task, its prototype or a whitelist.</summary>
    public bool IsKept(EntityUid uid, HTNComponent htn)
    {
        if (_keepRoots.Contains(htn.RootTask.Task))
            return true;

        if (MetaData(uid).EntityPrototype is { } prototype && HasParent(prototype.ID, _keepParents))
            return true;

        foreach (var whitelist in _keepWhitelists)
        {
            if (_whitelist.IsWhitelistPass(whitelist, uid))
                return true;
        }

        return false;
    }

    /// <summary>Whether the mob's prototype is or inherits one the family leaves alone.</summary>
    private bool IsExcluded(EntityUid uid, MobFamilyPrototype family)
    {
        return MetaData(uid).EntityPrototype is { } prototype && HasParent(prototype.ID, family.Exclude);
    }

    /// <summary>Whether the prototype is or inherits any of the listed prototypes.</summary>
    private bool HasParent(string id, List<string> listed)
    {
        if (listed.Count == 0)
            return false;

        var parents = GetParents(id);
        foreach (var parent in listed)
        {
            if (parents.Contains(parent))
                return true;
        }

        return false;
    }

    /// <summary>All parents of an entity prototype, itself included, cached per ID.</summary>
    private HashSet<string> GetParents(string id)
    {
        if (_parents.TryGetValue(id, out var parents))
            return parents;

        parents = new HashSet<string>();
        foreach (var (parent, _) in _proto.EnumerateAllParents<EntityPrototype>(id, true))
        {
            parents.Add(parent);
        }

        _parents[id] = parents;
        return parents;
    }
}
