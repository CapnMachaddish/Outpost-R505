using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.DoAfter;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Stacks;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A Moyo's deep-blue: refilled at its flat rate while the body lives, by a deep-blue pack pressed to it, by deep-blue
/// hung on an IV drip, or by deep-blue its chem stream metabolises (WGMoyoDeepBlueRefill), and by nothing else. The
/// pack and the drip reach a dead body too. Every road in goes through <see cref="Refill"/>, which heals the Bloodloss
/// the missing deep-blue stood for, a unit for a unit.
/// </summary>
public sealed partial class WGMoyoDeepBlueSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private WolfmedDamageableSystem _damageable = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>The damage the bloodstream charges for missing blood, healed here as the deep-blue comes back.</summary>
    private const string Bloodloss = "Bloodloss";

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        // After the bloodstream's own rejuvenation, whose refill this component turns away.
        SubscribeLocalEvent<WGMoyoDeepBlueComponent, RejuvenateEvent>(OnRejuvenate, after: new[] { typeof(BloodstreamSystem) });
        SubscribeLocalEvent<WGMoyoDeepBluePackComponent, UseInHandEvent>(OnPackUseInHand);
        SubscribeLocalEvent<WGMoyoDeepBluePackComponent, AfterInteractEvent>(OnPackAfterInteract);
        SubscribeLocalEvent<WGMoyoDeepBluePackComponent, WGMoyoDeepBluePackDoAfterEvent>(OnPackDoAfter);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;
        var query = EntityQueryEnumerator<WGMoyoDeepBlueComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var deepBlue, out var blood))
        {
            if (!_mobState.IsDead(uid))
                Refill(uid, deepBlue.RefillPerSecond * seconds, blood);
        }
    }

    private void OnRejuvenate(Entity<WGMoyoDeepBlueComponent> ent, ref RejuvenateEvent args)
    {
        // More than any bloodstream holds; Refill stops at full.
        Refill(ent, 100000f);
    }

    /// <summary>
    /// Adds this much of the body's own blood reagent to its bloodstream, up to full, and heals as much of the
    /// Bloodloss the gap stood for. Returns what went in.
    /// </summary>
    public float Refill(EntityUid uid, float amount, BloodstreamComponent? blood = null)
    {
        if (amount <= 0f || !Resolve(uid, ref blood, false) ||
            !_solutions.ResolveSolution(uid, blood.BloodSolutionName, ref blood.BloodSolution, out var solution))
            return 0f;

        var added = FixedPoint2.Min(solution.AvailableVolume, FixedPoint2.New(amount));
        if (added <= 0)
            return 0f;

        _solutions.TryAddReagent(blood.BloodSolution.Value, blood.BloodReagent, added, null, _bloodstream.GetEntityBloodData(uid));

        // The bloodstream only heals its Bloodloss above its own threshold; a body that fills from inside heals it as it fills.
        if (TryComp(uid, out DamageableComponent? damageable) && damageable.Damage.DamageDict.GetValueOrDefault(Bloodloss) > 0)
        {
            _damageable.ChangeDamage((uid, damageable), new DamageSpecifier { DamageDict = { [Bloodloss] = -added } },
                ignoreResistances: true, interruptsDoAfters: false);
        }

        return added.Float();
    }

    /// <summary>Deep-blue from an IV drip into a Moyo, alive or dead. False for any other body and for a full one.</summary>
    public bool TryGive(EntityUid uid, FixedPoint2 amount) =>
        HasComp<WGMoyoDeepBlueComponent>(uid) && Refill(uid, amount.Float()) > 0f;

    private void OnPackUseInHand(Entity<WGMoyoDeepBluePackComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryStartTransfusion(ent, args.User, args.User);
    }

    private void OnPackAfterInteract(Entity<WGMoyoDeepBluePackComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        args.Handled = TryStartTransfusion(ent, args.User, target);
    }

    private void OnPackDoAfter(Entity<WGMoyoDeepBluePackComponent> ent, ref WGMoyoDeepBluePackDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        Transfuse(ent, target, args.User);
    }

    /// <summary>Whether the pack has anything for this body: a Moyo with room for deep-blue. Says why not when asked.</summary>
    public bool CanTransfuse(EntityUid target, EntityUid? user, bool popup)
    {
        if (!HasComp<WGMoyoDeepBlueComponent>(target) || !TryComp(target, out BloodstreamComponent? blood))
        {
            if (popup && user is { } asker)
                _popup.PopupEntity(Loc.GetString("wg-moyo-deep-blue-pack-wrong-body"), target, asker);
            return false;
        }

        if (_solutions.ResolveSolution(target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution) &&
            solution.AvailableVolume <= 0)
        {
            if (popup && user is { } asker)
            {
                _popup.PopupEntity(asker == target
                    ? Loc.GetString("wg-moyo-deep-blue-pack-full-self")
                    : Loc.GetString("wg-moyo-deep-blue-pack-full", ("target", Identity.Entity(target, EntityManager))), target, asker);
            }

            return false;
        }

        return true;
    }

    /// <summary>Starts the pack going in. False for a target that is not a body at all, so the click can mean something else.</summary>
    private bool TryStartTransfusion(Entity<WGMoyoDeepBluePackComponent> pack, EntityUid user, EntityUid target)
    {
        if (!HasComp<MobStateComponent>(target))
            return false;

        if (!CanTransfuse(target, user, popup: true))
            return true;

        _audio.PlayPvs(pack.Comp.BeginSound, target);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, pack.Comp.Delay, new WGMoyoDeepBluePackDoAfterEvent(), pack, target, pack)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            BreakOnHandChange = true,
            NeedHand = true,
        });
        return true;
    }

    /// <summary>The pack's deep-blue into the body, the Bloodloss it stood for healed with it, and one pack spent. Returns what went in.</summary>
    public float Transfuse(Entity<WGMoyoDeepBluePackComponent> pack, EntityUid target, EntityUid? user = null)
    {
        if (!CanTransfuse(target, user, popup: true))
            return 0f;

        var added = Refill(target, pack.Comp.Amount);
        _audio.PlayPvs(pack.Comp.EndSound, target);
        if (user is { } by)
        {
            var units = MathF.Round(added);
            if (by == target)
                _popup.PopupEntity(Loc.GetString("wg-moyo-deep-blue-pack-done-self", ("units", units)), target, by);
            else
            {
                _popup.PopupEntity(Loc.GetString("wg-moyo-deep-blue-pack-done", ("units", units), ("target", Identity.Entity(target, EntityManager))), target, by);
                _popup.PopupEntity(Loc.GetString("wg-moyo-deep-blue-pack-done-target", ("user", Identity.Entity(by, EntityManager))), target, target);
            }

            _adminLogger.Add(LogType.Healed, $"{ToPrettyString(by):user} transfused {units} u of deep-blue into {ToPrettyString(target):target}");
        }

        if (TryComp(pack, out StackComponent? stack))
            _stacks.Use(pack, 1, stack);
        else
            QueueDel(pack);

        return added;
    }
}
