using Content.Shared.Actions;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.TennisBall;

/// <summary>
/// A toy worn in the mouth that gives its wearer a chew action (QOL 505). Almost every chew squeaks or crunches; now and
/// then the wearer bites their tongue, drops the toy or bites clean through it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGChewToyComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionChewToy";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;

    /// <summary>Chance a chew bites the wearer's tongue.</summary>
    [DataField]
    public float BiteChance = 0.02f;

    /// <summary>Chance a chew drops the toy at the wearer's feet.</summary>
    [DataField]
    public float DropChance = 0.02f;

    /// <summary>Chance a chew breaks the toy for good.</summary>
    [DataField]
    public float BreakChance = 0.01f;

    /// <summary>Whether a chew squeaks rather than crunches; the owner switches it with a verb.</summary>
    [DataField, AutoNetworkedField]
    public bool Squeak = true;

    [DataField]
    public SoundSpecifier SqueakSound = new SoundCollectionSpecifier("ToySqueak");

    [DataField]
    public SoundSpecifier ChewSound = new SoundCollectionSpecifier("eating");

    [DataField]
    public SoundSpecifier BreakSound = new SoundPathSpecifier("/Audio/Effects/pop.ogg");

    /// <summary>What biting your tongue does, dealt to the head.</summary>
    [DataField]
    public DamageSpecifier BiteDamage = new();
}

/// <summary>Raised on the toy when its wearer chews it.</summary>
public sealed partial class WGChewToyEvent : InstantActionEvent;
