namespace Content.Server._WG.Xenonids.Spoils;

/// <summary>
/// A xeno heart for a research server. A ship's servers pay its full points for the first heart of each caste they
/// are given in a round and half as much as the last for every repeat (<see cref="WGXenoHeartLogComponent"/>).
/// </summary>
[RegisterComponent, Access(typeof(WGXenoHeartSystem), typeof(WGXenoSpoilsSystem))]
public sealed partial class WGXenoHeartComponent : Component
{
    [DataField(required: true)]
    public int Points;

    /// <summary>The caste it was cut from; set at dissection, the heart's own prototype when spawned loose.</summary>
    [ViewVariables]
    public string? Caste;
}

/// <summary>
/// How many hearts of each caste the research servers on a grid have taken this round. Kept on the grid, not the
/// server, so a second server on the same ship doesn't pay full again; each crew's ship keeps its own count.
/// </summary>
[RegisterComponent, Access(typeof(WGXenoHeartSystem))]
public sealed partial class WGXenoHeartLogComponent : Component
{
    [ViewVariables]
    public Dictionary<string, int> Taken = new();
}
