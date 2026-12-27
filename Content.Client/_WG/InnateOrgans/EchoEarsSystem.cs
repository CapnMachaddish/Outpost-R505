using Content.Shared._WG.InnateOrgans;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.InnateOrgans;

/// <summary>Shows the player what their own echo found.</summary>
public sealed partial class EchoEarsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SonarViewSystem _sonar = default!;

    private EchoOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new EchoOverlay(_timing, _transform);
        Subs.CVar(_config, CCVars.ReducedMotion, motion => _overlay.Still = motion, true);
        SubscribeNetworkEvent<WGEchoMessage>(OnEcho);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _overlay.Clear());
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnEcho(WGEchoMessage message)
    {
        if (_sonar.Active)
        {
            _sonar.Click(GetCoordinates(message.Origin), message.Range);
            return;
        }

        var found = new List<EntityCoordinates>();
        foreach (var at in message.Found)
        {
            found.Add(GetCoordinates(at));
        }

        _overlay.Show(GetCoordinates(message.Origin), message.Range, found);
    }
}
