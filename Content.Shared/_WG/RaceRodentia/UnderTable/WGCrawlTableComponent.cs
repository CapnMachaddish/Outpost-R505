using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceRodentia.UnderTable;

/// <summary>A table with room under it for a Rodentia that has gone flat. Counters are closed.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCrawlTableComponent : Component
{
    [DataField]
    public bool Open = true;
}
