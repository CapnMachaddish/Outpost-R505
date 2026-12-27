using Content.Shared.FixedPoint;

namespace Content.Shared._WG.Wolfmed.Wounds;

/// <summary>
/// Raised on a body, on the server, for each hit that lands on one of its parts. Fire, bleeding and other ticks don't
/// raise it. <c>DamageChangedEvent</c> on a body can't tell the two apart.
/// </summary>
[ByRefEvent]
public readonly record struct WolfmedBodyHitEvent(FixedPoint2 Damage);
