using Content.Shared._WG.Xenonids;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Xenonids.HiveTeam;

/// <summary>
/// Every mind that takes a xeno body is on the hive's team: it gets the team antagonist mind role, however it came to
/// the body (larva queue, ghost role, respawn or evolution).
/// </summary>
public sealed partial class WGXenoAlignmentSystem : EntitySystem
{
    /// <summary>The mind role every xeno player carries.</summary>
    public static readonly EntProtoId XenoMindRole = "MindRoleGhostRoleTeamAntagonist";

    [Dependency] private SharedRoleSystem _roles = default!;

    private readonly HashSet<(EntityUid Body, EntityUid Mind)> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenoComponent, MindAddedMessage>(OnMindAdded);
    }

    // A ghost role adds its own mind roles right after the transfer, so the team role goes on a tick later and is the
    // one that sets the mind's role type.
    private void OnMindAdded(Entity<XenoComponent> ent, ref MindAddedMessage args)
    {
        _pending.Add((ent.Owner, args.Mind.Owner));
    }

    public override void Update(float frameTime)
    {
        if (_pending.Count == 0)
            return;

        foreach (var (body, mind) in _pending)
        {
            EnsureXenoRole(body, mind);
        }

        _pending.Clear();
    }

    /// <summary>Gives a xeno body's mind the team antagonist role, unless the mind has left the body or already has it.</summary>
    public void EnsureXenoRole(EntityUid body, EntityUid mind)
    {
        if (TerminatingOrDeleted(body) || TerminatingOrDeleted(mind) || !TryComp<MindComponent>(mind, out var mindComp)
            || mindComp.OwnedEntity != body || HasXenoRole(mindComp))
            return;

        _roles.MindAddRole(mind, XenoMindRole, mindComp, silent: true);
    }

    /// <summary>Whether a mind already carries the xeno team role.</summary>
    public bool HasXenoRole(MindComponent mind)
    {
        foreach (var role in mind.MindRoles)
        {
            if (Prototype(role)?.ID == XenoMindRole.Id)
                return true;
        }

        return false;
    }
}
