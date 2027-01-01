using System.Numerics;
using Content.Server._WG.Remade.Abilities;
using Content.Server._WG.Remade.Conversion;
using Content.Server.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.Interaction.Events;
using Content.Shared.Jittering;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Remade.Holds;

/// <summary>
/// What the Remade do to someone they have hold of. A pin roots the victim and leaves their hands free: they wrench
/// loose by moving, by hurting the Remade or cutting its limb off, or by a friend shoving it away, and can't be pinned
/// again for a while. Riders slow them and are thrown off the same way. A stagger is a short slow in place of a knockdown.
/// </summary>
public sealed partial class WGRemadeHoldSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    /// <summary>A pin breaks when the two are further apart than this.</summary>
    private const float PinRange = 2.6f;

    /// <summary>Fresh movement presses that throw every rider off.</summary>
    private const int RiderTugs = 4;

    /// <summary>However many ride someone, they keep this much of their speed.</summary>
    private const float RiderFloor = 0.35f;

    private static readonly TimeSpan TugGap = TimeSpan.FromSeconds(0.18);
    private static readonly ProtoId<AlertPrototype> DefaultAlert = "WGRemadeHeld";

    private readonly List<Entity<WGRemadeHeldComponent>> _held = new();
    private readonly List<EntityUid> _gone = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRemadeHeldComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGRemadeHeldComponent, MoveInputEvent>(OnMoveInput);
        SubscribeLocalEvent<WGRemadeHeldComponent, MobStateChangedEvent>(OnVictimState);
        SubscribeLocalEvent<WGRemadeHeldComponent, ComponentShutdown>(OnHeldShutdown);
        SubscribeLocalEvent<WGRemadeHoldingComponent, AttackAttemptEvent>(OnHolderAttack);
        SubscribeLocalEvent<WGRemadeHoldingComponent, DisarmedEvent>(OnHolderShoved);
        InitializeFeeding();
        InitializeLimbs();
    }

    private void OnSpeed(Entity<WGRemadeHeldComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var factor = SpeedFactor(ent.Comp, _timing.CurTime);
        if (factor < 1f)
            args.ModifySpeed(factor, factor);
    }

    /// <summary>What a victim's speed is multiplied by: nothing while pinned, less for each rider, and no lower than a stagger's slow.</summary>
    public static float SpeedFactor(WGRemadeHeldComponent held, TimeSpan now)
    {
        if (held.Pin != null)
            return 0f;

        var factor = 1f;
        foreach (var slow in held.Riders.Values)
        {
            factor *= slow;
        }

        if (held.Riders.Count > 0)
            factor = MathF.Max(factor, RiderFloor);

        factor = MathF.Min(factor, Harshest(held, now));
        return Math.Clamp(factor, 0f, 1f);
    }

    /// <summary>The slow of the harshest stagger still running, or 1 with none.</summary>
    public static float Harshest(WGRemadeHeldComponent held, TimeSpan now)
    {
        var slow = 1f;
        foreach (var stagger in held.Staggers)
        {
            if (now < stagger.Until)
                slow = MathF.Min(slow, stagger.Slow);
        }

        return slow;
    }

    private void OnMoveInput(Entity<WGRemadeHeldComponent> ent, ref MoveInputEvent args)
    {
        var held = ent.Comp;
        if (held.Pin == null && held.Riders.Count == 0)
            return;

        var pressed = args.Entity.Comp.HeldMoveButtons & MoveButtons.AnyDirection;
        var before = args.OldMovement & MoveButtons.AnyDirection;
        if ((pressed & ~before) == MoveButtons.None)
            return;

        Tug(ent);
    }

    /// <summary>One wrench against whatever has hold of them. Returns whether it counted.</summary>
    public bool Tug(Entity<WGRemadeHeldComponent> ent)
    {
        var held = ent.Comp;
        var now = _timing.CurTime;
        if (now < held.NextTug || !_mobState.IsAlive(ent))
            return false;

        if (held.Pin == null && held.Riders.Count == 0)
            return false;

        held.NextTug = now + TugGap;
        held.Tugs++;
        _jitter.DoJitter(ent, TimeSpan.FromSeconds(0.35), true, 6f, 10f, true);
        var feeder = CompOrNull<WGRemadeFeederComponent>(held.Pin);
        _audio.PlayPvs(feeder?.StruggleSound ?? new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg"), ent,
            AudioParams.Default.WithVolume(-5f).WithVariation(0.15f));

        if (held.Pin != null)
        {
            if (held.Tugs >= held.TugsNeeded)
                Break(ent.Owner, WGHoldBreak.Struggled);

            return true;
        }

        if (held.Tugs >= RiderTugs)
            ShakeOff(ent);

        return true;
    }

    private void OnVictimState(Entity<WGRemadeHeldComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        // Whatever is still on them when they die takes one more piece.
        if (ent.Comp.Pin != null || _timing.CurTime < ent.Comp.HelplessUntil)
            TearIfSwarmed(ent, true);

        Break(ent.Owner, WGHoldBreak.Lost);
    }

    private void OnHeldShutdown(Entity<WGRemadeHeldComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Pin is { } holder && TryComp<WGRemadeHoldingComponent>(holder, out var holding) && holding.Victim == ent.Owner)
            holding.Victim = null;

        _alerts.ClearAlert(ent, DefaultAlert);
    }

    private void OnHolderAttack(Entity<WGRemadeHoldingComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnHolderShoved(Entity<WGRemadeHoldingComponent> ent, ref DisarmedEvent args)
    {
        if (ent.Comp.Victim is not { } victim || args.Handled)
            return;

        Break(victim, WGHoldBreak.Shoved, args.Source);
        args.Handled = true;
        args.PopupPrefix = "disarm-action-";
    }

    /// <summary>Whether a Remade could pin them now: alive, not one of the Remade, not pinned and not just let go.</summary>
    public bool CanPin(EntityUid victim)
    {
        if (TerminatingOrDeleted(victim)
            || !HasComp<MobStateComponent>(victim)
            || _mobState.IsDead(victim)
            || HasComp<WGRemadeComponent>(victim)
            || HasComp<WGRemadeAbilitiesComponent>(victim))
        {
            return false;
        }

        return !TryComp<WGRemadeHeldComponent>(victim, out var held)
            || held.Pin == null && _timing.CurTime >= held.MercyUntil;
    }

    /// <summary>
    /// Pins a victim on a Remade's limb. <paramref name="tugs"/> wrenches free them; thrown off, the Remade reels for
    /// <paramref name="reel"/> seconds, and nothing pins the victim again for <paramref name="mercy"/>.
    /// </summary>
    public bool TryPin(EntityUid holder, EntityUid victim, int tugs, float reel, float mercy)
    {
        if (holder == victim || !CanPin(victim) || TerminatingOrDeleted(holder))
            return false;

        var now = _timing.CurTime;
        var feeder = CompOrNull<WGRemadeFeederComponent>(holder);
        var held = EnsureComp<WGRemadeHeldComponent>(victim);
        held.Pin = holder;
        held.PinnedAt = now;
        held.Tugs = 0;
        held.TugsNeeded = Math.Max(1, tugs);
        held.PinMercy = mercy;
        held.NextTear = now + TimeSpan.FromSeconds(feeder?.TearAfter ?? 3.5f);

        var holding = EnsureComp<WGRemadeHoldingComponent>(holder);
        holding.Victim = victim;
        holding.Reel = reel;
        holding.Mercy = mercy;
        holding.ReelUntil = TimeSpan.Zero;

        _movement.RefreshMovementSpeedModifiers(victim);
        _alerts.ShowAlert(victim, feeder?.HeldAlert ?? DefaultAlert);
        _adminLog.Add(LogType.MeleeHit, LogImpact.Low, $"{ToPrettyString(holder):remade} pinned {ToPrettyString(victim):victim}");

        var ev = new WGRemadePinnedEvent(holder, victim);
        RaiseLocalEvent(ref ev);
        return true;
    }

    /// <summary>Whether this Remade has this victim pinned.</summary>
    public bool IsPinnedBy(EntityUid victim, EntityUid holder)
    {
        return TryComp<WGRemadeHeldComponent>(victim, out var held) && held.Pin == holder;
    }

    /// <summary>Whether anything pins them.</summary>
    public bool IsPinned(EntityUid victim)
    {
        return TryComp<WGRemadeHeldComponent>(victim, out var held) && held.Pin != null;
    }

    /// <summary>Whether a Remade is reeling from being thrown off someone.</summary>
    public bool IsReeling(EntityUid holder)
    {
        return TryComp<WGRemadeHoldingComponent>(holder, out var holding) && _timing.CurTime < holding.ReelUntil;
    }

    /// <summary>Ends the pin on a victim and tells everyone how it ended.</summary>
    public void Break(EntityUid victim, WGHoldBreak reason, EntityUid? by = null)
    {
        if (!TryComp<WGRemadeHeldComponent>(victim, out var held) || held.Pin is not { } holder)
            return;

        var now = _timing.CurTime;
        held.Pin = null;
        held.Tugs = 0;
        var mercy = held.PinMercy;
        if (TryComp<WGRemadeHoldingComponent>(holder, out var holding))
        {
            holding.Victim = null;
            holding.LastBreak = reason;
            var reel = reason switch
            {
                WGHoldBreak.Struggled or WGHoldBreak.Shoved => holding.Reel,
                WGHoldBreak.Hurt or WGHoldBreak.Severed => holding.Reel * 1.5f,
                _ => 0f,
            };

            if (reel > 0f && !TerminatingOrDeleted(holder) && !_mobState.IsDead(holder))
                holding.ReelUntil = now + TimeSpan.FromSeconds(reel);
            else
                RemCompDeferred<WGRemadeHoldingComponent>(holder);
        }

        held.MercyUntil = now + TimeSpan.FromSeconds(mercy);
        if (TerminatingOrDeleted(victim))
            return;

        _movement.RefreshMovementSpeedModifiers(victim);
        var feeder = CompOrNull<WGRemadeFeederComponent>(holder);
        _alerts.ClearAlert(victim, feeder?.HeldAlert ?? DefaultAlert);
        // The limb comes back out, whoever pulled.
        if (reason != WGHoldBreak.Lost)
            _audio.PlayPvs(feeder?.ReleaseSound, victim);

        Announce(victim, holder, reason, by);
    }

    private void Announce(EntityUid victim, EntityUid holder, WGHoldBreak reason, EntityUid? by)
    {
        if (reason == WGHoldBreak.Lost || TerminatingOrDeleted(holder))
            return;

        var id = reason switch
        {
            WGHoldBreak.Struggled => "wg-remade-hold-struggled",
            WGHoldBreak.Shoved => "wg-remade-hold-shoved",
            WGHoldBreak.Hurt => "wg-remade-hold-hurt",
            WGHoldBreak.Severed => "wg-remade-hold-severed",
            WGHoldBreak.Dragged => "wg-remade-hold-dragged",
            _ => "wg-remade-hold-released",
        };

        var helper = by is { } someone && !TerminatingOrDeleted(someone) ? someone : victim;
        _popup.PopupEntity(Loc.GetString(id, ("mob", holder), ("target", victim), ("user", helper)), victim, PopupType.Medium);
    }

    /// <summary>A Remade lets go of whoever it has pinned and stops reeling: its ability is over.</summary>
    public void Drop(EntityUid holder)
    {
        if (!TryComp<WGRemadeHoldingComponent>(holder, out var holding))
            return;

        if (holding.Victim is { } victim)
            Break(victim, WGHoldBreak.Released);

        RemCompDeferred<WGRemadeHoldingComponent>(holder);
    }

    /// <summary>Sets a Remade clinging to a victim, who keeps this much of their speed for it.</summary>
    public bool AddRider(EntityUid rider, EntityUid victim, float slow)
    {
        if (rider == victim || TerminatingOrDeleted(victim) || !HasComp<MobStateComponent>(victim))
            return false;

        var held = EnsureComp<WGRemadeHeldComponent>(victim);
        if (held.Riders.Count == 0 && held.Pin == null)
            held.Tugs = 0;

        var fresh = !held.Riders.ContainsKey(rider);
        held.Riders[rider] = Math.Clamp(slow, 0f, 1f);
        _movement.RefreshMovementSpeedModifiers(victim);
        if (fresh)
            _popup.PopupEntity(Loc.GetString("wg-remade-hold-ridden", ("mob", rider)), victim, victim, PopupType.MediumCaution);

        return true;
    }

    public void RemoveRider(EntityUid rider, EntityUid victim)
    {
        if (TryComp<WGRemadeHeldComponent>(victim, out var held) && held.Riders.Remove(rider) && !TerminatingOrDeleted(victim))
            _movement.RefreshMovementSpeedModifiers(victim);
    }

    public bool IsRiding(EntityUid rider, EntityUid victim)
    {
        return TryComp<WGRemadeHeldComponent>(victim, out var held) && held.Riders.ContainsKey(rider);
    }

    /// <summary>Whether a Remade has them pinned or is riding them.</summary>
    public bool IsHeld(EntityUid victim)
    {
        return TryComp<WGRemadeHeldComponent>(victim, out var held) && (held.Pin != null || held.Riders.Count > 0);
    }

    /// <summary>Throws every rider off a victim.</summary>
    private void ShakeOff(Entity<WGRemadeHeldComponent> ent)
    {
        ent.Comp.Tugs = 0;
        _gone.Clear();
        _gone.AddRange(ent.Comp.Riders.Keys);
        ent.Comp.Riders.Clear();
        _movement.RefreshMovementSpeedModifiers(ent);
        foreach (var rider in _gone)
        {
            if (TerminatingOrDeleted(rider))
                continue;

            _popup.PopupEntity(Loc.GetString("wg-remade-hold-shaken", ("mob", rider), ("target", ent.Owner)), ent, PopupType.Medium);
            _throwing.TryThrow(rider, _random.NextAngle().ToVec() * 1.6f, 6f, pushbackRatio: 0f, recoil: false, animated: false, playSound: false, doSpin: false);
        }
    }

    /// <summary>Slows someone for a moment where a knockdown would have put them on the floor. The harshest slow in force wins.</summary>
    public void Stagger(EntityUid victim, float seconds, float slow)
    {
        if (seconds <= 0f
            || TerminatingOrDeleted(victim)
            || !HasComp<MobStateComponent>(victim)
            || HasComp<WGRemadeComponent>(victim)
            || HasComp<WGRemadeAbilitiesComponent>(victim))
        {
            return;
        }

        var now = _timing.CurTime;
        var held = EnsureComp<WGRemadeHeldComponent>(victim);
        slow = Math.Clamp(slow, 0.1f, 1f);
        var until = now + TimeSpan.FromSeconds(seconds);
        // The same stagger again only runs longer; it doesn't stack with itself.
        var index = held.Staggers.FindIndex(stagger => MathF.Abs(stagger.Slow - slow) < 0.001f);
        if (index < 0)
            held.Staggers.Add((slow, until));
        else if (until > held.Staggers[index].Until)
            held.Staggers[index] = (slow, until);

        RefreshStagger((victim, held), now);
    }

    /// <summary>Drops staggers that have run out, and refreshes the victim's speed when the harshest one changes.</summary>
    private void RefreshStagger(Entity<WGRemadeHeldComponent> ent, TimeSpan now)
    {
        ent.Comp.Staggers.RemoveAll(stagger => now >= stagger.Until);
        var harshest = Harshest(ent.Comp, now);
        if (MathF.Abs(harshest - ent.Comp.StaggerSlow) < 0.001f)
            return;

        ent.Comp.StaggerSlow = harshest;
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        _held.Clear();
        var query = EntityQueryEnumerator<WGRemadeHeldComponent>();
        while (query.MoveNext(out var uid, out var held))
        {
            _held.Add((uid, held));
        }

        foreach (var ent in _held)
        {
            if (TerminatingOrDeleted(ent) || ent.Comp.Deleted)
                continue;

            var held = ent.Comp;
            if (held.Pin is { } holder)
            {
                if (TerminatingOrDeleted(holder)
                    || _mobState.IsDead(holder)
                    || _mobState.IsDead(ent)
                    || CompOrNull<WGRemadeHoldingComponent>(holder)?.Victim != ent.Owner)
                {
                    Break(ent, WGHoldBreak.Lost);
                }
                else if (Apart(ent, holder) > PinRange)
                {
                    Break(ent, WGHoldBreak.Dragged);
                }
            }

            PruneRiders(ent);
            if (held.Staggers.Count > 0)
                RefreshStagger(ent, now);

            UpdateFeeding(ent, now);
            if (held.Pin == null
                && held.Riders.Count == 0
                && held.Staggers.Count == 0
                && now >= held.MercyUntil
                && now >= held.HelplessUntil
                && now >= held.NoDragUntil)
            {
                RemCompDeferred<WGRemadeHeldComponent>(ent);
            }
        }

        var holders = EntityQueryEnumerator<WGRemadeHoldingComponent>();
        while (holders.MoveNext(out var uid, out var holding))
        {
            if (holding.Victim == null && now >= holding.ReelUntil)
                RemCompDeferred<WGRemadeHoldingComponent>(uid);
        }

        UpdateLimbs(now);
    }

    private void PruneRiders(Entity<WGRemadeHeldComponent> ent)
    {
        if (ent.Comp.Riders.Count == 0)
            return;

        _gone.Clear();
        foreach (var rider in ent.Comp.Riders.Keys)
        {
            if (TerminatingOrDeleted(rider) || _mobState.IsDead(rider))
                _gone.Add(rider);
        }

        if (_gone.Count == 0)
            return;

        foreach (var rider in _gone)
        {
            ent.Comp.Riders.Remove(rider);
        }

        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private float Apart(EntityUid a, EntityUid b)
    {
        var first = _transform.GetMapCoordinates(a);
        var second = _transform.GetMapCoordinates(b);
        return first.MapId == second.MapId ? Vector2.Distance(first.Position, second.Position) : float.MaxValue;
    }
}
