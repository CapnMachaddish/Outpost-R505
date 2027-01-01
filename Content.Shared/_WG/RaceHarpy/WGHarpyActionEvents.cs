using Content.Shared.Actions;

namespace Content.Shared._WG.RaceHarpy;

/// <summary>A Harpy repeats the last line it heard.</summary>
public sealed partial class WGSayItBackActionEvent : InstantActionEvent;

/// <summary>A flying Harpy lets the wind hold it up, or stops.</summary>
public sealed partial class WGRideWindActionEvent : InstantActionEvent;
