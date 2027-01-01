namespace Content.Shared._WG.Weapons.Ranged.Events;

/// <summary>
/// Raised on a gun for each shot, on the server and the client that predicts it, to change how far the shot may stray from
/// the aim without touching the gun's recoil. Handlers have to come to the same answer on both sides.
/// </summary>
/// <param name="Spread">The whole arc the shot may land in.</param>
[ByRefEvent]
public record struct WGGetAimSpreadEvent(Angle Spread);
