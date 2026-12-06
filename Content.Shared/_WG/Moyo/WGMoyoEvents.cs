using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Moyo;

/// <summary>Vents the body's radiation and toxin load into the air around it.</summary>
public sealed partial class WGMoyoPurgeActionEvent : InstantActionEvent;

/// <summary>Feels the pressure and the temperature around the body, and any artifact beside it.</summary>
public sealed partial class WGMoyoSenseActionEvent : InstantActionEvent;

/// <summary>Stills the antennae or lets them loose: whether they put the radiation they feel into words.</summary>
public sealed partial class WGMoyoAntennaeActionEvent : InstantActionEvent;

/// <summary>Opens or banks the deep-core over whatever the body holds that has a battery.</summary>
public sealed partial class WGMoyoChargeActionEvent : InstantActionEvent;

/// <summary>The membrane has been in the container long enough to taste it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGMoyoTasteDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A deep-blue pack has gone in.</summary>
[Serializable, NetSerializable]
public sealed partial class WGMoyoDeepBluePackDoAfterEvent : SimpleDoAfterEvent;
