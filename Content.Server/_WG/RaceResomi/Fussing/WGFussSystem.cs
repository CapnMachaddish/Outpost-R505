using System.Linq;
using Content.Server._WG.Liquids;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Forensics;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceResomi.Fussing;
using Content.Shared._WG.RaceResomi.ShoulderSeat;
using Content.Shared._WG.Traits;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceResomi.Fussing;

/// <summary>
/// Fussing over someone: their clothes are brushed off and one small splinter comes out. Nobody is asked, as a step away
/// ends it. It takes no evidence away and leaves the Resomi's own DNA. Whoever was fussed over is of the flock until the
/// round ends, player to player.
/// </summary>
public sealed partial class WGFussSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCoatingSystem _coating = default!;
    [Dependency] private WGShoulderPerchRulesSystem _seats = default!;
    [Dependency] private WolfmedEmbeddedRemovalSystem _removal = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/wand-magic-sparkles.svg.192dpi.png"));

    /// <summary>Who has been fussed over by whom this round.</summary>
    private readonly HashSet<(NetUserId Bird, NetUserId Friend)> _flock = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFusserComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGFusserComponent, DoAfterAttemptEvent<WGFussDoAfterEvent>>(OnFussing);
        SubscribeLocalEvent<WGFusserComponent, WGFussDoAfterEvent>(OnFussed);
        SubscribeLocalEvent<WGTidyComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _flock.Clear());
    }

    private void OnGetVerbs(Entity<WGFusserComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<HumanoidAppearanceComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, target),
            Text = Loc.GetString("wg-resomi-fuss-verb"),
            Message = Loc.GetString("wg-resomi-fuss-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Starts to fuss over someone, or tells the Resomi why not.</summary>
    public bool TryStart(Entity<WGFusserComponent> ent, EntityUid target)
    {
        if (!CanFuss(ent, target))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGFussDoAfterEvent(), ent, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                MultiplyDelay = false,
                DuplicateCondition = DuplicateConditions.SameEvent,
                AttemptFrequency = AttemptFrequency.EveryTick,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-resomi-fuss-start", ("target", Identity.Entity(target, EntityManager))), target, ent);
        _popup.PopupEntity(Loc.GetString("wg-resomi-fuss-start-target", ("bird", Identity.Entity(ent, EntityManager))), ent, target, PopupType.Medium);
        return true;
    }

    /// <summary>Checked at the start and again at the end.</summary>
    private bool CanFuss(Entity<WGFusserComponent> ent, EntityUid target)
    {
        if (target == ent.Owner || TerminatingOrDeleted(target) || !HasComp<HumanoidAppearanceComponent>(target)
            || !_blocker.CanInteract(ent, target))
            return false;

        var name = Identity.Entity(target, EntityManager);
        if (TryComp<WGTouchComponent>(target, out var touch) && touch.Averse)
        {
            _popup.PopupEntity(Loc.GetString(touch.UserMessage, ("target", name)), target, ent);
            _popup.PopupEntity(Loc.GetString(touch.OthersMessage, ("target", name), ("user", Identity.Entity(ent, EntityManager))), target,
                Filter.PvsExcept(ent), true);
            return false;
        }

        string? refusal = null;
        if (_standing.IsDown(ent) || _seats.IsPerched(ent, out _))
            refusal = "wg-resomi-fuss-stand";
        else if (!_mobState.IsAlive(target) || HasComp<SleepingComponent>(target))
            refusal = "wg-resomi-fuss-out";
        else if (!CanStepAway(target))
            refusal = "wg-resomi-fuss-helpless";
        else if (ent.Comp.Recent.TryGetValue(target, out var until) && _timing.CurTime < until)
            refusal = "wg-resomi-fuss-again";

        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal, ("target", name)), target, ent);
        return false;
    }

    /// <summary>
    /// Whether someone could walk off if they wanted to. Sitting or lying down by choice is fine, as long as they are free to
    /// get up.
    /// </summary>
    public bool CanStepAway(EntityUid target)
    {
        if (HasComp<StunnedComponent>(target) || HasComp<KnockedDownComponent>(target) || HasComp<WolfmedDownedComponent>(target))
            return false;

        if (!_buckle.IsBuckled(target))
            return _blocker.CanMove(target);

        // A seat stops them from walking until they get up, which takes free hands and a seat that lets go.
        return (!TryComp<CuffableComponent>(target, out var cuffs) || cuffs.CanStillInteract)
               && _blocker.CanInteract(target, null) && _buckle.CanUnbuckle(target, target, false);
    }

    /// <summary>Ends it at once when the other can't step away any more.</summary>
    private void OnFussing(Entity<WGFusserComponent> ent, ref DoAfterAttemptEvent<WGFussDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } target || !CanStepAway(target))
            args.Cancel();
    }

    private void OnFussed(Entity<WGFusserComponent> ent, ref WGFussDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || !CanFuss(ent, target))
            return;

        args.Handled = true;
        Fuss(ent, target);
    }

    /// <summary>What a finished fuss does.</summary>
    public void Fuss(Entity<WGFusserComponent> ent, EntityUid target)
    {
        var now = _timing.CurTime;
        foreach (var (other, until) in ent.Comp.Recent.ToArray())
        {
            if (now >= until)
                ent.Comp.Recent.Remove(other);
        }

        ent.Comp.Recent[target] = now + ent.Comp.Wait;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} fussed over {ToPrettyString(target):target}");

        var brushed = new List<EntityUid>();
        _coating.BrushOff(target, brushed);
        LeaveDna(ent, target);
        foreach (var item in brushed)
        {
            if (item != target)
                LeaveDna(ent, item);
        }

        var picked = PickSplinter(ent, target);
        EnsureComp<WGTidyComponent>(target).Until = now + ent.Comp.TidyTime;
        if (TryComp<ActorComponent>(ent, out var bird) && TryComp<ActorComponent>(target, out var friend))
            _flock.Add((bird.PlayerSession.UserId, friend.PlayerSession.UserId));

        Tell(ent, Loc.GetString("wg-resomi-fuss-done", ("target", Identity.Entity(target, EntityManager)), ("splinter", picked)));
        Tell(target, Loc.GetString("wg-resomi-fuss-done-target", ("bird", Identity.Entity(ent, EntityManager)), ("splinter", picked)));
    }

    /// <summary>Whether one player's Resomi has fussed over the other this round.</summary>
    public bool IsFlock(EntityUid bird, EntityUid friend)
    {
        return TryComp<ActorComponent>(bird, out var one) && TryComp<ActorComponent>(friend, out var other)
               && _flock.Contains((one.PlayerSession.UserId, other.PlayerSession.UserId));
    }

    /// <summary>Adds the Resomi's DNA, and leaves alone whether the DNA there can be cleaned off.</summary>
    private void LeaveDna(EntityUid bird, EntityUid on)
    {
        _forensics.TransferDna(on, bird, CompOrNull<ForensicsComponent>(on)?.CanDnaBeCleaned ?? true);
    }

    /// <summary>Takes one splinter out of a shallow wound. It hurts, and leaves neither a cut nor dirt behind.</summary>
    private bool PickSplinter(Entity<WGFusserComponent> ent, EntityUid target)
    {
        if (!TryComp<WoundHostComponent>(target, out var host) || FindSplinter(ent.Comp, target) is not { } found)
            return false;

        if (_removal.TryRemoveOne((target, host), found.Wound, ent, clean: true) == null)
            return false;

        _pain.ChangePain(found.Part, FixedPoint2.New(ent.Comp.SplinterPain));
        return true;
    }

    private (EntityUid Part, EntityUid Wound)? FindSplinter(WGFusserComponent comp, EntityUid target)
    {
        foreach (var (part, _) in _body.GetBodyChildren(target))
        {
            foreach (var wound in _wounds.GetWounds(part))
            {
                if (TryComp<WolfmedEmbeddedObjectComponent>(wound, out var lodged) && lodged.Count > 0
                    && lodged.Item == comp.Splinter && wound.Comp.Severity < comp.DeepWound)
                    return (part, wound.Owner);
            }
        }

        return null;
    }

    private void Tell(EntityUid uid, string message)
    {
        _popup.PopupEntity(message, uid, uid, PopupType.Medium);
        if (TryComp<ActorComponent>(uid, out var actor))
        {
            _chat.ChatMessageToOne(ChatChannel.Emotes, message, FormattedMessage.EscapeText(message), EntityUid.Invalid, false,
                actor.PlayerSession.Channel);
        }
    }

    private void OnExamined(Entity<WGTidyComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _timing.CurTime < ent.Comp.Until && !_coating.IsStained(ent))
            args.PushMarkup(Loc.GetString("wg-resomi-fuss-tidy", ("target", Identity.Entity(ent, EntityManager))));
    }
}
