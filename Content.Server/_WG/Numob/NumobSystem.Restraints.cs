using Content.Server._WG.NpcCrew.Components;
using Content.Server.Chat.Systems;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly HTNCompoundTask Surrender = new() { Task = "WGNumobSurrenderCompound" };
    private static readonly HTNCompoundTask WaitForRelease = new() { Task = "WGNumobShortWaitCompound" };

    private void InitializeRestraints()
    {
        SubscribeLocalEvent<NumobComponent, CuffedStateChangeEvent>(OnCuffChange);
        SubscribeLocalEvent<NumobComponent, PullStartedMessage>(OnCaptivePull);
        SubscribeLocalEvent<NumobComponent, PullStoppedMessage>(OnCaptivePull);
    }

    /// <summary>Switch between waiting and taking cover as the captor grabs or releases the mob.</summary>
    private void OnCaptivePull(EntityUid uid, NumobComponent ai, PullMessage args)
    {
        if (ai.Live && args.PulledUid == uid && IsRestrained(uid))
            _jobs.DropPlan(uid);
    }

    /// <summary>Cancel both the running task and any replacement being planned with the old hand state.</summary>
    private void OnCuffChange(Entity<NumobComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (ent.Comp.Live)
            _jobs.DropPlan(ent);
    }

    /// <summary>Fully bound hands, including bodies whose cuffs bind more than two hands.</summary>
    public bool IsRestrained(EntityUid uid)
    {
        return TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract && cuffs.CuffedHandCount > 0;
    }

    /// <summary>Let a captive take cover or wait without replacing its assigned family or duty tree.</summary>
    public HTNCompoundTask PlanRoot(HTNComponent htn)
    {
        if (!htn.Blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var uid, EntityManager)
            || !IsRestrained(uid) || !TryComp<NumobComponent>(uid, out var ai) || !ai.Live)
            return htn.RootTask;

        return CompOrNull<PullableComponent>(uid)?.BeingPulled == true ? WaitForRelease : Surrender;
    }

    /// <summary>Only a conscious NPC Reaver being dragged by a player protests aloud.</summary>
    private void Protest(EntityUid uid, NumobComponent ai, TimeSpan now)
    {
        if (!ai.Live || now < ai.NextProtest || CompOrNull<PullableComponent>(uid)?.Puller is not { } puller
            || !HasComp<ActorComponent>(puller) || HasComp<ActorComponent>(uid)
            || IsDowned(uid))
            return;

        // Encounter and camp Reavers use the pirate profile under PirateNF instead of the campaign faction.
        if (CompOrNull<WGCrewComponent>(uid)?.Profile?.Id != "WGCrewProfilePirate"
            && !_faction.IsMember(uid, "WGAshfallReavers"))
            return;

        ai.NextProtest = now + TimeSpan.FromSeconds(_random.Next(25, 46));
        var line = Loc.GetString($"wg-numob-reaver-captive-{_random.Next(1, 5)}");
        _chat.TrySendInGameICMessage(uid, line, InGameICChatType.Speak, hideChat: false, checkRadioPrefix: false);
    }
}
