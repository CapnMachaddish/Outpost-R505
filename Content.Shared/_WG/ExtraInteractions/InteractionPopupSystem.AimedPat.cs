using Content.Shared._Shitmed.Targeting;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Pulling.Components;

namespace Content.Shared.Interaction;

public sealed partial class InteractionPopupSystem
{
    private static readonly (LocId Own, LocId Others) HeadPat = ("wg-pat-head", "wg-pat-head-others");
    private static readonly (LocId Own, LocId Others) Hug = ("wg-pat-hug", "wg-pat-hug-others");

    /// <summary>
    /// The friendly lines for the part the user aims at on a person: a head pat, or a hug for the chest of someone
    /// they are pulling. Null for every other part, which keeps the species' own line; nothing below the waist has one.
    /// </summary>
    public (LocId Own, LocId Others)? AimedPat(EntityUid user, EntityUid target)
    {
        if (!HasComp<HumanoidAppearanceComponent>(target) || !TryComp<TargetingComponent>(user, out var targeting))
            return null;

        return targeting.Target switch
        {
            TargetBodyPart.Head => HeadPat,
            TargetBodyPart.Torso when CompOrNull<PullerComponent>(user)?.Pulling == target => Hug,
            _ => null,
        };
    }
}
