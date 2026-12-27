using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Content.Server._Mono.FireControl;
using Content.Server._WG.Numob;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._Mono.Company;
using Content.Shared._WG.BalanceStats;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Damage;
using Content.Shared.Execution;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Rejuvenate;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Melee;
using Prometheus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.BalanceStats;

/// <summary>
/// Counts what each weapon does in a round: hits, damage after armor, who it puts down and who it kills, by the kind of
/// target and the armor it wears. Nothing in it names anyone. Kept in memory and written off the main thread every ten
/// minutes and at round end.
/// </summary>
public sealed partial class WGFightStatsSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly Counter DownCounter = Metrics.CreateCounter(
        "wg_fight_downs_total",
        "Targets put down by a weapon, by how it was used and what kind of target it was.",
        "kind", "target");

    private static readonly ProtoId<TagPrototype> HardsuitTag = "Hardsuit";

    /// <summary>How far back a hit still counts towards putting somebody down.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    /// <summary>How long after a fall a death still belongs to the weapon that caused the fall.</summary>
    public static readonly TimeSpan DeathWindow = TimeSpan.FromMinutes(20);

    /// <summary>Hits of one row on one target this close together are remembered as one.</summary>
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);

    /// <summary>How long a target's armor and the last weapon's row are taken as unchanged.</summary>
    private static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan WriteInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(20);

    /// <summary>Longest the server waits at shutdown for the last rows to be written.</summary>
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(5);

    private const string OuterSlot = "outerClothing";
    private const string NoCompany = "None";
    private const int WriteAttempts = 3;

    /// <summary>Most rows a round can have; a fight that would add one past it isn't counted.</summary>
    private const int MaxRows = 20_000;

    /// <summary>Most remembered hits per target.</summary>
    private const int MaxHits = 256;

    private EntityQuery<ActorComponent> _actors;
    private EntityQuery<ExecutionComponent> _executions;
    private EntityQuery<GhostComponent> _ghosts;
    private EntityQuery<HitscanBasicDamageComponent> _hitscans;
    private EntityQuery<HumanoidAppearanceComponent> _humanoids;
    private EntityQuery<MetaDataComponent> _metas;
    private EntityQuery<MindContainerComponent> _minds;
    private EntityQuery<MobStateComponent> _mobs;
    private EntityQuery<ProjectileComponent> _projectiles;
    private EntityQuery<ThrownItemComponent> _thrown;

    private readonly Dictionary<WGFightKey, Row> _rows = new();

    /// <summary>The recent hits on every creature that is being fought, dropped once the last is out of the window.</summary>
    private readonly Dictionary<EntityUid, Ledger> _ledgers = new();

    /// <summary>Everybody who is down now, so going from Downed to unconscious to dead is one fall.</summary>
    private readonly HashSet<EntityUid> _down = new();

    /// <summary>
    /// Falls waiting for the hit that caused them: the state changes inside the damage call, before the hit is counted.
    /// </summary>
    private readonly List<Fall> _falls = new();

    /// <summary>Victims of an execution or a suicide this tick. Their deaths are nobody's fight.</summary>
    private readonly HashSet<EntityUid> _executed = new();

    /// <summary>Player attackers seen by species, to tell which species are too rare to name.</summary>
    private readonly Dictionary<string, HashSet<EntityUid>> _players = new();

    private readonly Dictionary<string, float> _weaponShares = new();
    private readonly Dictionary<Row, float> _rowShares = new();

    private bool _enabled;
    private bool _over;
    private bool _dirty;
    private bool _full;
    private int _round;
    private DateTime _day;
    private TimeSpan _nextSweep;
    private TimeSpan _nextWrite;
    private Task _write = Task.CompletedTask;

    /// <summary>Whether hits are being counted: switched on, and the round isn't over.</summary>
    private bool Active => _enabled && !_over;

    /// <summary>One row's numbers.</summary>
    private sealed class Row(WGFightKey key)
    {
        public readonly WGFightKey Key = key;
        public int Hits;
        public double Damage;
        public int Downs;
        public int Kills;
    }

    /// <summary>What hit, as the damage call names it. A gun stands in for its bullets, so a burst compares equal.</summary>
    private readonly record struct Source(EntityUid Weapon, EntityUid Tool, EntityUid? Origin, string Ammo, WGFightKind Kind);

    /// <summary>What hit and who did it, in the terms the rows use.</summary>
    private readonly record struct Shot(string Weapon, string Ammo, WGFightKind Kind, EntityUid? Attacker, WGFightSide Side, string Species);

    private readonly record struct Fall(EntityUid Target, TimeSpan At, bool First, bool Dead);

    private struct Hit(TimeSpan at, Row row, float damage)
    {
        public readonly TimeSpan At = at;
        public readonly Row Row = row;
        public float Damage = damage;
    }

    /// <summary>The recent hits on one target, and what is known about it and its last attacker.</summary>
    private sealed class Ledger(MobStateComponent mob, WGFightTarget kind)
    {
        public readonly MobStateComponent Mob = mob;
        public readonly WGFightTarget Kind = kind;
        public readonly List<Hit> Hits = new(4);
        public TimeSpan LastHit;
        public TimeSpan? DownedAt;

        public string Outer = string.Empty;
        public bool Hardsuit;
        public TimeSpan OuterUntil;

        public Source LastSource;
        public Row? LastRow;
        public TimeSpan LastUntil;

        public Row? UseRow;
        public GameTick UseTick;

        /// <summary>The weapon that put the target down, while it stays down.</summary>
        public Row? Downer;
        public float DownerDamage;
        public TimeSpan FellAt;

        /// <summary>Damage done to it since, by row.</summary>
        public Dictionary<Row, float>? OnGround;

        /// <summary>The mind it had when it fell.</summary>
        public EntityUid? Mind;

        public void ForgetFall()
        {
            Downer = null;
            OnGround = null;
            Mind = null;
        }
    }

    public override void Initialize()
    {
        base.Initialize();

        _actors = GetEntityQuery<ActorComponent>();
        _damageables = GetEntityQuery<DamageableComponent>();
        _executions = GetEntityQuery<ExecutionComponent>();
        _ghosts = GetEntityQuery<GhostComponent>();
        _hitscans = GetEntityQuery<HitscanBasicDamageComponent>();
        _humanoids = GetEntityQuery<HumanoidAppearanceComponent>();
        _metas = GetEntityQuery<MetaDataComponent>();
        _minds = GetEntityQuery<MindContainerComponent>();
        _mobs = GetEntityQuery<MobStateComponent>();
        _projectiles = GetEntityQuery<ProjectileComponent>();
        _thrown = GetEntityQuery<ThrownItemComponent>();

        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<MobStateComponent, WolfmedConsciousnessChangedEvent>(OnConsciousness);
        SubscribeLocalEvent<MobStateComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGBiotypeAppliedEvent>(OnBiotype);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        Subs.CVar(_cfg, WGBalanceStatsCVars.Stats, SetEnabled, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _damageable.WGWeaponHit = null;
        try
        {
            _tasks.BlockWaitOnTask(Task.WhenAny(FlushAsync(), Task.Delay(ShutdownWait)));
        }
        catch (Exception e)
        {
            Log.Error($"Could not write the last fight statistics at shutdown: {e}");
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_falls.Count > 0 || _executed.Count > 0)
            SettleFalls();

        if (!_enabled || _timing.CurTime < _nextSweep)
            return;

        _nextSweep = _timing.CurTime + SweepInterval;
        Sweep();
        if (_timing.CurTime < _nextWrite)
            return;

        _nextWrite = _timing.CurTime + WriteInterval;
        _ = FlushAsync();
    }

    private void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
            Clear();

        Hook();
    }

    /// <summary>Listens to hits only while counting, so that off costs one null check a hit.</summary>
    private void Hook()
    {
        _damageable.WGWeaponHit = null;
        if (Active)
            _damageable.WGWeaponHit = OnHit;
    }

    private void Clear()
    {
        _rows.Clear();
        _ledgers.Clear();
        _down.Clear();
        _falls.Clear();
        _executed.Clear();
        _players.Clear();
        _blasts.Clear();
        _oldBlasts.Clear();
        _dirty = false;
        _full = false;
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        // What happens after the round is over is no fight worth counting.
        _over = args.New == GameRunLevel.PostRound;
        Hook();
        if (!_over || !_enabled)
            return;

        _ = FlushAsync();
        _write = PruneAsync(_write);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _ = FlushAsync();
        Clear();
    }

    #region Hits

    private void OnHit(EntityUid target, DamageSpecifier applied, EntityUid? origin, EntityUid tool)
    {
        if (!TryLedger(target, out var ledger))
            return;

        var damage = Positive(applied);
        if (damage <= 0f || IsCorpse(target, ledger))
            return;

        var source = ReadTool(tool, origin);
        if (source.Kind == WGFightKind.Melee && _executions.TryComp(tool, out var execution) && execution.Executing)
        {
            _executed.Add(target);
            return;
        }

        var now = _timing.CurTime;
        var row = ledger.LastRow;
        if (row == null || now >= ledger.LastUntil || source != ledger.LastSource)
        {
            row = Describe(source) is { } shot ? FindRow(target, ledger, shot, now) : null;
            ledger.LastRow = row;
            ledger.LastSource = source;
            ledger.LastUntil = ledger.OuterUntil;
            if (row == null)
                return;
        }

        Count(ledger, row, damage, now);
    }

    /// <summary>The target's ledger, opened on its first hit. False for anything that isn't a creature.</summary>
    private bool TryLedger(EntityUid target, out Ledger ledger)
    {
        if (_ledgers.TryGetValue(target, out ledger!))
            return true;

        if (!_mobs.TryComp(target, out var mob))
            return false;

        var person = _humanoids.HasComp(target) || HasComp<BorgChassisComponent>(target);
        var kind = !person ? WGFightTarget.Mob : IsPlayed(target) ? WGFightTarget.Player : WGFightTarget.Npc;
        ledger = new Ledger(mob, kind);
        _ledgers.Add(target, ledger);
        return true;
    }

    /// <summary>Whether the target was dead before this tick. One that has just died still gets the hit that did it.</summary>
    private bool IsCorpse(EntityUid target, Ledger ledger)
    {
        if (ledger.Mob.CurrentState != MobState.Dead)
            return false;

        foreach (var fall in _falls)
        {
            if (fall.Target == target)
                return false;
        }

        return true;
    }

    private bool IsPlayed(EntityUid uid)
    {
        return _actors.HasComp(uid) || _minds.TryComp(uid, out var mind) && mind.HasMind;
    }

    private static float Positive(DamageSpecifier damage)
    {
        var total = 0f;
        foreach (var amount in damage.DamageDict.Values)
        {
            if (amount > 0)
                total += amount.Float();
        }

        return total;
    }

    private string? IdOf(EntityUid uid)
    {
        return _metas.TryComp(uid, out var meta) ? meta.EntityPrototype?.ID : null;
    }

    /// <summary>The gun behind a bullet or beam, or the tool itself.</summary>
    private Source ReadTool(EntityUid tool, EntityUid? origin)
    {
        if (_projectiles.TryComp(tool, out var projectile))
        {
            if (projectile.Weapon is { } gun)
                return new Source(gun, gun, origin ?? projectile.Shooter, IdOf(tool) ?? string.Empty, WGFightKind.Gun);

            var kind = _thrown.HasComp(tool) ? WGFightKind.Thrown : WGFightKind.Gun;
            return new Source(tool, tool, origin ?? projectile.Shooter, string.Empty, kind);
        }

        // A hitscan names its gun as the origin.
        if (_hitscans.HasComp(tool))
            return new Source(origin ?? tool, origin ?? tool, origin, IdOf(tool) ?? string.Empty, WGFightKind.Hitscan);

        // A creature that was thrown can still claw.
        if (tool != origin && _thrown.HasComp(tool))
            return new Source(tool, tool, origin, string.Empty, WGFightKind.Thrown);

        return new Source(tool, tool, origin, string.Empty, WGFightKind.Melee);
    }

    /// <summary>Puts a hit in the rows' terms; null when the weapon can't be named.</summary>
    private Shot? Describe(in Source source)
    {
        var ammo = source.Ammo;
        var weapon = IdOf(source.Weapon);
        if (weapon == null)
        {
            // The gun is gone, so its round is all that is left to name.
            weapon = ammo;
            ammo = string.Empty;
        }

        var kind = source.Kind;
        if (kind is WGFightKind.Gun or WGFightKind.Hitscan)
        {
            if (HasComp<FireControllableComponent>(source.Weapon))
                kind = WGFightKind.ShipGun;
        }
        else if (kind == WGFightKind.Melee)
        {
            if (source.Tool == source.Origin && _mobs.HasComp(source.Tool))
                kind = WGFightKind.Natural;
            else if (!HasComp<MeleeWeaponComponent>(source.Tool))
                kind = WGFightKind.Other;
        }

        return Describe(weapon, ammo, kind, source.Origin);
    }

    private Shot? Describe(string weapon, string ammo, WGFightKind kind, EntityUid? origin)
    {
        if (weapon.Length == 0)
            return null;

        // A gun names nobody but itself, so whoever holds it is the attacker.
        var attacker = origin is { } uid && !TerminatingOrDeleted(uid) ? _numob.Attacker(uid) : origin;
        var side = WGFightSide.Other;
        var species = string.Empty;
        if (attacker is { } who)
        {
            if (IsPlayed(who))
                side = WGFightSide.Player;
            else if (_mobs.HasComp(who))
                side = WGFightSide.Npc;

            if (_humanoids.TryComp(who, out var humanoid))
                species = humanoid.Species.Id;
        }

        return new Shot(weapon, ammo, kind, attacker, side, species);
    }

    /// <summary>The row a hit belongs to; null for self harm, a ghost's hit, or once the round has too many rows.</summary>
    private Row? FindRow(EntityUid target, Ledger ledger, in Shot shot, TimeSpan now)
    {
        if (shot.Attacker is { } attacker)
        {
            if (attacker == target || _ghosts.HasComp(attacker))
                return null;

            if (shot.Side == WGFightSide.Player && shot.Species.Length > 0)
            {
                if (!_players.TryGetValue(shot.Species, out var seen))
                    _players[shot.Species] = seen = new HashSet<EntityUid>();
                seen.Add(attacker);
            }
        }

        if (now >= ledger.OuterUntil)
            ReadOuter(target, ledger, now);

        var key = new WGFightKey(shot.Weapon, shot.Ammo, shot.Kind, ledger.Kind, ledger.Outer, ledger.Hardsuit, shot.Side,
            shot.Species, IsFriendly(target, ledger, shot));
        if (_rows.TryGetValue(key, out var row))
            return row;

        if (_rows.Count >= MaxRows)
        {
            if (!_full)
                Log.Warning($"This round has {MaxRows} different rows of fight statistics; new ones are left out.");
            _full = true;
            return null;
        }

        if (_rows.Count == 0)
        {
            _round = _ticker.RoundId;
            _day = DateTime.UtcNow.Date;
        }

        row = new Row(key);
        _rows.Add(key, row);
        return row;
    }

    private void ReadOuter(EntityUid target, Ledger ledger, TimeSpan now)
    {
        ledger.OuterUntil = now + FreshFor;
        ledger.Outer = string.Empty;
        ledger.Hardsuit = false;
        if (!_inventory.TryGetSlotEntity(target, OuterSlot, out var outer) || outer is not { } worn)
            return;

        ledger.Outer = IdOf(worn) ?? string.Empty;
        ledger.Hardsuit = _tags.HasTag(worn, HardsuitTag) || HasComp<ModPartComponent>(worn);
    }

    /// <summary>
    /// Whether attacker and target are on one side: the same company between players, whose factions say little, and
    /// friendly factions otherwise.
    /// </summary>
    private bool IsFriendly(EntityUid target, Ledger ledger, in Shot shot)
    {
        if (shot.Attacker is not { } attacker || TerminatingOrDeleted(attacker) || TerminatingOrDeleted(target))
            return false;

        if (shot.Side == WGFightSide.Player && ledger.Kind == WGFightTarget.Player)
        {
            return TryComp<CompanyComponent>(attacker, out var own) && TryComp<CompanyComponent>(target, out var theirs)
                && own.CompanyName.Id != NoCompany && !string.IsNullOrEmpty(own.CompanyName.Id)
                && own.CompanyName == theirs.CompanyName;
        }

        return _factions.IsEntityFriendly(attacker, target);
    }

    private void Count(Ledger ledger, Row row, float damage, TimeSpan now)
    {
        // Pellets of one shot, and the arms of one swing, land in the same tick and are one hit.
        if (ledger.UseRow != row || ledger.UseTick != _timing.CurTick)
        {
            row.Hits++;
            ledger.UseRow = row;
            ledger.UseTick = _timing.CurTick;
        }

        row.Damage += damage;
        ledger.LastHit = now;
        _dirty = true;
        if (ledger.Downer != null)
        {
            ledger.OnGround ??= new Dictionary<Row, float>();
            ledger.OnGround[row] = ledger.OnGround.GetValueOrDefault(row) + damage;
        }

        var hits = CollectionsMarshal.AsSpan(ledger.Hits);
        for (var i = hits.Length - 1; i >= 0 && now - hits[i].At < MergeWindow; i--)
        {
            if (hits[i].Row != row)
                continue;

            hits[i].Damage += damage;
            return;
        }

        var stale = 0;
        while (stale < hits.Length && now - hits[stale].At > Window)
        {
            stale++;
        }

        if (stale == 0 && hits.Length >= MaxHits)
            stale = 1;
        if (stale > 0)
            ledger.Hits.RemoveRange(0, stale);
        ledger.Hits.Add(new Hit(now, row, damage));
    }

    #endregion

    #region Falls

    private void OnMobState(MobStateChangedEvent args)
    {
        if (!Active)
            return;

        if (args.NewMobState == MobState.Dead)
            Fell(args.Target, true);
        else if (HasComp<WolfmedConsciousnessComponent>(args.Target))
            return; // OnConsciousness knows Downed too.
        else if (args.NewMobState == MobState.Critical)
            Fell(args.Target, false);
        else
            GotUp(args.Target);
    }

    private void OnConsciousness(Entity<MobStateComponent> ent, ref WolfmedConsciousnessChangedEvent args)
    {
        if (!Active || args.OldState == args.NewState)
            return;

        if (args.NewState == WolfmedConsciousness.Up)
            GotUp(ent);
        else
            Fell(ent, false);
    }

    private void OnRejuvenate(Entity<MobStateComponent> ent, ref RejuvenateEvent args)
    {
        // Wolfmed sets a healed body on its feet without saying so.
        GotUp(ent);
    }

    /// <summary>A conversion swaps the whole body, so what felled the old one is over.</summary>
    private void OnBiotype(ref WGBiotypeAppliedEvent args)
    {
        if (_ledgers.TryGetValue(args.Mob, out var ledger))
            ledger.ForgetFall();
    }

    private void GotUp(EntityUid target)
    {
        _down.Remove(target);
        if (_ledgers.TryGetValue(target, out var ledger))
            ledger.ForgetFall();
    }

    private void Fell(EntityUid target, bool dead)
    {
        var first = _down.Add(target);
        if (first || dead)
            _falls.Add(new Fall(target, _timing.CurTime, first, dead));
    }

    /// <summary>Leaves this tick's death out: an execution or a suicide says nothing about the weapon.</summary>
    public void Executed(EntityUid victim)
    {
        if (Active)
            _executed.Add(victim);
    }

    /// <summary>Credits the falls since the last update: who went down, and who died.</summary>
    private void SettleFalls()
    {
        foreach (var fall in _falls)
        {
            if (_executed.Contains(fall.Target) || !_ledgers.TryGetValue(fall.Target, out var ledger))
                continue;

            if (fall.First)
                PutDown(fall.Target, ledger, fall.At);

            if (!fall.Dead)
                continue;

            if (Killer(fall.Target, ledger, fall.At) is { } row)
            {
                row.Kills++;
                _dirty = true;
            }

            // Whoever is brought back starts anew.
            ledger.ForgetFall();
        }

        // The weapons that hurt them before don't get a death that comes of it later either.
        foreach (var victim in _executed)
        {
            if (!_ledgers.TryGetValue(victim, out var ledger))
                continue;

            ledger.ForgetFall();
            ledger.Hits.Clear();
        }

        _falls.Clear();
        _executed.Clear();
    }

    private void PutDown(EntityUid target, Ledger ledger, TimeSpan at)
    {
        if (Winner(ledger, at, out var damage) is not { } row)
            return;

        // Somebody who gets up and falls again in the same fight was put down once.
        if (ledger.DownedAt is not { } before || at - before > Window)
        {
            row.Downs++;
            ledger.DownedAt = at;
            _dirty = true;
            DownCounter.WithLabels(WGFightRows.Name(row.Key.Kind), WGFightRows.Name(row.Key.Target)).Inc();
        }

        if (!_down.Contains(target))
            return;

        ledger.Downer = row;
        ledger.DownerDamage = damage;
        ledger.FellAt = at;
        ledger.OnGround = null;
        ledger.Mind = _minds.TryComp(target, out var mind) ? mind.Mind : null;
    }

    /// <summary>
    /// Whose a death is: the weapon that put them down, unless another did more to them on the ground than that one did
    /// in all. Without a fall to go by, the weapon with the most damage lately.
    /// </summary>
    private Row? Killer(EntityUid target, Ledger ledger, TimeSpan at)
    {
        if (ledger.Downer is not { } downer || at - ledger.FellAt > DeathWindow || HasNewBody(target, ledger))
            return Winner(ledger, at, out _);

        if (ledger.OnGround == null)
            return downer;

        _weaponShares.Clear();
        _rowShares.Clear();
        foreach (var (row, damage) in ledger.OnGround)
        {
            Share(row, damage);
        }

        var own = ledger.DownerDamage + _weaponShares.GetValueOrDefault(downer.Key.Weapon);
        _weaponShares.Remove(downer.Key.Weapon);
        return _weaponShares.Count > 0 && Best(out var most) is { } other && most > own ? other : downer;
    }

    /// <summary>Whether the player who fell has left this body for another one, a ghost aside.</summary>
    private bool HasNewBody(EntityUid target, Ledger ledger)
    {
        return ledger.Mind is { } mind && TryComp<MindComponent>(mind, out var comp)
            && comp.OwnedEntity is { } body && body != target && !_ghosts.HasComp(body);
    }

    /// <summary>The weapon with the most damage in the window before a fall, as the row it did most of that in.</summary>
    private Row? Winner(Ledger ledger, TimeSpan at, out float damage)
    {
        _weaponShares.Clear();
        _rowShares.Clear();
        foreach (var hit in ledger.Hits)
        {
            if (at - hit.At <= Window)
                Share(hit.Row, hit.Damage);
        }

        damage = 0f;
        return _weaponShares.Count == 0 ? null : Best(out damage);
    }

    private void Share(Row row, float damage)
    {
        var weapon = row.Key.Weapon;
        _weaponShares[weapon] = _weaponShares.GetValueOrDefault(weapon) + damage;
        _rowShares[row] = _rowShares.GetValueOrDefault(row) + damage;
    }

    /// <summary>The weapon with the largest share, as its largest row. There has to be one.</summary>
    private Row Best(out float damage)
    {
        var (weapon, most) = _weaponShares.MaxBy(pair => pair.Value);
        damage = most;
        return _rowShares.Where(pair => pair.Key.Key.Weapon == weapon).MaxBy(pair => pair.Value).Key;
    }

    #endregion

    #region Writing

    /// <summary>Forgets targets nobody has hit lately, blasts that are long over and the fallen that are gone.</summary>
    private void Sweep()
    {
        var now = _timing.CurTime;
        foreach (var (uid, ledger) in _ledgers)
        {
            if (now - ledger.LastHit <= Window)
                continue;

            // Somebody still lying where a weapon put them is remembered until their death can't be its any more.
            if (ledger.Downer == null || now - ledger.FellAt > DeathWindow || Deleted(uid))
                _ledgers.Remove(uid);
        }

        _down.RemoveWhere(uid => Deleted(uid));
        SweepBlasts();
    }

    /// <summary>
    /// Copies the round's rows and writes them after the write that is already on its way. The copy is all that happens
    /// on the main thread. Returns when they are stored.
    /// </summary>
    public Task FlushAsync()
    {
        SettleFalls();
        if (!_dirty || !_enabled)
            return _write;

        _dirty = false;
        var tallies = new List<WGFightTally>(_rows.Count);
        foreach (var row in _rows.Values)
        {
            tallies.Add(new WGFightTally(row.Key, row.Hits, row.Damage, row.Downs, row.Kills));
        }

        var rare = new HashSet<string>();
        foreach (var (species, seen) in _players)
        {
            if (seen.Count < WGFightRows.RareBelow)
                rare.Add(species);
        }

        _write = WriteAsync(_write, _round, _day, tallies, rare);
        return _write;
    }

    /// <summary>Writes one copy of a round. Never throws.</summary>
    private async Task WriteAsync(Task before, int round, DateTime day, List<WGFightTally> tallies, HashSet<string> rare)
    {
        await before;
        for (var attempt = 1; attempt <= WriteAttempts; attempt++)
        {
            try
            {
                await _db.SaveBalanceFightsAsync(round, day, tallies, rare);
                return;
            }
            catch (Exception e)
            {
                Log.Error($"Failed to write the fight statistics of round {round}, try {attempt} of {WriteAttempts}: {e}");
            }

            if (attempt < WriteAttempts)
                await Task.Delay(RetryDelay);
        }
    }

    /// <summary>Deletes rows past their age, once a round. Never throws.</summary>
    private async Task PruneAsync(Task before)
    {
        var days = _cfg.GetCVar(WGBalanceStatsCVars.StatsDays);
        await before;
        if (days <= 0)
            return;

        try
        {
            await _db.PruneBalanceFightsAsync(DateTime.UtcNow.Date.AddDays(-days));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to delete old fight statistics: {e}");
        }
    }

    #endregion

    /// <summary>This round's rows as they stand.</summary>
    public List<WGFightTally> Tallies()
    {
        SettleFalls();
        return _rows.Values.Select(row => new WGFightTally(row.Key, row.Hits, row.Damage, row.Downs, row.Kills)).ToList();
    }
}
