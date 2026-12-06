using Content.Shared._WG.CustomMarkings;

namespace Content.Shared.Humanoid;

public sealed partial class HumanoidAppearanceComponent
{
    /// <summary>
    /// The custom markings this body wears, lowest first. The client fetches their art by hash and draws them
    /// (CustomMarkingSystem).
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<CustomMarking> CustomMarkings = new();

    /// <summary>The sprite layers the client draws them with now, lowest first.</summary>
    public List<string> ClientCustomMarkingLayers = new();
}
