using Robust.Shared.Network;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Work booked on a berth console for a ship. Held until the ship settles in the berth, or until the booking lapses. Not saved.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGDrydockBookingComponent : Component
{
    /// <summary>Ship the work is booked for.</summary>
    public EntityUid Ship;

    /// <summary>Who booked the work and pays for it. For an AI in a cyborg, the AI.</summary>
    public EntityUid Payer;

    /// <summary>Player in the payer's body as they booked. An AI core can change hands before the ship arrives.</summary>
    public NetUserId? PayerUser;

    /// <summary>The character of that player who is to pay.</summary>
    public (int Slot, string Name)? PayerCharacter;

    /// <summary>Operator that took the booking.</summary>
    public EntityUid Operator;

    /// <summary>Helm the booking was made from, if relayed.</summary>
    public EntityUid? Helm;

    /// <summary>Upgrade to refit, or null for a repair.</summary>
    public string? Upgrade;

    /// <summary>Refit tier booked; 0 is the next one.</summary>
    public int Tier;

    /// <summary>Time the booking lapses.</summary>
    public TimeSpan Expires;

    /// <summary>Time the ship first held still in the berth, or null while it is moving.</summary>
    public TimeSpan? StillSince;
}
