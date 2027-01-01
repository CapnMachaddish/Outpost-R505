using Content.Shared._WG.HelmLink;

namespace Content.Shared.Interaction;

public abstract partial class SharedInteractionSystem
{
    /// <summary>Whether a body plugged into a ship's helm reached this through the cameras, and so left nothing of itself on it.</summary>
    private bool WgReachedByHelm(EntityUid user, EntityUid target)
    {
        return HasComp<WGHelmLinkComponent>(user)
               && !_transform.InRange(Transform(user).Coordinates, Transform(target).Coordinates, InteractionRange);
    }
}
