using Content.Shared._WG.RMCCore.Actions;
using Content.Shared._WG.RMCCore.Emote;
using Content.Shared._WG.Xenonids.AcidMine;
using Content.Shared._WG.Xenonids.Construction.DeployedTraps;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Insight;
using Content.Shared._WG.Xenonids.Targeting;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._WG.Xenonids.DeployTraps;

public sealed partial class XenoDeployTrapsSystem : EntitySystem
{
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedRMCEmoteSystem _emote = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private XenoInsightSystem _insight = default!;
    [Dependency] private XenoSapperTargetingSystem _targeting = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoWeedsSystem _weeds = default!;
    [Dependency] private XenoPlasmaSystem _xenoPlasma = default!;
    [Dependency] private XenoAcidMineSystem _acidMine = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoDeployTrapsComponent, XenoDeployTrapsActionEvent>(OnXenoDeployTrapsAction);
    }

    private void OnXenoDeployTrapsAction(Entity<XenoDeployTrapsComponent> xeno, ref XenoDeployTrapsActionEvent args)
    {
        if (args.Handled)
            return;

        var coords = _targeting.Center(_transform.ToMapCoordinates(args.Target));
        var origin = _transform.GetMapCoordinates(xeno);
        if (!_targeting.InRange(origin, coords, xeno.Comp.Range))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-deploy-traps-range-fail"), xeno, xeno);
            return;
        }

        if (!_targeting.CanSee(xeno, coords, xeno.Comp.Range, mine: false))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-deploy-traps-see-fail"), xeno, xeno);
            return;
        }

        if (_weeds.BlocksCavernAccess(coords, xeno.Owner))
            return;

        var step = _targeting.TrapStep(origin, coords);
        var radius = (int) xeno.Comp.DeployTrapsRadius;
        var placements = new List<EntityCoordinates>();
        for (var i = -radius; i <= radius; i++)
        {
            var tile = coords.Offset(step * i);
            if (!_weeds.BlocksCavernAccess(tile, null) &&
                _lookup.GetEntitiesInRange<DeployTrapsBlockerComponent>(tile, 0.1f, LookupFlags.Uncontained).Count == 0)
                placements.Add(tile);
        }

        if (placements.Count == 0 || !_xenoPlasma.TryRemovePlasmaPopup((xeno.Owner, null), xeno.Comp.PlasmaCost))
            return;

        args.Handled = true;

        _audio.PlayPredicted(xeno.Comp.DeploySound, coords, xeno);

        var popupSelf = Loc.GetString("rmc-xeno-deploy-traps-self");
        var popupOthers = Loc.GetString("rmc-xeno-deploy-traps-others");
        _popup.PopupPredicted(popupSelf, popupOthers, xeno, xeno);

        if (_net.IsServer)
        {
            var empowered = xeno.Comp.Empowered;
            foreach (var tile in placements)
                DeployTraps(xeno, tile, empowered);

            if (empowered)
            {
                DeployTrapsEmpower(xeno);
                if (xeno.Comp.Emote is { } emote)
                    _emote.TryEmoteWithChat(xeno, emote, false, null, false, true);
                xeno.Comp.Empowered = false;
                _insight.IncrementInsight(xeno.Owner, -10);
                foreach (var action in _rmcActions.GetActionsWithEvent<XenoDeployTrapsActionEvent>(xeno.Owner))
                {
                    _rmcActions.SetIcon(action.Owner, xeno.Comp.ActionIcon);
                }
            }
        }
    }

    private void DeployTraps(Entity<XenoDeployTrapsComponent> xeno, EntityCoordinates target, bool empowered)
    {
        if (!target.IsValid(EntityManager))
            return;

        if (_net.IsServer)
        {
            var deployId = empowered ? xeno.Comp.DeployEmpoweredTrapsId : xeno.Comp.DeployTrapsId;
            var traps = SpawnAtPosition(deployId, target);
            _hive.SetSameHive(xeno.Owner, traps);
            EnsureComp<XenoNewlyDeployedTrapsComponent>(traps);
            var comp = EnsureComp<XenoDeployedTrapsComponent>(traps);
            comp.PlacedBy = xeno.Owner;
            Dirty(traps, comp);
        }
    }

    private void DeployTrapsEmpower(Entity<XenoDeployTrapsComponent> xeno)
    {
        if (TryComp(xeno.Owner, out XenoAcidMineComponent? acidMine))
            _acidMine.EmpowerAcidMine((xeno.Owner, acidMine));

        _popup.PopupPredicted(Loc.GetString("rmc-xeno-deploy-traps-empower"), xeno, xeno, PopupType.Medium);
    }
}
