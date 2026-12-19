using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;

namespace Content.Server._WG.Xenonids.Parasite.AI;

/// <summary>
/// Whether the host lies down or hangs in a nest, so a facehugger can climb onto it. A leap passes over such a host and
/// only takes one on its feet, which is what <see cref="IsDown"/> false asks for.
/// </summary>
[NumobRequires]
public sealed partial class WGHostDownPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobStateSystem _mobState = default!;
    private StandingStateSystem _standing = default!;

    [DataField(required: true)]
    public string TargetKey = default!;

    [DataField]
    public bool IsDown = true;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _mobState = sysManager.GetEntitySystem<MobStateSystem>();
        _standing = sysManager.GetEntitySystem<StandingStateSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager))
            return false;

        var down = _entManager.HasComponent<XenoNestedComponent>(target) || _standing.IsDown(target);
        return IsDown ? down : !down && !_mobState.IsIncapacitated(target);
    }
}
