using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Abilities.Chitinid;
using Content.Server.Administration.Logs;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceChitinid;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceChitinid.TakeTheGlow;

/// <summary>
/// Take the glow: a Chitinid holds on to someone and draws radiation damage out of them into itself, point for point.
/// Its body then clears it the way it clears its own, and packs it into a stone (<see cref="ChitinidSystem"/>).
/// </summary>
public sealed partial class WGTakeGlowSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChitinidBodySystem _body = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WolfmedDamageableSystem _damageable = default!;
    [Dependency] private WolfmedShutdownSystem _shutdown = default!;

    /// <summary>A patient with less radiation than this isn't worth a hold. A Chitinid with less room than this still has some.</summary>
    private static readonly FixedPoint2 Least = 1;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Rsi(new ResPath("_DV/Objects/Specific/Species/chitinid.rsi"), "chitzite");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTakeGlowComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGTakeGlowComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGTakeGlowComponent, WGTakeGlowDoAfterEvent>(OnHeld);
    }

    /// <summary>Offered on every body, sick or not, so the menu gives nothing away.</summary>
    private void OnGetVerbs(Entity<WGTakeGlowComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<WoundHostComponent>(args.Target))
            return;

        var patient = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-chitinid-glow-verb"),
            Message = Loc.GetString("wg-chitinid-glow-verb-desc"),
            Icon = Icon,
            Act = () => TryStart(ent, patient),
        });
    }

    /// <summary>Takes hold of someone who is out cold, or asks someone who is awake. False, with the reason, if neither.</summary>
    public bool TryStart(Entity<WGTakeGlowComponent> ent, EntityUid patient)
    {
        if (!CanTake(ent, patient))
            return false;

        if (!IsAwake(patient))
            return Hold(ent, patient, null);

        var name = ("patient", (object) Identity.Entity(patient, EntityManager));
        if (!HasComp<ActorComponent>(patient))
        {
            _body.Tell(ent, Loc.GetString("wg-chitinid-glow-no-answer", name));
            return false;
        }

        if (!_ask.TryAsk(ent, patient, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _body.Tell(ent, Loc.GetString("wg-chitinid-glow-asked", name));
            return false;
        }

        _body.Tell(ent, Loc.GetString("wg-chitinid-glow-offer-self", name));
        _popup.PopupEntity(Loc.GetString("wg-chitinid-glow-offer-patient", ("user", Identity.Entity(ent, EntityManager))), ent, patient);
        return true;
    }

    private void OnAccepted(Entity<WGTakeGlowComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert)
            return;

        if (!TryComp<ActorComponent>(args.Asked, out var actor) || !CanTake(ent, args.Asked)
            || !Hold(ent, args.Asked, actor.PlayerSession.UserId))
            _popup.PopupEntity(Loc.GetString("wg-chitinid-glow-cannot", ("user", Identity.Entity(ent, EntityManager))), ent, args.Asked);
    }

    private bool Hold(Entity<WGTakeGlowComponent> ent, EntityUid patient, NetUserId? agreedBy)
    {
        if (HasComp<ActiveDoAfterComponent>(ent))
        {
            _body.Tell(ent, Loc.GetString("wg-chitinid-glow-busy"));
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.HoldTime, new WGTakeGlowDoAfterEvent(), ent, target: patient)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        ent.Comp.AgreedBy = agreedBy;
        var start = Loc.GetString("wg-chitinid-glow-start",
            ("user", Identity.Entity(ent, EntityManager)), ("patient", Identity.Entity(patient, EntityManager)));
        _body.Tell(ent, start);
        _body.Show(ent, start);
        return true;
    }

    private void OnHeld(Entity<WGTakeGlowComponent> ent, ref WGTakeGlowDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } patient)
            return;

        args.Handled = true;
        if (!CanTake(ent, patient))
            return;

        // Someone who came round during the hold, or a player who took the body over, hasn't agreed to it.
        if (IsAwake(patient)
            && (ent.Comp.AgreedBy is not { } agreed || CompOrNull<ActorComponent>(patient)?.PlayerSession.UserId != agreed))
        {
            _body.Tell(ent, Loc.GetString("wg-chitinid-glow-woke", ("patient", Identity.Entity(patient, EntityManager))));
            return;
        }

        var taken = Draw(ent, patient);
        if (taken <= FixedPoint2.Zero)
            return;

        _body.Tell(ent, Loc.GetString(Room(ent) <= FixedPoint2.Zero ? "wg-chitinid-glow-done-full" : "wg-chitinid-glow-done"));
        _popup.PopupEntity(Loc.GetString("wg-chitinid-glow-eased"), patient, patient);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(ent.Owner):user} drew {taken} radiation damage out of {ToPrettyString(patient):target}");
    }

    /// <summary>
    /// Moves radiation damage from a patient into the Chitinid, as much as one hold and its room allow. What the patient
    /// loses is what the Chitinid gains: anything that doesn't arrive goes back. Returns what was moved.
    /// </summary>
    public FixedPoint2 Draw(Entity<WGTakeGlowComponent> ent, EntityUid patient)
    {
        var amount = FixedPoint2.Min(FixedPoint2.Min(ent.Comp.Amount, Room(ent)), Load(patient));
        if (amount <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var lost = -Change(patient, -amount);
        if (lost <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var gained = Change(ent, lost);
        if (gained < lost)
            Change(patient, lost - gained);

        if (_timing.CurTime >= ent.Comp.WindowEnds)
        {
            ent.Comp.Taken = FixedPoint2.Zero;
            ent.Comp.WindowEnds = _timing.CurTime + ent.Comp.Window;
        }

        ent.Comp.Taken += gained;
        return gained;
    }

    /// <summary>
    /// What a Chitinid can still take in: the space left before it has to cough, less the radiation already in its body,
    /// and never past the cap on what it takes from others.
    /// </summary>
    public FixedPoint2 Room(Entity<WGTakeGlowComponent> ent)
    {
        if (!TryComp<ChitinidComponent>(ent, out var chitinid))
            return FixedPoint2.Zero;

        var space = chitinid.MaximumAbsorbed - chitinid.AmountAbsorbed - Load(ent);
        return FixedPoint2.Max(FixedPoint2.Zero, FixedPoint2.Min(space, WindowRoom(ent.Comp)));
    }

    private FixedPoint2 WindowRoom(WGTakeGlowComponent comp)
    {
        return _timing.CurTime >= comp.WindowEnds ? comp.Cap : comp.Cap - comp.Taken;
    }

    private FixedPoint2 Load(EntityUid uid)
    {
        return CompOrNull<SystemicDamageComponent>(uid)?.Damage.DamageDict.GetValueOrDefault(WolfmedRadiationSystem.Radiation) ?? FixedPoint2.Zero;
    }

    /// <summary>Changes a body's radiation damage, past its resistances, and returns the change it really made.</summary>
    private FixedPoint2 Change(EntityUid uid, FixedPoint2 delta)
    {
        var before = Load(uid);
        _damageable.ChangeDamage(uid, new DamageSpecifier { DamageDict = { [WolfmedRadiationSystem.Radiation] = delta } },
            ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        return Load(uid) - before;
    }

    private bool IsAwake(EntityUid uid)
    {
        return _blocker.CanConsciouslyPerformAction(uid);
    }

    /// <summary>Whether a hold on this patient could work now, telling the Chitinid why not.</summary>
    private bool CanTake(Entity<WGTakeGlowComponent> ent, EntityUid patient)
    {
        if (!_body.CanAct(ent))
            return false;

        if (Refusal(ent, patient) is not { } refusal)
            return true;

        _body.Tell(ent, Loc.GetString(refusal, ("patient", Identity.Entity(patient, EntityManager))));
        return false;
    }

    private string? Refusal(Entity<WGTakeGlowComponent> ent, EntityUid patient)
    {
        if (!HasComp<WoundHostComponent>(patient) || _shutdown.IsMechanical(patient))
            return "wg-chitinid-glow-machine";

        if (_mobState.IsDead(patient))
            return "wg-chitinid-glow-dead";

        if (!_interaction.InRangeUnobstructed(ent.Owner, patient))
            return "wg-chitinid-glow-far";

        if (!_hands.TryGetEmptyHand(ent, out _))
            return "wg-chitinid-glow-hands";

        if (WindowRoom(ent.Comp) <= FixedPoint2.Zero)
            return "wg-chitinid-glow-wait";

        if (Room(ent) <= FixedPoint2.Zero)
            return "wg-chitinid-glow-full";

        return Load(patient) < Least ? "wg-chitinid-glow-none" : null;
    }
}
