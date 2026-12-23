using Content.Server._WG.PlanetComms;
using Content.Server.GameTicking;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Decides which networked borgs an AI can reach: any on its core's grid, plus the ones it has already controlled
/// anywhere on the same map or between space and a planet that has comms. Pulling the borg's network device breaks the
/// link.
/// </summary>
public sealed partial class WGAiRemoteLinkSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGPlanetCommsSystem _comms = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AiRemoteControllerComponent, ComponentRemove>(OnControllerRemoved);
    }

    private void OnControllerRemoved(EntityUid uid, AiRemoteControllerComponent component, ComponentRemove args)
    {
        RemCompDeferred<WGAiRemoteLinkComponent>(uid);
    }

    /// <summary>Whether the AI with this brain can list and take control of the device.</summary>
    public bool CanReach(EntityUid ai, EntityUid device)
    {
        var aiXform = Transform(ai);
        var deviceXform = Transform(device);

        if (aiXform.GridUid != null && aiXform.GridUid == deviceXform.GridUid)
            return true;

        if (!TryComp<WGAiRemoteLinkComponent>(device, out var link) || link.Ai != ai)
            return false;

        return aiXform.MapID == deviceXform.MapID
            || InSector(ai) && InSector(device) && _comms.CanReach(ai, device);
    }

    /// <summary>Whether an entity is in the round's own space or on one of its planets, not on a private map such as an FTL jump.</summary>
    private bool InSector(EntityUid uid)
    {
        return Transform(uid).MapID == _ticker.DefaultMap || _comms.WorldOf(uid) != null;
    }

    /// <summary>Links the device to the AI that just took control of it, replacing any earlier link.</summary>
    public void Link(EntityUid ai, EntityUid device)
    {
        EnsureComp<WGAiRemoteLinkComponent>(device).Ai = ai;
    }
}
