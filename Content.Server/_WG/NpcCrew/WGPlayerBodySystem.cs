using Content.Shared.Mind;
using Content.Shared.Mind.Components;

namespace Content.Server._WG.NpcCrew;

/// <summary>Tells player bodies from everything else for the crew monitor (#626).</summary>
public static class WGPlayerBodySystem
{
    /// <summary>
    /// Whether a body still holds a player's mind: played now, SSD, or dead with its player watching as a ghost. NPCs,
    /// and bodies a player has left for good (respawned, or moved to another body), are not.
    /// </summary>
    public static bool IsPlayerBody(IEntityManager entities, EntityUid body)
    {
        return entities.TryGetComponent(body, out MindContainerComponent? container)
               && container.Mind is { } mind
               && entities.TryGetComponent(mind, out MindComponent? mindComp)
               && mindComp.UserId != null;
    }
}
