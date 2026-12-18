using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>What a mob gives up when the point pick before it found no way.</summary>
public enum MobGiveUp : byte
{
    /// <summary>The wary flight: the mob is cornered (<see cref="MobWarySystem.NoRetreat"/>).</summary>
    Retreat,

    /// <summary>The walk home to go dormant: it sleeps where it stands (<see cref="MobDormantSystem.NoPath"/>).</summary>
    Return,

    /// <summary>The lurk: it commits (<see cref="MobLurkSystem.NoPath"/>).</summary>
    Lurk,

    /// <summary>The shadowing: it attacks (<see cref="MobPackSystem.NoPath"/>).</summary>
    Shadow,
}

/// <summary>End a behaviour when its destination is unreachable.</summary>
public sealed partial class MobGiveUpOperator : MobOperator, INumobRequirements
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobDormantSystem _dormant = default!;
    private MobLurkSystem _lurk = default!;
    private MobPackSystem _pack = default!;
    private MobWarySystem _wary = default!;

    [DataField(required: true)]
    public MobGiveUp What;

    public void GetRequirements(List<Type> required)
    {
        required.Add(What switch
        {
            MobGiveUp.Retreat => typeof(MobWaryComponent),
            MobGiveUp.Return => typeof(MobDormantComponent),
            MobGiveUp.Lurk => typeof(MobLurkComponent),
            _ => typeof(MobPackComponent),
        });
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _dormant = sysManager.GetEntitySystem<MobDormantSystem>();
        _lurk = sysManager.GetEntitySystem<MobLurkSystem>();
        _pack = sysManager.GetEntitySystem<MobPackSystem>();
        _wary = sysManager.GetEntitySystem<MobWarySystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var valid = What switch
        {
            MobGiveUp.Retreat => _entManager.GetComponent<MobWaryComponent>(owner).State == MobWaryState.Flee,
            MobGiveUp.Return => _entManager.GetComponent<MobDormantComponent>(owner).Returning,
            MobGiveUp.Lurk => _entManager.GetComponent<MobLurkComponent>(owner).Lurking,
            _ => _entManager.GetComponent<MobPackComponent>(owner).Shadowing && _pack.TryGetSlot(owner, out _, out _),
        };

        return Task.FromResult<(bool, Dictionary<string, object>?)>((valid, null));
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        switch (What)
        {
            case MobGiveUp.Retreat:
                _wary.NoRetreat(owner);
                break;
            case MobGiveUp.Return:
                _dormant.NoPath(owner);
                break;
            case MobGiveUp.Lurk:
                _lurk.NoPath(owner);
                break;
            case MobGiveUp.Shadow:
                _pack.NoPath(owner);
                break;
        }
    }
}
