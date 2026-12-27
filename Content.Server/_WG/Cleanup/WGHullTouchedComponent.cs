namespace Content.Server._WG.Cleanup;

/// <summary>
/// On a grid a player's body has been on or within reach of this round, that staff made or worked on, that something came
/// aboard from elsewhere, that a player's beam held or ship docked to, or that broke off a hull that is somebody's. Whatever is on it may be somebody's, so <see cref="WGHullSweepSystem"/> never takes it.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGHullTouchedComponent : Component;
