using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Wild;

namespace Content.Server._WG.Xenonids.Hive;

/// <summary>
/// Gives every xeno a hive. RMC-14 created its hive from the distress-signal round rule, which Wolfgate doesn't have,
/// so the default hive is created the first time a hiveless xeno spawns and whenever a command asks for it. Wild xenos
/// (<see cref="WGXenoWildComponent"/>) stay hiveless.
/// </summary>
public sealed partial class WGXenoHiveBootstrapSystem : EntitySystem
{
    [Dependency] private XenoHiveSystem _hive = default!;

    public const string DefaultHiveName = SharedXenoHiveSystem.DefaultHiveName;

    public override void Initialize()
    {
        SubscribeLocalEvent<HiveMemberComponent, MapInitEvent>(OnMemberMapInit);
    }

    private void OnMemberMapInit(Entity<HiveMemberComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Hive != null || !HasComp<XenoComponent>(ent) ||
            HasComp<WGXenoWildComponent>(ent) || HasComp<WGBanishedXenoComponent>(ent))
            return;

        _hive.SetHive(ent.AsNullable(), EnsureDefaultHive());
    }

    /// <summary>The hive named <see cref="DefaultHiveName"/>, created if it doesn't exist yet.</summary>
    public Entity<HiveComponent> EnsureDefaultHive()
    {
        if (_hive.GetHiveByName(DefaultHiveName) is { } hive)
            return hive;

        var uid = _hive.CreateHive(DefaultHiveName);
        return (uid, Comp<HiveComponent>(uid));
    }
}
