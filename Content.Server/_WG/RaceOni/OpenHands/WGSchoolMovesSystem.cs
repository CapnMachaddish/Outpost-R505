using Content.Server.Administration.Logs;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.OpenHands;

/// <summary>
/// What a school's moves do to the other body. Mountain walks people back, River catches the arm that swings and throws
/// whoever it holds. Bell needs nothing here: its blow is all numbers on the mode.
/// </summary>
public sealed partial class WGSchoolMovesSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGMoveRulesSystem _rules = default!;
    [Dependency] private WGPersonMoveSystem _move = default!;

    /// <summary>How near a held body has to be to be thrown, in tiles.</summary>
    private const float GripReach = 2f;

    /// <summary>Moves waiting for the blow that starts them to finish.</summary>
    private readonly List<Action> _waiting = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateComponent, WGMeleeLandedEvent>(OnLanded);
        SubscribeLocalEvent<MobStateComponent, WGMeleeGuardedEvent>(OnGuarded);
        SubscribeLocalEvent<WGHandSchoolsComponent, WGMeleeHeavyReleasedEvent>(OnReleased);
        SubscribeLocalEvent<WGHandSchoolsComponent, WGMeleeParriedEvent>(OnParried);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_waiting.Count == 0)
            return;

        var moves = _waiting.ToArray();
        _waiting.Clear();
        foreach (var move in moves)
        {
            move();
        }
    }

    private void OnLanded(Entity<MobStateComponent> ent, ref WGMeleeLandedEvent args)
    {
        QueuePush(args.Attacker, ent, args.Heavy, args.Mode);
    }

    /// <summary>A guard stops the hand, not the weight behind it. They go back with their guard up.</summary>
    private void OnGuarded(Entity<MobStateComponent> ent, ref WGMeleeGuardedEvent args)
    {
        QueuePush(args.Attacker, ent, args.Heavy, args.Mode);
    }

    private void QueuePush(EntityUid by, EntityUid target, bool heavy, WGMeleeModePrototype mode)
    {
        if (heavy && mode.PushDistance > 0f)
            _waiting.Add(() => TryPush(by, target, mode.PushDistance));
    }

    /// <summary>Walks someone back on their feet. Someone who isn't fighting is only moved out of the way.</summary>
    public bool TryPush(EntityUid by, EntityUid target, float distance)
    {
        if (TerminatingOrDeleted(by) || TerminatingOrDeleted(target) || !TryComp<WGOpenHandsComponent>(by, out var hands))
            return false;

        if (!_melee.IsFighting(target))
            distance = MathF.Min(distance, hands.GentlePush);

        var way = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(by);
        return _move.TrySend(by, target, way, distance, hands.PushSpeed);
    }

    private void OnReleased(Entity<WGHandSchoolsComponent> ent, ref WGMeleeHeavyReleasedEvent args)
    {
        if (args.Mode.ThrowDistance <= 0f || args.Weapon != ent.Owner || _melee.Held(ent) is not { } held)
            return;

        var by = ent.Owner;
        var distance = args.Mode.ThrowDistance;
        _waiting.Add(() => TryThrow(by, held, distance));
    }

    /// <summary>
    /// Throws whoever someone holds the way they face. A dodge, a raised guard or a peaceful mind stops it.
    /// </summary>
    public bool TryThrow(EntityUid by, EntityUid target, float distance)
    {
        if (TerminatingOrDeleted(by) || TerminatingOrDeleted(target) || _melee.Held(by) != target || !TryComp<WGOpenHandsComponent>(by, out var hands))
            return false;

        var here = _transform.GetMapCoordinates(by);
        var there = _transform.GetMapCoordinates(target);
        if (here.MapId != there.MapId || (there.Position - here.Position).Length() > GripReach)
            return false;

        var braced = TryComp<WGMeleeCombatantComponent>(target, out var fighter)
                     && (fighter.Guarding || _timing.CurTime < fighter.EvadeUntil);
        if (braced || !_melee.IsFighting(target)
            || !_move.TrySend(by, target, _transform.GetWorldRotation(by).ToWorldVec(), distance, hands.Speed, hands.DownTime, hands.WallDamage, thrown: true))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-fails", ("target", Identity.Entity(target, EntityManager))), by, by);
            return false;
        }

        // On their back, but no longer open: they can guard from the floor.
        _melee.EndExposure(target);
        _popup.PopupEntity(Loc.GetString("wg-oni-throw", ("user", Identity.Entity(by, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            target, PopupType.MediumCaution);
        _adminLog.Add(LogType.Throw, LogImpact.Low, $"{ToPrettyString(by):player} threw {ToPrettyString(target):target} with their hands");
        return true;
    }

    private void OnParried(Entity<WGHandSchoolsComponent> ent, ref WGMeleeParriedEvent args)
    {
        if (_melee.Stance(ent)?.Catches != true)
            return;

        var by = ent.Owner;
        var target = args.Attacker;
        _waiting.Add(() => TryCatch(by, target));
    }

    /// <summary>Takes hold of the arm that swung, and turns its owner past to the other side if there is room.</summary>
    public bool TryCatch(EntityUid by, EntityUid target)
    {
        if (TerminatingOrDeleted(by) || TerminatingOrDeleted(target) || !_rules.CanMove(by, target) || !_pulling.TryStartPull(by, target))
            return false;

        var here = _transform.GetMapCoordinates(by);
        var there = _transform.GetMapCoordinates(target);
        var spot = new MapCoordinates(here.Position * 2f - there.Position, here.MapId);
        if (here.MapId == there.MapId && _move.IsClear(target, here, spot))
            _transform.SetMapCoordinates(target, spot);

        // It counts as a move. Only the throw it leads to can follow at once.
        _move.Spare(target, by, caught: true);
        _popup.PopupEntity(Loc.GetString("wg-oni-catch", ("user", Identity.Entity(by, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            target, PopupType.MediumCaution);
        return true;
    }
}
