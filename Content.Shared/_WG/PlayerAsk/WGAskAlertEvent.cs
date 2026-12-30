using Content.Shared.Alert;

namespace Content.Shared._WG.PlayerAsk;

/// <summary>The click event of every alert that asks its owner something. A click says yes; leaving it says no.</summary>
public sealed partial class WGAskAlertEvent : BaseAlertEvent;
