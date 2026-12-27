using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;

namespace Content.Server.Silicons.Laws;

public sealed partial class SiliconLawSystem
{
    /// <summary>
    /// Whether a mind that comes into this silicon is subverted. A cyborg an AI drives takes over that AI's laws, so the AI
    /// is what counts. The role is given or taken by this as a mind arrives, stays while it plays the body, and comes off as
    /// it leaves for anything else than <see cref="WGStaysAi"/>. An ion storm on the cyborg meanwhile changes the laws its
    /// player follows, so it gives the role until the AI is back in its core.
    /// </summary>
    private bool WGSubverted(Entity<SiliconLawProviderComponent> ent)
    {
        return CompOrNull<AiRemoteControllerComponent>(ent.Owner)?.AiHolder is { } ai
            ? CompOrNull<SiliconLawProviderComponent>(ai)?.Subverted == true
            : ent.Comp.Subverted;
    }

    /// <summary>
    /// Whether a mind that leaves this body is an AI on its way from its core to its cyborg, or back. The controller names
    /// both before the mind moves, and <see cref="StationAiHeldComponent.CurrentConnectedEntity"/> only holds the cyborg
    /// between the two trips. Taking the role away for that added it again each time.
    /// </summary>
    private bool WGStaysAi(EntityUid body, EntityUid mind)
    {
        if (CompOrNull<AiRemoteControllerComponent>(body)?.AiHolder is { } ai)
            return TryComp<StationAiHeldComponent>(ai, out var home) && home.CurrentConnectedEntity != body;

        if (!TryComp<StationAiHeldComponent>(body, out var held))
            return false;

        var query = EntityQueryEnumerator<AiRemoteControllerComponent>();
        while (query.MoveNext(out var cyborg, out var controller))
        {
            if (controller.AiHolder == body && controller.LinkedMind == mind && held.CurrentConnectedEntity != cyborg)
                return true;
        }

        return false;
    }
}
