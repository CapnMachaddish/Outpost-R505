using System.Linq;
using Content.Server.Actions;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AiCoreCell;

/// <summary>The bolts an AI holds its core to the floor with. They stop tools, and nothing else.</summary>
public sealed partial class WGAiCoreCellSystem
{
    private static readonly EntProtoId BoltsAction = "WGActionAiCoreBolts";

    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMindSystem _minds = default!;

    private void InitializeBolts()
    {
        SubscribeLocalEvent<WGAiCoreCellComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGAiCoreBoltsUserComponent, WGAiCoreBoltsActionEvent>(OnBoltsAction);
        SubscribeLocalEvent<WGAiCoreBoltsUserComponent, ComponentShutdown>(OnBoltsUserShutdown);
        SubscribeLocalEvent<AiRemoteControllerComponent, PlayerAttachedEvent>(OnCyborgEntered);
        SubscribeLocalEvent<AiRemoteControllerComponent, PlayerDetachedEvent>(OnCyborgLeft);
    }

    private void StartBolts(Entity<WGAiCoreCellComponent> ent)
    {
        if (!Transform(ent).Anchored)
            ent.Comp.Bolts = false;

        if (AiOf(ent) is { } ai)
            GiveBolts(ai, ent);
    }

    /// <summary>
    /// Whether a core's bolts are on and somebody is its AI, in the core or out in a cyborg, connected or not. An empty core, or one
    /// whose player left for good, holds on to nothing.
    /// </summary>
    public bool BoltsHold(Entity<WGAiCoreCellComponent> core)
    {
        return core.Comp.Bolts && Transform(core).Anchored && AiOf(core) is { } ai && _minds.TryGetMind(_stationAi.WGBodyOf(ai), out _, out _);
    }

    /// <summary>Switches a core's bolts for its AI, or says why it can't.</summary>
    public bool TrySetBolts(Entity<WGAiCoreCellComponent> core, bool on, out LocId answer)
    {
        if (AiOf(core) is not { } ai || HasComp<WGAiAsleepComponent>(ai))
        {
            answer = "wg-ai-core-bolts-no-power";
            return false;
        }

        if (on && !Transform(core).Anchored)
        {
            answer = "wg-ai-core-bolts-loose";
            return false;
        }

        answer = on ? "wg-ai-core-bolts-on" : "wg-ai-core-bolts-off";
        if (core.Comp.Bolts == on)
            return true;

        SetBolts(core, on);
        _audio.PlayPvs(on ? core.Comp.BoltsOnSound : core.Comp.BoltsOffSound, core);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ai):actor} switched the floor bolts of {ToPrettyString(core):core} {(on ? "on" : "off")}");
        return true;
    }

    private void SetBolts(Entity<WGAiCoreCellComponent> core, bool on)
    {
        core.Comp.Bolts = on;
        if (on)
            StopWrenches(core);

        if (AiOf(core) is not { } ai)
            return;

        ShowBolts(ai, on);
        if (_stationAi.WGBodyOf(ai) is var body && body != ai)
            ShowBolts(body, on);
    }

    private void ShowBolts(EntityUid body, bool on)
    {
        if (TryComp<WGAiCoreBoltsUserComponent>(body, out var user))
            _actions.SetToggled(user.Action, on);
    }

    /// <summary>Stops everybody who is unwrenching the core.</summary>
    private void StopWrenches(Entity<WGAiCoreCellComponent> core)
    {
        foreach (var (user, tool) in core.Comp.Wrenches.ToArray())
        {
            if (!TryComp<DoAfterComponent>(user, out var busy))
                continue;

            foreach (var work in busy.DoAfters.Values.ToArray())
            {
                if (work.Cancelled || work.Completed || work.Args.Target != core.Owner || work.Args.Used != tool)
                    continue;

                _doAfter.Cancel(work.Id, busy);
                _popup.PopupEntity(Loc.GetString("wg-ai-core-bolts-hold"), core, user, PopupType.MediumCaution);
            }
        }

        core.Comp.Wrenches.Clear();
    }

    private void GiveBolts(EntityUid body, WGAiCoreCellComponent core)
    {
        var user = EnsureComp<WGAiCoreBoltsUserComponent>(body);
        if (TerminatingOrDeleted(user.Action))
        {
            user.Action = null;
            _actions.AddAction(body, ref user.Action, BoltsAction);
        }

        _actions.SetToggled(user.Action, core.Bolts);
    }

    private void OnBoltsUserShutdown(Entity<WGAiCoreBoltsUserComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && !TerminatingOrDeleted(ent.Comp.Action))
            _actions.RemoveAction(ent, ent.Comp.Action);
    }

    private void OnBoltsAction(Entity<WGAiCoreBoltsUserComponent> ent, ref WGAiCoreBoltsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (CoreOf(ent) is not { } core)
        {
            // Its core was destroyed and left it a plain cyborg.
            RemCompDeferred(ent, ent.Comp);
            return;
        }

        var done = TrySetBolts(core, !core.Comp.Bolts, out var answer);
        _popup.PopupCursor(Loc.GetString(answer), ent, done ? PopupType.Medium : PopupType.MediumCaution);
    }

    /// <summary>The core of the AI behind a body.</summary>
    private Entity<WGAiCoreCellComponent>? CoreOf(EntityUid body)
    {
        return _stationAi.WGAiIn(body) is { } ai && !TerminatingOrDeleted(ai) && _stationAi.WGTryGetCore(ai, out var core)
            && TryComp<WGAiCoreCellComponent>(core, out var comp)
                ? new Entity<WGAiCoreCellComponent>(core.Owner, comp)
                : null;
    }

    /// <summary>The bolts go along with an AI into its cyborg.</summary>
    private void OnCyborgEntered(Entity<AiRemoteControllerComponent> ent, ref PlayerAttachedEvent args)
    {
        if (CoreOf(ent) is { } core)
            GiveBolts(ent, core);
    }

    private void OnCyborgLeft(Entity<AiRemoteControllerComponent> ent, ref PlayerDetachedEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<WGAiCoreBoltsUserComponent>(ent);
    }

    private void OnExamined(Entity<WGAiCoreCellComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(BoltsHold(ent) ? "wg-ai-core-examine-bolts-on" : "wg-ai-core-examine-bolts-off"));
    }
}
