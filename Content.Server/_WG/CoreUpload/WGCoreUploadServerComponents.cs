using Content.Server._WG.HelmLink;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Radio;
using Content.Shared.Silicons.Laws;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CoreUpload;

/// <summary>
/// On the brain of an AI core while a machine person's mind is in it. Its shutdown gives the brain back what it had and lets
/// go of the body, however the mind left. Never saved, so no ship is saved with a player in its core.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCoreMindComponent : Component
{
    [ViewVariables]
    public EntityUid Mind;

    [ViewVariables]
    public EntityUid Core;

    /// <summary>The body the mind came from. Null once it is gone.</summary>
    [ViewVariables]
    public EntityUid? Body;

    /// <summary>The part of that body the mind goes with if it is taken out: a cyborg's brain, a positronic brain or a CCU.</summary>
    [ViewVariables]
    public EntityUid? BodyBrain;

    [ViewVariables]
    public EntityUid? Action;

    /// <summary>Whether they have been told that their body is down.</summary>
    [ViewVariables]
    public bool ToldDead;

    /// <summary>The brain's own name.</summary>
    [ViewVariables]
    public string Name = string.Empty;

    /// <summary>The brain's own laws, kept while the ship's owner is in it without any.</summary>
    [ViewVariables]
    public List<SiliconLaw>? Laws;

    /// <summary>The languages the mind brought along, to be taken off again.</summary>
    [ViewVariables]
    public List<ProtoId<LanguagePrototype>> Spoken = new();

    [ViewVariables]
    public List<ProtoId<LanguagePrototype>> Understood = new();

    /// <summary>The channels of the body's encryption keys that the core could not send on itself.</summary>
    [ViewVariables]
    public List<ProtoId<RadioChannelPrototype>> KeysSent = new();

    /// <summary>The same for those it could not hear.</summary>
    [ViewVariables]
    public List<ProtoId<RadioChannelPrototype>> KeysHeard = new();
}

/// <summary>On a core with such a mind in it.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCoreOccupiedComponent : Component
{
    [ViewVariables]
    public EntityUid Brain;
}

/// <summary>On a body whose mind is in an AI core. It lies where it was left, and isn't up for sale or cryosleep.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGEmptyBodyComponent : Component
{
    [ViewVariables]
    public EntityUid Brain;

    /// <summary>Whether examining the body told about its mind before.</summary>
    [ViewVariables]
    public bool ShowedMind;

    /// <summary>Whether it lies down because its mind left.</summary>
    [ViewVariables]
    public bool Downed;

    /// <summary>Whether this cyborg was linked to the core for as long as its mind is there.</summary>
    [ViewVariables]
    public bool Linked;

    /// <summary>How well fed a body of flesh is kept, null for one that doesn't eat.</summary>
    [ViewVariables]
    public float? Hunger;

    /// <summary>The same for drink.</summary>
    [ViewVariables]
    public float? Thirst;
}

/// <summary>Someone who has asked a ship's owner for leave to move into its core.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCoreAskComponent : Component
{
    [ViewVariables]
    public EntityUid Ship;
}

/// <summary>
/// Which players a ship's owner has given leave to move into its core. Apart from the helm's leave, as an AI can fly and shoot.
/// Lasts for the round and isn't saved.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCoreLeaveComponent : Component
{
    [ViewVariables]
    public Dictionary<NetUserId, WGShipLeave> Given = new();
}
