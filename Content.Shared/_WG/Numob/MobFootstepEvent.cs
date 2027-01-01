namespace Content.Shared._WG.Numob;

/// <summary>Raised when a sprinting body makes a footstep sound.</summary>
[ByRefEvent]
public readonly record struct MobFootstepEvent(EntityUid Uid);
