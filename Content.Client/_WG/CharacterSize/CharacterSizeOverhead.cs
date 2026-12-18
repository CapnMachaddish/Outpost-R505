using System.Numerics;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;

namespace Content.Client._WG.CharacterSize;

/// <summary>Where health bars and status icons go on a character drawn taller than its species.</summary>
public static class CharacterSizeOverhead
{
    /// <summary>The bounds to place them by: a species' fixed ones reach up as far as a tall body does.</summary>
    public static Box2 Bounds(IEntityManager entities, EntityUid uid, SpriteComponent sprite, Box2? species)
    {
        if (species is not { } bounds)
            return sprite.Bounds;

        var height = MathF.Abs(sprite.Scale.Y);
        return height > 1f && entities.HasComponent<HumanoidAppearanceComponent>(uid)
            ? bounds.Scale(new Vector2(1f, height))
            : bounds;
    }
}
