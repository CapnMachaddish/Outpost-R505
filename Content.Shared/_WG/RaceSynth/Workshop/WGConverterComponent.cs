using Content.Shared.DoAfter;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth.Workshop;

/// <summary>
/// A Synth's converter (its stomach): it breaks scrap down into metal, glass and plastic, learns simple things by holding
/// them, and prints them out of the Synth's own hatch.
/// </summary>
[RegisterComponent]
public sealed partial class WGConverterComponent : Component
{
    /// <summary>What it takes in, and the material it keeps that as. An item with anything else in it is refused.</summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<MaterialPrototype>, ProtoId<MaterialPrototype>> Accepts = new();

    /// <summary>
    /// Every recipe it can learn. An item that no recipe here makes can't be learned, so a new one never slips in, and a
    /// recipe that takes any other material than those it keeps is refused even when it is listed.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<LatheRecipePrototype>> Recipes = new();

    /// <summary>Other items that teach a listed recipe, where the item itself doesn't lead to it: a red crowbar and the green one.</summary>
    [DataField]
    public Dictionary<EntProtoId, ProtoId<LatheRecipePrototype>> Samples = new();

    /// <summary>What is stored, by material. A sheet is 100.</summary>
    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, int> Stock = new();

    /// <summary>The most it holds of all materials together.</summary>
    [DataField]
    public int MaxStock = 3000;

    /// <summary>Share of what goes in that is kept.</summary>
    [DataField]
    public float Yield = 0.7f;

    /// <summary>What it has learned. Kept for the round and never saved.</summary>
    [ViewVariables]
    public List<ProtoId<LatheRecipePrototype>> Patterns = new();

    [DataField]
    public int MaxPatterns = 12;

    [DataField]
    public TimeSpan FeedTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan LearnTime = TimeSpan.FromSeconds(10);

    /// <summary>How long a print takes, as a multiple of an autolathe's time.</summary>
    [DataField]
    public float PrintTime = 2f;

    /// <summary>Charge one print takes from the power cell.</summary>
    [DataField]
    public float PrintCharge = 40f;

    /// <summary>Stored material that counts as one step of weight: ten sheets.</summary>
    [DataField]
    public int WeightStep = 1000;

    [DataField]
    public SoundSpecifier FeedSound = new SoundPathSpecifier("/Audio/Machines/scanbuzz.ogg");

    [DataField]
    public SoundSpecifier PrintSound = new SoundPathSpecifier("/Audio/Machines/printer.ogg");
}

/// <summary>On a Synth's body while its frame holds a converter. The client needs the weight and the printing for its speed.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGConverterBodyComponent : Component
{
    [ViewVariables]
    public EntityUid Converter;

    /// <summary>Full steps of stored weight.</summary>
    [ViewVariables, AutoNetworkedField]
    public int Weight;

    /// <summary>Something is printing: the body can walk and not run.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Printing;

    /// <summary>Speed each step of weight costs.</summary>
    [DataField]
    public float WeightSlow = 0.03f;
}

/// <summary>On a Synth's body while its converter prints.</summary>
[RegisterComponent]
public sealed partial class WGConverterPrintingComponent : Component
{
    [ViewVariables]
    public ProtoId<LatheRecipePrototype> Recipe;

    [ViewVariables]
    public TimeSpan EndsAt;
}

/// <summary>Printed by a Synth. As it is, it can't be sold, taken apart for material or mixed with goods that can.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSynthPrintedComponent : Component;

/// <summary>Feeding something to the converter.</summary>
[Serializable, NetSerializable]
public sealed partial class WGConverterFeedDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Holding something to learn its pattern.</summary>
[Serializable, NetSerializable]
public sealed partial class WGConverterLearnDoAfterEvent : SimpleDoAfterEvent;
