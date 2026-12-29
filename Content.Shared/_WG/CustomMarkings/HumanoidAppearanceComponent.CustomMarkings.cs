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

    /// <summary>Whether the client draws socks over this body itself, as the studio does with the ones being edited.</summary>
    public bool ClientSocksDrawn;

    /// <summary>Whether the client draws anatomy under this body's clothes, so its drawn underwear isn't cut to the body.</summary>
    public bool ClientAnatomyUnderClothes;
}
