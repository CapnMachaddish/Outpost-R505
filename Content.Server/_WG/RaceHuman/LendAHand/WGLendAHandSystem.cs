using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.PlayerAsk;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceHuman.LendAHand;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceHuman.LendAHand;

/// <summary>Offers a hand to someone at work, and keeps the two together until one job is done.</summary>
public sealed partial class WGLendAHandSystem : SharedWGLendAHandSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How much longer than the job the helper is held, so the job's own end lets them go.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(1);

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/people-group.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLendAHandComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGLendAHandComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGHelpingComponent, WGLendAHandDoAfterEvent>(OnHoldEnded);
        SubscribeLocalEvent<WGHelpingComponent, ComponentShutdown>(OnHelpingShutdown);
        SubscribeLocalEvent<WGHelpingComponent, WolfmedBodyHitEvent>(OnHelperHit);
        // Ahead of the item being knocked out, which the hold would stop.
        SubscribeLocalEvent<WGHelpingComponent, DisarmedEvent>(OnHelperDisarmed, before: new[] { typeof(HandsSystem) });
    }

    private void OnGetVerbs(Entity<WGLendAHandComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<ActorComponent>(args.Target)
            || HasComp<WGHelpingComponent>(ent))
            return;

        var worker = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-lend-a-hand-verb"),
            Message = Loc.GetString("wg-lend-a-hand-verb-desc"),
            Icon = Icon,
            Act = () => TryOffer(ent, worker),
        });
    }

    /// <summary>Asks someone whether they want help with their next job.</summary>
    public bool TryOffer(Entity<WGLendAHandComponent> helper, EntityUid worker)
    {
        if (!CanStart(helper, worker, out var reason))
        {
            _popup.PopupEntity(reason, helper, helper);
            return false;
        }

        if (!_ask.TryAsk(helper, worker, helper.Comp.Alert, helper.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-asked", ("worker", Identity.Entity(worker, EntityManager))), helper, helper);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-offer-self", ("worker", Identity.Entity(worker, EntityManager))), helper, helper);
        _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-offer-worker", ("helper", Identity.Entity(helper, EntityManager))), helper, worker);
        return true;
    }

    private void OnAccepted(Entity<WGLendAHandComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.Alert)
            return;

        if (!CanStart(ent, args.Asked, out var reason) || !Hold(ent, args.Asked))
        {
            if (reason != null)
                _popup.PopupEntity(reason, ent, ent);

            _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-cannot", ("helper", Identity.Entity(ent, EntityManager))), ent, args.Asked);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-start-self", ("worker", Identity.Entity(args.Asked, EntityManager))), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-start-worker", ("helper", Identity.Entity(ent, EntityManager))), ent, args.Asked);
    }

    private bool CanStart(Entity<WGLendAHandComponent> helper, EntityUid worker, [NotNullWhen(false)] out string? reason)
    {
        reason = null;
        if (HasComp<ActiveDoAfterComponent>(helper) || HasComp<WGHelpingComponent>(helper))
            reason = Loc.GetString("wg-lend-a-hand-busy");
        else if (HasComp<WGHelpedComponent>(worker) || HasComp<WGHelpingComponent>(worker))
            reason = Loc.GetString("wg-lend-a-hand-taken", ("worker", Identity.Entity(worker, EntityManager)));
        else if (!Interaction.InRangeUnobstructed(helper.Owner, worker, helper.Comp.Range))
            reason = Loc.GetString("wg-lend-a-hand-far", ("worker", Identity.Entity(worker, EntityManager)));
        else if (!CanHold(helper, worker))
            reason = Loc.GetString("wg-lend-a-hand-no-hand");

        return reason == null;
    }

    private bool Hold(Entity<WGLendAHandComponent> helper, EntityUid worker)
    {
        var sameRace = TryComp<HumanoidAppearanceComponent>(helper, out var own)
                       && TryComp<HumanoidAppearanceComponent>(worker, out var other)
                       && own.Species == other.Species;

        var helping = EnsureComp<WGHelpingComponent>(helper);
        helping.Worker = worker;
        helping.Range = helper.Comp.Range;
        helping.At = Transform(helper).Coordinates;
        helping.End = WGHelpEnd.Moved;
        Dirty(helper, helping);

        var args = new DoAfterArgs(EntityManager, helper, helper.Comp.WaitTime, new WGLendAHandDoAfterEvent(), helper)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            BreakOnHandChange = false,
            BreakOnDropItem = false,
            AttemptFrequency = AttemptFrequency.EveryTick,
            RequireCanInteract = false, // helping blocks it; the attempt event checks the rest
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args, out var id))
        {
            RemComp<WGHelpingComponent>(helper);
            return false;
        }

        helping.Holding = id.Value.Index;

        var helped = EnsureComp<WGHelpedComponent>(worker);
        helped.Helper = helper;
        helped.Multiplier = sameRace ? helper.Comp.SameRaceMultiplier : helper.Comp.OtherRaceMultiplier;
        helped.Floor = helper.Comp.Floor;
        Dirty(worker, helped);
        return true;
    }

    protected override void OnHelpStarted(Entity<WGHelpedComponent> worker, TimeSpan delay)
    {
        SetHoldLeft(worker.Comp.Helper, delay + Slack);
    }

    protected override void OnHelpInterrupted(Entity<WGHelpedComponent> worker)
    {
        if (TryComp<WGLendAHandComponent>(worker.Comp.Helper, out var lend))
            SetHoldLeft(worker.Comp.Helper, lend.WaitTime);
    }

    protected override void OnHelpFinished(Entity<WGHelpedComponent> worker)
    {
        var helper = worker.Comp.Helper;
        // With the component gone the bar just runs out, so the helper sees it finish.
        SetHoldLeft(helper, TimeSpan.Zero);
        RemComp<WGHelpedComponent>(worker);
        RemComp<WGHelpingComponent>(helper);

        if (!TerminatingOrDeleted(helper))
            _popup.PopupEntity(Loc.GetString("wg-lend-a-hand-done"), helper, helper);
    }

    private void OnHoldEnded(Entity<WGHelpingComponent> ent, ref WGLendAHandDoAfterEvent args)
    {
        StopHelping(ent, args.Cancelled ? ent.Comp.End : WGHelpEnd.NoJob);
    }

    private void OnHelperHit(Entity<WGHelpingComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (args.Damage >= 1)
            StopHelping(ent, WGHelpEnd.Hurt);
    }

    private void OnHelperDisarmed(Entity<WGHelpingComponent> ent, ref DisarmedEvent args)
    {
        StopHelping(ent, WGHelpEnd.Disarmed);
    }

    /// <summary>Ends the help before the job is done and tells both why.</summary>
    private void StopHelping(Entity<WGHelpingComponent> ent, WGHelpEnd end)
    {
        var worker = ent.Comp.Worker;
        var holding = ent.Comp.Holding;
        var reason = end.ToString().ToLowerInvariant();
        if (!TerminatingOrDeleted(worker))
        {
            _popup.PopupEntity(Loc.GetString($"wg-lend-a-hand-worker-{reason}", ("helper", Identity.Entity(ent, EntityManager))), worker, worker);
            _popup.PopupEntity(Loc.GetString($"wg-lend-a-hand-self-{reason}", ("worker", Identity.Entity(worker, EntityManager))), ent, ent);
        }

        // The component goes first, so the cancelled hold doesn't come back here.
        RemComp<WGHelpingComponent>(ent);
        if (_doAfter.IsRunning(ent, holding))
            _doAfter.Cancel(ent, holding);
    }

    /// <summary>However the helper stopped, including being deleted, the worker is on their own again.</summary>
    private void OnHelpingShutdown(Entity<WGHelpingComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<WGHelpedComponent>(ent.Comp.Worker, out var helped) && helped.Helper == ent.Owner)
            LetGo((ent.Comp.Worker, helped));
    }

    /// <summary>Takes the help away. What is left of a running job goes on at the worker's own speed.</summary>
    private void LetGo(Entity<WGHelpedComponent> worker)
    {
        if (worker.Comp.Job is { } index && TryComp<DoAfterComponent>(worker, out var doAfters)
            && doAfters.DoAfters.TryGetValue(index, out var running) && !running.Cancelled && !running.Completed)
        {
            var job = running.Args;
            var elapsed = _timing.CurTime - running.StartTime;
            if (elapsed < job.Delay)
                job.Delay = elapsed + (job.Delay - elapsed) / worker.Comp.Applied;

            Dirty(worker, doAfters);
        }

        RemComp<WGHelpedComponent>(worker);
    }

    private void SetHoldLeft(EntityUid helper, TimeSpan left)
    {
        if (!TryComp<WGHelpingComponent>(helper, out var helping) || !TryComp<DoAfterComponent>(helper, out var doAfters)
            || !doAfters.DoAfters.TryGetValue(helping.Holding, out var hold))
            return;

        var args = hold.Args;
        args.Delay = _timing.CurTime - hold.StartTime + left;
        Dirty(helper, doAfters);
    }
}
