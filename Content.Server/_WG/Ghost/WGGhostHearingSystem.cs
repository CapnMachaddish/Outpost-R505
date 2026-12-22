using Content.Shared._WG.Ghost;
using Content.Shared.Actions;
using Content.Shared.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Server._WG.Ghost;

/// <summary>Starts a new ghost with the hearing its player last chose (<see cref="WGGhostHearingCVars.HearAll"/>).</summary>
public sealed partial class WGGhostHearingSystem : EntitySystem
{
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GhostHearingComponent, PlayerAttachedEvent>(OnAttached);
    }

    private void OnAttached(Entity<GhostHearingComponent> ent, ref PlayerAttachedEvent args)
    {
        if (!TryComp<GhostComponent>(ent, out var ghost) || HearsAll(args.Player))
            return;

        _actions.SetToggled(ghost.ToggleGhostHearingActionEntity, true);
        RemCompDeferred<GhostHearingComponent>(ent);
    }

    /// <summary>A client's setting. A client can send a value of the wrong type for it, which counts as the default.</summary>
    private bool HearsAll(ICommonSession player)
    {
        try
        {
            return _netCfg.GetClientCVar(player.Channel, WGGhostHearingCVars.HearAll);
        }
        catch (InvalidCastException)
        {
            return WGGhostHearingCVars.HearAll.DefaultValue;
        }
    }
}
