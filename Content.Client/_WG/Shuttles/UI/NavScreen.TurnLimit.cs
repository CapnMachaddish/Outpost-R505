using Content.Client._WG.Shuttles.UI;

namespace Content.Client.Shuttles.UI;

public sealed partial class NavScreen
{
    private WGTurnLimitBox? _wgTurnLimit;

    /// <summary>The turn rate limit, shown beside the speed limit on the helm and in the cockpit.</summary>
    public WGTurnLimitBox WgTurnLimit => _wgTurnLimit ??= new WGTurnLimitBox(_entManager, () => _shuttleEntity);
}
