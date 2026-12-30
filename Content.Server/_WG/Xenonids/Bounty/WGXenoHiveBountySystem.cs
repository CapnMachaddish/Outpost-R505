using Content.Server._WG.Contracts;
using Content.Server._WG.Xenonids.Spoils;
using Content.Server._WG.Xenonids.Wild;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Hive;

namespace Content.Server._WG.Xenonids.Bounty;

/// <summary>Prices a hive core for hunt contracts by the players in its hive.</summary>
public sealed partial class WGXenoHiveBountySystem : EntitySystem
{
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private WGWildHiveSystem _wild = default!;
    [Dependency] private WGXenoSpoilsSystem _spoils = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGXenoHiveBountyComponent, WGContractHuntWorthEvent>(OnHuntWorth);
    }

    private void OnHuntWorth(Entity<WGXenoHiveBountyComponent> ent, ref WGContractHuntWorthEvent args)
    {
        if (!_wild.IsMaturingOnAerumna(ent))
            args.Worth += ent.Comp.CoreWorth + PlayedThreat(ent);
    }

    /// <summary>The threat of every living played xeno in a core's hive or brood.</summary>
    public int PlayedThreat(EntityUid core)
    {
        var threat = 0;
        if (TryComp<WGWildHiveComponent>(core, out var wild))
        {
            foreach (var resident in wild.Residents)
            {
                if (!TerminatingOrDeleted(resident))
                    threat += _spoils.PlayedThreat(resident);
            }

            return threat;
        }

        if (_hive.GetHive(core) is not { } hive)
            return 0;

        var members = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (members.MoveNext(out var uid, out _, out var member))
        {
            if (member.Hive == hive.Owner)
                threat += _spoils.PlayedThreat(uid);
        }

        return threat;
    }
}
