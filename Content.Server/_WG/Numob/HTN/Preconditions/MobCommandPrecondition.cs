using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the current order, combat permission and arrival status.</summary>
[NumobRequires]
public sealed partial class MobCommandPrecondition : HTNPrecondition
{
    private MobCommandSystem _commands = default!;

    /// <summary>The kinds of command to match; empty matches any, and no command.</summary>
    [DataField]
    public List<MobCommandKind> Kinds = new();

    /// <summary>Set, matches only commands that do or don't let the mob fight on the way.</summary>
    [DataField]
    public bool? Fight;

    /// <summary>Set, matches only while the mob is or isn't where the command sends it.</summary>
    [DataField]
    public bool? AtGoal;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _commands = sysManager.GetEntitySystem<MobCommandSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return (Kinds.Count == 0 || Kinds.Contains(_commands.Kind(owner)))
            && (Fight is not { } fight || _commands.MayFight(owner) == fight)
            && (AtGoal is not { } at || _commands.AtGoal(owner) == at);
    }
}
