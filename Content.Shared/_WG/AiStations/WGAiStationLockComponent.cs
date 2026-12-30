using Robust.Shared.GameStates;

namespace Content.Shared._WG.AiStations;

/// <summary>On a grid of a mapped station, which no AI of another side may work. Kept by the server.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGAiStationLockComponent : Component
{
    /// <summary>The factions the station belongs to, as <c>WGCompanyFamily.Of</c> names them. Empty if none can be told.</summary>
    [AutoNetworkedField]
    public List<string> Factions = new();

    /// <summary>AIs of no such faction that it answers to all the same: mapped there, or holding one of its jobs.</summary>
    [AutoNetworkedField]
    public List<NetEntity> Admitted = new();
}
