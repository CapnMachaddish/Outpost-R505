namespace Content.Server._WG.Shards;

/// <summary>Marks the map of a zone. Never saved: the loader puts it back.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGShardSystem))]
public sealed partial class WGShardComponent : Component
{
    [ViewVariables]
    public Guid Id;
}
