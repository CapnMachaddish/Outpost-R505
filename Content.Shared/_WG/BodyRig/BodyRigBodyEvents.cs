using Content.Shared._Shitmed.BodyEffects.Subsystems;

namespace Content.Shared._WG.BodyRig;

/// <summary>Raised on a body before a surgery attaches a limb to it.</summary>
[ByRefEvent]
public record struct BodyRigAttachingEvent(EntityUid Limb)
{
    /// <summary>What the limb would make itself a hand or foot with, if the body keeps it from doing so.</summary>
    public GenerateChildPartComponent? Stock;
}

/// <summary>Raised on a body once a limb it kept from making a hand or foot was attached, or wasn't.</summary>
[ByRefEvent]
public readonly record struct BodyRigAttachedEvent(EntityUid Limb, GenerateChildPartComponent Stock, bool Attached);

/// <summary>Raised on a custom body made with a single leg, for what it goes at on it.</summary>
[ByRefEvent]
public record struct BodyRigOneLegEvent(float Walk, float Sprint, float Acceleration);
