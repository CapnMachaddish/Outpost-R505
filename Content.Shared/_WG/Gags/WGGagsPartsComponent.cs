namespace Content.Shared._WG.Gags;

/// <summary>
/// Hands a recolourable suit's colours on to the pieces it attaches (<c>ToggleableClothing</c>), such as a hardsuit's
/// helmet or a cloak's hood. A piece's colour follows the suit colour it is mapped to once that colour is changed from
/// the suit's default; until then the piece keeps its own default.
/// </summary>
[RegisterComponent]
public sealed partial class WGGagsPartsComponent : Component
{
    /// <summary>For each piece, by the slot it attaches to, the suit colour (1-based) each of its colours follows.</summary>
    [DataField(required: true)]
    public Dictionary<string, List<int>> Parts = new();
}
