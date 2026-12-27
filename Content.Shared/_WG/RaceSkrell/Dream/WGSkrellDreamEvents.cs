using Content.Shared.Actions;
using Content.Shared.Alert;

namespace Content.Shared._WG.RaceSkrell.Dream;

/// <summary>Falls asleep and opens a dream for those who sleep near.</summary>
public sealed partial class WGSkrellDreamActionEvent : InstantActionEvent;

/// <summary>Steps into the dream of a Skrell who sleeps near.</summary>
public sealed partial class WGStepIntoDreamAlertEvent : BaseAlertEvent;

/// <summary>Wakes the dreamer. Used by the figure they walk the dream in.</summary>
public sealed partial class WGDreamWakeActionEvent : InstantActionEvent;

/// <summary>Makes flowers open where the dreamer stands.</summary>
public sealed partial class WGDreamBloomActionEvent : InstantActionEvent;
