using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Wait in place for a random duration.</summary>
[NumobRequires]
public sealed partial class MobWaitOperator : MobOperator
{
    private const string UntilKey = "MobWaitUntil";

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Optional roleplay emote sent once when the wait starts.</summary>
    [DataField]
    public LocId? Emote;

    /// <summary>End a cover wait when the hostile comes back into a clear line of sight.</summary>
    [DataField]
    public bool BreakOnClearShot;

    /// <summary>Shortest wait.</summary>
    [DataField]
    public TimeSpan Min = TimeSpan.FromSeconds(1);

    /// <summary>Longest wait. A value below <see cref="Min"/> counts as Min.</summary>
    [DataField]
    public TimeSpan Max;

    /// <summary>Blackboard key whose seconds replace <see cref="Min"/> when it is set.</summary>
    [DataField, NumobKey(false)]
    public string? MinKey;

    /// <summary>Blackboard key whose seconds replace <see cref="Max"/> when it is set.</summary>
    [DataField, NumobKey(false)]
    public string? MaxKey;

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Emote is { } emote && _entManager.System<MobBarkSystem>().PlayerNear(owner))
            _entManager.System<ChatSystem>().TrySendInGameICMessage(owner, Loc.GetString(emote), InGameICChatType.Emote,
                ChatTransmitRange.Normal, hideLog: true);

        var min = Seconds(blackboard, MinKey, Min);
        var seconds = _random.NextFloat(min, MathF.Max(min, Seconds(blackboard, MaxKey, Max)));
        blackboard.SetValue(UntilKey, _timing.CurTime + TimeSpan.FromSeconds(seconds));
    }

    private float Seconds(NPCBlackboard blackboard, string? key, TimeSpan fallback)
    {
        return key != null && blackboard.TryGetValue<float>(key, out var seconds, _entManager)
            ? seconds
            : (float) fallback.TotalSeconds;
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        if (BreakOnClearShot)
        {
            var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
            var combat = _entManager.System<MobCombatSystem>();
            if (_entManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
                && senses is { HostileVisible: true, Hostile: { } target }
                && combat.HasClearShot(owner, target)
                && combat.HasGun(owner)
                && !combat.HasEmptyGun(owner))
            {
                _entManager.System<MobCoverSystem>().OpenFireWindow(owner);
                return HTNOperatorStatus.Finished;
            }
        }

        return blackboard.TryGetValue<TimeSpan>(UntilKey, out var until, _entManager) && _timing.CurTime < until
            ? HTNOperatorStatus.Continuing
            : HTNOperatorStatus.Finished;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<TimeSpan>(UntilKey);
    }
}
