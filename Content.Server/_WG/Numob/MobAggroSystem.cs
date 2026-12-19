using System.Linq;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// One record of who made a mob hostile to whom. The faction hostile set has no owner or expiry, so each system that
/// adds to it claims the hostility here under its own key, optionally until a time. The first claim adds the target to
/// the set and the last one gone takes it out, unless it was there before the first claim or an unexpired retaliation
/// memory still holds it. While claims last, hostility something untracked took away is put back.
/// </summary>
public sealed partial class MobAggroSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NpcFactionSystem _faction = default!;

    /// <summary>The owner of a mob's timed grudges on those who attacked it or its own (<see cref="Grudge"/>).</summary>
    public const string GrudgeAggro = "numob-grudge";

    private EntityQuery<FactionExceptionComponent> _exceptions;
    private EntityQuery<MobAggroComponent> _ledgers;
    private EntityQuery<NPCRetaliationComponent> _retaliation;

    private readonly List<EntityUid> _targets = new();
    private readonly List<EntityUid> _releasing = new();
    private readonly List<EntityUid> _empty = new();

    public override void Initialize()
    {
        base.Initialize();
        _exceptions = GetEntityQuery<FactionExceptionComponent>();
        _ledgers = GetEntityQuery<MobAggroComponent>();
        _retaliation = GetEntityQuery<NPCRetaliationComponent>();
        SubscribeLocalEvent<MobAggroComponent, MobTraitsRemovedEvent>(OnTraitsRemoved);
        SubscribeLocalEvent<MobAggroComponent, MobStandDownEvent>(OnStandDown);

        // Upstream drops expired grudges on its lapse ticks; claims are put back right after, on the same tick.
        UpdatesAfter.Add(typeof(NPCRetaliationSystem));
    }

    /// <summary>
    /// Makes the mob hostile to the target on the owner's behalf until the time, or until released when null. A claim
    /// the owner already holds takes the new time.
    /// </summary>
    public void Claim(EntityUid mob, EntityUid target, string owner, TimeSpan? until = null)
    {
        if (mob == target || TerminatingOrDeleted(mob) || TerminatingOrDeleted(target))
            return;

        var ledger = EnsureComp<MobAggroComponent>(mob);
        if (!ledger.Targets.TryGetValue(target, out var entry))
        {
            entry = new MobAggroTarget { Held = IsHostile(mob, target) };
            ledger.Targets[target] = entry;
        }

        entry.Claims[owner] = until ?? TimeSpan.Zero;
        if (!entry.Held)
            _faction.AggroEntity(mob, target);
    }

    /// <summary>
    /// Holds a grudge on the attacker until the time, or for good when null: the mob is hostile to it meanwhile. A
    /// grudge already held keeps the later time. Expired grudges go with the mob's other claims.
    /// </summary>
    public void Grudge(EntityUid mob, EntityUid attacker, TimeSpan? until)
    {
        if (_ledgers.TryComp(mob, out var ledger) && ledger.Targets.TryGetValue(attacker, out var entry)
            && entry.Claims.TryGetValue(GrudgeAggro, out var held)
            && (held == TimeSpan.Zero || until is { } time && held >= time))
            return;

        Claim(mob, attacker, GrudgeAggro, until);
    }

    /// <summary>Whether the mob holds an unexpired grudge on the attacker.</summary>
    public bool HasGrudge(EntityUid mob, EntityUid attacker)
    {
        return _ledgers.TryComp(mob, out var ledger) && ledger.Targets.TryGetValue(attacker, out var entry)
            && entry.Claims.TryGetValue(GrudgeAggro, out var until) && Live(until);
    }

    /// <summary>Whether the mob holds an unexpired grudge on anyone.</summary>
    public bool HasAnyGrudge(EntityUid mob)
    {
        if (!_ledgers.TryComp(mob, out var ledger))
            return false;

        foreach (var entry in ledger.Targets.Values)
        {
            if (entry.Claims.TryGetValue(GrudgeAggro, out var until) && Live(until))
                return true;
        }

        return false;
    }

    /// <summary>Whether a claim's time, zero for none, has not run out.</summary>
    private bool Live(TimeSpan until)
    {
        return until == TimeSpan.Zero || _timing.CurTime < until;
    }

    /// <summary>Drops the owner's claim on the target, and the hostility if no claim is left.</summary>
    public void Release(EntityUid mob, EntityUid target, string owner)
    {
        if (!_ledgers.TryComp(mob, out var ledger) || !ledger.Targets.TryGetValue(target, out var entry)
            || !entry.Claims.Remove(owner) || entry.Claims.Count > 0)
            return;

        ledger.Targets.Remove(target);
        Drop(mob, target, entry);
    }

    /// <summary>A mob losing its traits drops the hostility its group's alerts gave it.</summary>
    private void OnTraitsRemoved(Entity<MobAggroComponent> ent, ref MobTraitsRemovedEvent args)
    {
        ReleaseAll(ent, MobSensesSystem.AlertAggro);
    }

    /// <summary>A dead mob drops the hostility its group's alerts gave it; grudges and other claims stay.</summary>
    private void OnStandDown(Entity<MobAggroComponent> ent, ref MobStandDownEvent args)
    {
        ReleaseAll(ent, MobSensesSystem.AlertAggro);
    }

    /// <summary>Drops every claim the owner holds for the mob.</summary>
    public void ReleaseAll(EntityUid mob, string owner)
    {
        if (!_ledgers.TryComp(mob, out var ledger) || ledger.Targets.Count == 0)
            return;

        _releasing.Clear();
        foreach (var (target, entry) in ledger.Targets)
        {
            if (entry.Claims.ContainsKey(owner))
                _releasing.Add(target);
        }

        foreach (var target in _releasing)
        {
            Release(mob, target, owner);
        }

        _releasing.Clear();
    }

    /// <summary>Whether the owner holds a claim on the target for the mob.</summary>
    public bool Has(EntityUid mob, EntityUid target, string owner)
    {
        return _ledgers.TryComp(mob, out var ledger) && ledger.Targets.TryGetValue(target, out var entry)
            && entry.Claims.ContainsKey(owner);
    }

    /// <summary>Whether the owner holds any claim for the mob.</summary>
    public bool HasAny(EntityUid mob, string owner)
    {
        if (!_ledgers.TryComp(mob, out var ledger))
            return false;

        foreach (var entry in ledger.Targets.Values)
        {
            if (entry.Claims.ContainsKey(owner))
                return true;
        }

        return false;
    }

    /// <summary>Adds every target the owner claims for the mob to the list.</summary>
    public void GetTargets(EntityUid mob, string owner, List<EntityUid> into)
    {
        if (!_ledgers.TryComp(mob, out var ledger))
            return;

        foreach (var (target, entry) in ledger.Targets)
        {
            if (entry.Claims.ContainsKey(owner))
                into.Add(target);
        }
    }

    /// <summary>Whether the target is in the mob's faction hostile set.</summary>
    private bool IsHostile(EntityUid mob, EntityUid target)
    {
        return _faction.GetHostiles(mob).Contains(target);
    }

    /// <summary>
    /// Takes away hostility no claim holds any more, unless it predates the claims or the mob's unexpired memory of
    /// being attacked holds it, which upstream retaliation drops in its own time.
    /// </summary>
    private void Drop(EntityUid mob, EntityUid target, MobAggroTarget entry)
    {
        if (entry.Held || TerminatingOrDeleted(mob) || TerminatingOrDeleted(target))
            return;

        if (_retaliation.TryComp(mob, out var retaliation))
        {
            var memories = retaliation.AttackMemories;
            if (memories.TryGetValue(target, out var until) && _timing.CurTime < until)
                return;
        }

        _faction.DeAggroEntity(mob, target);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!NPCRetaliationSystem.WGLapseTick(_timing))
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobAggroComponent>();
        while (query.MoveNext(out var uid, out var ledger))
        {
            _targets.Clear();
            _exceptions.TryComp(uid, out var exception);
            foreach (var (target, entry) in ledger.Targets)
            {
                // A deleted target leaves the faction set by itself.
                if (TerminatingOrDeleted(target))
                {
                    _targets.Add(target);
                    continue;
                }

                foreach (var (owner, until) in entry.Claims)
                {
                    if (until != TimeSpan.Zero && now >= until)
                        entry.Claims.Remove(owner);
                }

                if (entry.Claims.Count == 0)
                {
                    _targets.Add(target);
                    Drop(uid, target, entry);
                    continue;
                }

                // Something untracked took it away, such as a retaliation memory running out: the claims own it now.
                if (!_faction.GetHostiles((uid, exception)).Contains(target))
                {
                    entry.Held = false;
                    _faction.AggroEntity(uid, target);
                    _exceptions.TryComp(uid, out exception);
                }
            }

            foreach (var target in _targets)
            {
                ledger.Targets.Remove(target);
            }

            if (ledger.Targets.Count == 0)
                _empty.Add(uid);
        }

        foreach (var uid in _empty)
        {
            RemComp<MobAggroComponent>(uid);
        }

        _empty.Clear();
    }
}
