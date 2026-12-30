using Content.Shared._WG.Ghost;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Ghost;

/// <summary>Saves the hearing the player picks with the ghost's action, for their next ghost.</summary>
public sealed partial class WGGhostHearingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGhostHearingChosenEvent>(OnChosen);
    }

    private void OnChosen(WGGhostHearingChosenEvent ev)
    {
        _cfg.SetCVar(WGGhostHearingCVars.HearAll, ev.HearAll);
        _cfg.SaveToFile();
    }
}
