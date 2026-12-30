using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>One thing a visor or a screen can say.</summary>
[Prototype("wgVisorMood")]
public sealed partial class WGVisorMoodPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Its name on the wheel. A mood without one can't be held.</summary>
    [DataField]
    public LocId? Name;

    /// <summary>Its name in the visor editor. A mood without one has no face there.</summary>
    [DataField]
    public LocId? Label;

    /// <summary>The line someone reads who looks closely, or null for none.</summary>
    [DataField]
    public LocId? Examine;

    /// <summary>The mood whose face it takes while the player gave it none, as a laugh does from happy.</summary>
    [DataField]
    public ProtoId<WGVisorMoodPrototype>? Like;

    /// <summary>The face it has on a visor the player made, until they change it.</summary>
    [DataField]
    public WGVisorFace? Face;

    /// <summary>Its Font Awesome icon on the wheel and in the editor.</summary>
    [DataField]
    public string Icon = "circle";

    [DataField]
    public int Order;

    /// <summary>The colour of the screen, or null for the character's own.</summary>
    [DataField]
    public Color? Color;

    /// <summary>How bright the character's own colour stays when there is no other.</summary>
    [DataField]
    public float Dim = 1f;

    /// <summary>While it is held, the visor doesn't react to what its owner does.</summary>
    [DataField]
    public bool Hides;

    /// <summary>Whether it reports a fault. It shows also where its owner hid the screen, and they can't hold or change it.</summary>
    [DataField]
    public bool Status;

    /// <summary>The emotes that bring it up for a moment.</summary>
    [DataField]
    public HashSet<ProtoId<EmotePrototype>> Emotes = new();
}
