using Robust.Shared.Player;

namespace Content.Server._WG.Bench;

/// <summary>Money paid into the account of any of a player's characters, selected or not.</summary>
public sealed record WGBankGainEvent(ICommonSession Session, int Amount);
