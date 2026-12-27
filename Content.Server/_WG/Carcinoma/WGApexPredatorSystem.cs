using System.Numerics;
using Content.Server._WG.Fauna;
using Content.Shared._WG.Fauna;
using Content.Shared.Damage;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Carcinoma;

/// <summary>Handles the Gut's roaming predators independently of the heart's defenders.</summary>
public sealed partial class WGApexPredatorSystem : EntitySystem
{
    [Dependency] private FaunaHelperSystem _fauna = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    private readonly List<Vector2i> _tiles = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGApexPredatorComponent, FaunaChargeHitEvent>(OnChargeHit);
        SubscribeLocalEvent<WGApexPredatorComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGApexPredatorComponent, MobStateChangedEvent>(OnStateChanged);
    }

    /// <summary>Move both bodies back under physics so a wall can stop the haul.</summary>
    private void OnChargeHit(Entity<WGApexPredatorComponent> ent, ref FaunaChargeHitEvent args)
    {
        if (ent.Comp.HaulDistance <= 0 || !_mobs.IsAlive(ent) || !_mobs.IsAlive(args.Target))
            return;

        var retreat = _transform.GetWorldPosition(ent) - _transform.GetWorldPosition(args.Target);
        if (retreat.LengthSquared() < 0.01f)
            return;

        var displacement = Vector2.Normalize(retreat) * ent.Comp.HaulDistance;
        // Throw impulses add to velocity. Stop the forward charge before reversing both bodies.
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _physics.SetLinearVelocity(args.Target, Vector2.Zero);
        _throwing.TryThrow(ent, displacement, 9f, compensateFriction: true, animated: false, playSound: false, doSpin: false);
        _throwing.TryThrow(args.Target, displacement, 9f, ent, pushbackRatio: 0f, compensateFriction: true,
            animated: false, doSpin: false);
    }

    /// <summary>Consume the call on windup so healing cannot trigger another brood.</summary>
    private void OnDamaged(Entity<WGApexPredatorComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Call is not { } sound || !args.DamageIncreased || !_mobs.IsAlive(ent)
            || !_thresholds.TryGetDeadThreshold(ent, out var dead)
            || args.Damageable.TotalDamage * 2 < dead.Value || args.Damageable.TotalDamage >= dead.Value)
            return;

        ent.Comp.Call = null;
        ent.Comp.AnswerAt = _timing.CurTime + TimeSpan.FromSeconds(2);
        _audio.PlayPvs(sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-apex-choir-call"), ent, PopupType.LargeCaution);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<WGApexPredatorComponent>();
        while (query.MoveNext(out var uid, out var predator))
        {
            if (predator.AnswerAt is not { } due || _timing.CurTime < due)
                continue;

            predator.AnswerAt = null;
            var xform = Transform(uid);
            if (!_mobs.IsAlive(uid) || !TryComp<MapGridComponent>(xform.ParentUid, out var map))
                continue;

            var grid = xform.ParentUid;
            var centre = _map.TileIndicesFor(grid, map, xform.Coordinates);
            _fauna.GetFreeTiles(grid, map, centre, 2, FaunaTileShape.SquareNoCentre, _tiles,
                tile => _interaction.InRangeUnobstructed(uid, _map.GridTileToLocal(grid, map, tile), 3f));
            _random.Shuffle(_tiles);
            for (var i = 0; i < Math.Min(3, _tiles.Count); i++)
                SpawnAttachedTo("WGMobCavernBloodLeech", _map.GridTileToLocal(grid, map, _tiles[i]));
        }
    }

    private void OnStateChanged(Entity<WGApexPredatorComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        ent.Comp.AnswerAt = null;
        SpawnAttachedTo(ent.Comp.Specimen, Transform(ent).Coordinates);
        QueueDel(ent);
    }
}
