using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.Wild;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>
/// Stops a wild xeno's melee the moment its target is nested. The guard query never picks a nested host, but a host
/// nested mid-fight stays the target until the query runs again.
/// </summary>
public sealed partial class WGXenoGuardSystem : EntitySystem
{
    private const string TargetKey = "Target";

    private readonly List<EntityUid> _stopped = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(NPCCombatSystem));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _stopped.Clear();
        var query = EntityQueryEnumerator<WGXenoWildComponent, NPCMeleeCombatComponent>();
        while (query.MoveNext(out var uid, out _, out var melee))
        {
            if (HasComp<XenoNestedComponent>(melee.Target))
                _stopped.Add(uid);
        }

        foreach (var uid in _stopped)
        {
            // Without its combat component the melee task fails and the AI plans again, past the nested host.
            RemComp<NPCMeleeCombatComponent>(uid);
            if (TryComp<HTNComponent>(uid, out var htn))
                htn.Blackboard.Remove<EntityUid>(TargetKey);
        }
    }
}
