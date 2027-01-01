using Content.Shared._Common.Consent;
using Content.Shared.Hands.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdultContent;

/// <summary>
/// Marks a thing whose prototype is only its plain wrapping, and holds what it really is. The prototype's own name,
/// description and sprites are what everyone gets, so anything that doesn't know about this component stays plain.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGAdultContentComponent : Component
{
    /// <summary>State goes only to players the server's WGAdultContentSystem lets see adult content.</summary>
    public override bool SessionSpecific => true;

    /// <summary>What the thing really is. A client doesn't read it from the prototype, only from the server.</summary>
    [DataField(serverOnly: true), AutoNetworkedField]
    public WGAdultLook? Look;

    /// <summary>A consent toggle that seeing the look needs besides Adult content.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ConsentTogglePrototype>? Toggle;

    /// <summary>On a vending machine, what each adult item in its stock really is, by prototype ID.</summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<string, WGAdultLook> Stock = new();

    /// <summary>Client only: the look is on the sprite now.</summary>
    [ViewVariables]
    public bool Shown;

    /// <summary>Client only: how many sprite layers the look added.</summary>
    [ViewVariables]
    public int AddedLayers;

    /// <summary>Client only: the plain layers hidden under the look.</summary>
    [ViewVariables]
    public List<int> HiddenLayers = new();
}

/// <summary>The name and sprites of an adult thing.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class WGAdultLook
{
    /// <summary>A Fluent message with the name, and the description in its <c>.desc</c>.</summary>
    [DataField(required: true)]
    public LocId Text;

    /// <summary>Set when the text is a drink's and the thing is a glass of it: the glass's plain name, without a label.</summary>
    [DataField]
    public string? Glass;

    /// <summary>The RSI of every layer that names none. Without it the plain sprites stay.</summary>
    [DataField]
    public string? Sprite;

    [DataField]
    public List<PrototypeLayerData> Layers = new();

    /// <summary>Layers on the wearer, by slot. Nothing is drawn in a slot that isn't here.</summary>
    [DataField]
    public Dictionary<string, List<PrototypeLayerData>> Worn = new();

    /// <summary>Layers in hand; without any, the RSI's inhand-left and inhand-right.</summary>
    [DataField]
    public Dictionary<HandLocation, List<PrototypeLayerData>> Held = new();
}
