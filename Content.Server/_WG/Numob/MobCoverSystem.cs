using Content.Shared.GameTicking;
using Content.Shared.Damage.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Numerics;
using Content.Shared.Mobs.Systems;
using Content.Server.NPC.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Server._WG.Numob;

/// <summary>Line-of-fire checks, ally spacing and danger spots for mobs taking cover.</summary>
public sealed partial class MobCoverSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>What bullets hit. Both "hidden from" and "clear shot at" use it, so the two never disagree.</summary>
    public const CollisionGroup BulletMask = CollisionGroup.Impassable | CollisionGroup.BulletImpassable;
    private const CollisionGroup BeamMask = CollisionGroup.Opaque;

    /// <summary>The most death blocks remembered at once.</summary>
    private const int SweepAt = 64;
    private const int BlockSize = 3;

    /// <summary>Most line-of-fire answers kept in one tick before the cache starts over.</summary>
    private const int ExposedCap = 16384;

    private readonly Dictionary<(EntityUid Grid, Vector2i Block), (float Count, TimeSpan At)> _danger = new();

    /// <summary>This tick's line-of-fire answers, so mobs searching against the same threat share their rays.</summary>
    private readonly Dictionary<(MapId Map, Vector2 From, Vector2 To, bool Beams), bool> _exposed = new();

    private GameTick _exposedTick;
    private readonly HashSet<Entity<MobCoverComponent>> _allies = new();
    private readonly HashSet<Entity<MobSensesComponent>> _shooters = new();
    private readonly HashSet<Entity<ActorComponent>> _players = new();
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<RequireProjectileTargetComponent> _passQuery;
    private EntityQuery<ShipShieldComponent> _shieldQuery;
    private SharedInteractionSystem.Ignored _ignored = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        _mobQuery = GetEntityQuery<MobStateComponent>();
        _passQuery = GetEntityQuery<RequireProjectileTargetComponent>();
        _shieldQuery = GetEntityQuery<ShipShieldComponent>();
        // A ship's shield only stops ship weapons, so it is no cover from a gun.
        _ignored = uid => _mobQuery.HasComp(uid)
            || _passQuery.TryComp(uid, out var pass) && pass.Active
            || _shieldQuery.HasComp(uid);

        UpdatesAfter.Add(typeof(MobSensesSystem));
        UpdatesBefore.Add(typeof(NPCSystem));
    }

    /// <summary>Rolls each awake mob's duck from an armed hostile, so <see cref="WantsCover"/> only reads it.</summary>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var query = EntityQueryEnumerator<MobCoverComponent, MobSensesComponent, ActiveNPCComponent>();
        while (query.MoveNext(out var uid, out var cover, out var senses, out _))
        {
            if (!_ai.Dozing(uid))
                UpdateDuck((uid, cover), senses);
        }
    }

    /// <summary>
    /// Whether the entity holds a gun that fires beams, which pass glass and stop only at opaque walls.
    /// </summary>
    public bool FiresBeams(EntityUid? uid)
    {
        return uid is { } shooter
            && _gun.TryGetGun(shooter, out var gun)
            && HasComp<HitscanBatteryAmmoProviderComponent>(gun);
    }

    /// <summary>Line-of-fire rays cast since the server started; a cached answer casts none.</summary>
    public long RaysCast { get; private set; }

    /// <summary>
    /// True when the threat has a clear line of fire to the position, past mobs and low objects. With
    /// <paramref name="beams"/> only opaque walls stop the line, as they stop a laser. Answers hold for the tick.
    /// </summary>
    public bool IsExposed(MapCoordinates threat, MapCoordinates position, bool beams = false)
    {
        if (threat.MapId != position.MapId)
            return false;

        var range = (position.Position - threat.Position).Length() + 0.1f;
        if (range > SharedInteractionSystem.MaxRaycastRange)
            return false;

        if (_timing.CurTick != _exposedTick || _exposed.Count >= ExposedCap)
        {
            _exposedTick = _timing.CurTick;
            _exposed.Clear();
        }

        var key = (threat.MapId, threat.Position, position.Position, beams);
        if (_exposed.TryGetValue(key, out var cached))
            return cached;

        RaysCast++;
        var exposed = _interaction.InRangeUnobstructed(threat, position, range, beams ? BeamMask : BulletMask, _ignored);
        _exposed[key] = exposed;
        return exposed;
    }

    /// <summary>True when the position and the points a margin to each side are out of the threat's fire.</summary>
    public bool IsHidden(MapCoordinates threat, MapCoordinates position, float margin, bool beams = false)
    {
        if (IsExposed(threat, position, beams))
            return false;

        var delta = position.Position - threat.Position;
        var length = delta.Length();
        if (margin <= 0f || length < 0.01f)
            return true;

        var side = new Vector2(-delta.Y, delta.X) / length * margin;
        return !IsExposed(threat, new MapCoordinates(position.Position + side, position.MapId), beams)
            && !IsExposed(threat, new MapCoordinates(position.Position - side, position.MapId), beams);
    }

    /// <summary>Starts the mob's fire window (<see cref="MobCoverComponent.FireWindow"/>): it has a shot and takes it.</summary>
    public void OpenFireWindow(EntityUid uid)
    {
        if (TryComp<MobCoverComponent>(uid, out var cover))
            cover.FireUntil = _timing.CurTime + cover.FireWindow;
    }

    /// <summary>True while the mob ducks from an armed hostile. Changes nothing; <see cref="UpdateDuck"/> rolls it.</summary>
    public bool WantsCover(Entity<MobCoverComponent> ent, MobSensesComponent senses)
    {
        var cover = ent.Comp;
        return cover.WhenThreatHasGun
            && senses.Hostile != null
            && senses.Guns > 0
            && cover.GunSeenOn == senses.Hostile
            && _timing.CurTime < cover.DuckUntil;
    }

    /// <summary>Rerolls the duck on a newly armed hostile or a new aim pause.</summary>
    private void UpdateDuck(Entity<MobCoverComponent> ent, MobSensesComponent senses)
    {
        var cover = ent.Comp;
        if (!cover.WhenThreatHasGun || senses.Hostile == null || senses.Guns == 0)
        {
            cover.GunSeenOn = null;
            return;
        }

        var pause = CompOrNull<MobAimComponent>(ent)?.PauseUntil ?? TimeSpan.Zero;
        var first = cover.GunSeenOn != senses.Hostile;
        if (!first && cover.LastPause == pause)
            return;
        if (first)
            _bark.TryBark(ent, MobBarkKind.Gun, target: senses.Hostile);

        var now = _timing.CurTime;
        cover.GunSeenOn = senses.Hostile;
        cover.LastPause = pause;
        var chance = senses.Allies + 1 >= cover.PushRatio * senses.Hostiles ? cover.DuckChance * cover.PushDuckScale : cover.DuckChance;
        // Inside a fire window the mob is taking its shot, so no new duck is rolled.
        var duck = now >= cover.FireUntil && (first ? cover.DuckOnSight : _random.Prob(chance));
        cover.DuckUntil = duck
            ? now + TimeSpan.FromSeconds(_random.NextFloat(cover.DuckMin, cover.DuckMax))
            : now;
    }

    /// <summary>
    /// Fills the list with positions of living allies, the allied players among them, and other mobs' claimed tiles in
    /// range, so a mob never takes cover on top of a player fighting beside it.
    /// </summary>
    public void GetAvoid(EntityUid owner, EntityUid grid, MapCoordinates own, float range, List<Vector2> into)
    {
        into.Clear();
        _allies.Clear();
        _lookup.GetEntitiesInRange(own, range, _allies);
        foreach (var ally in _allies)
        {
            if (ally.Owner != owner && _mobState.IsAlive(ally) && _ai.IsAlly(owner, ally.Owner))
                into.Add(_transform.ToCoordinates(grid, _transform.GetMapCoordinates(ally)).Position);
        }

        AddAlliedPlayers(owner, grid, own, range, into, armed: false);
        _errands.AddOtherTileClaims(owner, grid, _transform.ToCoordinates(grid, own).Position, range, into);
    }

    /// <summary>
    /// Fills the list with grid positions of living allies within range that see a hostile, and of allied players
    /// holding a gun, whose line of fire the mob keeps out of.
    /// </summary>
    public void GetShooters(EntityUid owner, EntityUid grid, MapCoordinates own, float range, List<Vector2> into)
    {
        into.Clear();
        _shooters.Clear();
        _lookup.GetEntitiesInRange(own, range, _shooters);
        foreach (var ally in _shooters)
        {
            if (ally.Owner != owner
                && ally.Comp.HostileVisible
                && _mobState.IsAlive(ally)
                && _ai.IsAlly(owner, ally.Owner))
                into.Add(_transform.ToCoordinates(grid, _transform.GetMapCoordinates(ally)).Position);
        }

        AddAlliedPlayers(owner, grid, own, range, into, armed: true);
    }

    /// <summary>
    /// Adds the grid positions of living allied players in range, only those holding a gun when <paramref name="armed"/>.
    /// A player in a body numob already lists is skipped.
    /// </summary>
    private void AddAlliedPlayers(EntityUid owner, EntityUid grid, MapCoordinates own, float range, List<Vector2> into, bool armed)
    {
        _players.Clear();
        _lookup.GetEntitiesInRange(own, range, _players);
        foreach (var player in _players)
        {
            if (player.Owner == owner
                || (armed ? HasComp<MobSensesComponent>(player) : HasComp<MobCoverComponent>(player))
                || !_mobState.IsAlive(player)
                || armed && !_gun.TryGetGun(player, out _)
                || !_ai.IsAlly(owner, player.Owner))
                continue;

            into.Add(_transform.ToCoordinates(grid, _transform.GetMapCoordinates(player)).Position);
        }
    }

    /// <summary>Adds a death to the 3x3 tile block where a mob fell, dropping the oldest block if full.</summary>
    public void RecordDeath(EntityUid fallen)
    {
        var xform = Transform(fallen);
        if (xform.GridUid is not { } grid)
            return;

        var now = _timing.CurTime;
        var local = _transform.ToCoordinates(grid, _transform.GetMapCoordinates(fallen, xform)).Position;
        var key = (grid, Block(new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y))));
        if (_danger.Count >= SweepAt && !_danger.ContainsKey(key))
        {
            var oldest = key;
            var oldestAt = TimeSpan.MaxValue;
            foreach (var (entry, danger) in _danger)
            {
                if (danger.At < oldestAt)
                    (oldest, oldestAt) = (entry, danger.At);
            }

            _danger.Remove(oldest);
        }

        _danger[key] = (_danger.GetValueOrDefault(key).Count + 1f, now);
    }

    /// <summary>Deaths in the tile's block, fading to zero over the memory time since the last one.</summary>
    public float GetDanger(EntityUid grid, Vector2i tile, TimeSpan memory)
    {
        if (_danger.Count == 0 || !_danger.TryGetValue((grid, Block(tile)), out var danger))
            return 0f;

        var left = 1f - (float) ((_timing.CurTime - danger.At) / memory);
        return left <= 0f ? 0f : danger.Count * left;
    }

    /// <summary>Adds a path cost to every tile of each block where a mob died lately, fading with time.</summary>
    public void AddDeathCosts(Dictionary<(EntityUid Grid, Vector2i Tile), float> into, float perDeath, float cap,
        TimeSpan memory)
    {
        var now = _timing.CurTime;
        foreach (var ((grid, block), danger) in _danger)
        {
            var left = 1f - (float) ((now - danger.At) / memory);
            if (left <= 0f)
                continue;

            var cost = MathF.Min(cap, perDeath * danger.Count * left);
            for (var x = 0; x < BlockSize; x++)
            {
                for (var y = 0; y < BlockSize; y++)
                {
                    var key = (grid, new Vector2i(block.X * BlockSize + x, block.Y * BlockSize + y));
                    into[key] = into.GetValueOrDefault(key) + cost;
                }
            }
        }
    }

    private static Vector2i Block(Vector2i tile)
    {
        return new Vector2i((int) MathF.Floor(tile.X / (float) BlockSize),
            (int) MathF.Floor(tile.Y / (float) BlockSize));
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _danger.Clear();
        _exposed.Clear();
    }
}
