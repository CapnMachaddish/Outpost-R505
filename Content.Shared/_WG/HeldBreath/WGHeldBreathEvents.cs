using Content.Shared.Actions;
using Content.Shared.Alert;

namespace Content.Shared._WG.HeldBreath;

/// <summary>Holds the breath, or lets it go.</summary>
public sealed partial class WGHoldBreathActionEvent : InstantActionEvent;

/// <summary>Lets the breath go from the alert that shows how long it lasts.</summary>
public sealed partial class WGLetBreathGoAlertEvent : BaseAlertEvent;
