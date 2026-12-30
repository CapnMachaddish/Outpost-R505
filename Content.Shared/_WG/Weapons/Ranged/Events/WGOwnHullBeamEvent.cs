namespace Content.Shared._WG.Weapons.Ranged.Events;

/// <summary>Raised on a gun as its beam is traced, to ask whether the beam passes through the gun's own grid.</summary>
[ByRefEvent]
public record struct WGOwnHullBeamEvent(bool Passes = false);
