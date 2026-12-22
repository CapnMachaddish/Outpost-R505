using Content.Shared._WG.Xenonids.Weeds;

namespace Content.Server._WG.Xenonids.Weeds;

/// <summary>A planted weed node, and the tiles of its weeds that are put away while nobody is near.</summary>
[RegisterComponent, Access(typeof(XenoWeedsSystem))]
public sealed partial class WGXenoWeedNodeComponent : Component
{
    /// <summary>Tiles of the node's grid whose weeds are put away.</summary>
    [ViewVariables]
    public readonly List<Vector2i> Tiles = new();

    /// <summary>Since when nobody has been near; null while someone is.</summary>
    [ViewVariables]
    public TimeSpan? IdleSince;

    /// <summary>When weeds that had to stay at the last pass are looked at again.</summary>
    [ViewVariables]
    public TimeSpan NextPass;
}
