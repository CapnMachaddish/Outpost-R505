using Content.Shared.Alert;
using Content.Shared.Overlays;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceShadekin.DarkHand;

/// <summary>Can offer a hand to one person in a dark place, and lend them some of its sight while they hold it.</summary>
[RegisterComponent]
public sealed partial class WGDarkHandComponent : Component
{
    /// <summary>The question the other person answers with a click.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGDarkHandOffer";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    [DataField]
    public float Range = 1.5f;

    /// <summary>The light added to what the guest sees. A Shadekin's own night vision adds 0.15.</summary>
    [DataField]
    public float GuestSight = 0.06f;

    /// <summary>A held item that hits for this much is a drawn weapon, as any gun is.</summary>
    [DataField]
    public float WeaponDamage = 10f;
}

/// <summary>On someone led through the dark by the hand.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGDarkHandSystem))]
public sealed partial class WGDarkGuestComponent : Component
{
    [ViewVariables]
    public EntityUid Leader;

    /// <summary>What keeps the guest's own hand taken.</summary>
    [ViewVariables]
    public EntityUid Held;

    /// <summary>The sight they were lent, or null for someone who already sees in the dark in a way of their own.</summary>
    [ViewVariables]
    public NightVisionComponent? Sight;
}
