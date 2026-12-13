using System.Linq;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PlanetSignals;

/// <summary>On a sector body: the vessels, sites and people on its world, so radars in space and on every layer can show them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGPlanetSignalsComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public List<WGPlanetSignal> Signals = new();

    /// <summary>How many player characters are on the world, living or not; only those with a medical tracker are named.</summary>
    [ViewVariables, AutoNetworkedField]
    public int People;
}

/// <summary>
/// One thing on a world. A site's name is its Fluent id, empty until the site is identified; a vessel's or a tracked
/// person's is their own. <paramref name="Expedition"/> is the grid of the ship running an expedition on a site;
/// <paramref name="Condition"/> is a tracked person's; <paramref name="Contract"/> holds the grids of the crew ships
/// running a contract on a site, in order, or null.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct WGPlanetSignal(
    WGPlanetSignalKind Kind,
    string Name,
    Vector2i Position,
    NetEntity Map,
    WGPlanetSignalLayer Layer,
    NetEntity? Expedition,
    WGPlanetSignalCondition Condition = WGPlanetSignalCondition.None,
    List<NetEntity>? Contract = null)
{
    /// <summary>Whether a ship runs the contract on this site.</summary>
    public bool ContractOf(NetEntity? ship)
    {
        return ship is { } grid && Contract != null && Contract.Contains(grid);
    }

    /// <summary>Compares the contract ships by content, so an unchanged world is never resent.</summary>
    public bool Equals(WGPlanetSignal other)
    {
        return Kind == other.Kind && Name == other.Name && Position == other.Position && Map == other.Map
               && Layer == other.Layer && Expedition == other.Expedition && Condition == other.Condition
               && (Contract == null ? other.Contract == null : other.Contract != null && Contract.SequenceEqual(other.Contract));
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, Name, Position, Map, Layer, Expedition, Condition, Contract?.Count ?? -1);
    }
}

/// <summary>A vessel, a site, a person whose medical tracker gives them away, or something else given away, such as a warrant target.</summary>
public enum WGPlanetSignalKind : byte { Vessel, Site, Person, Revealed }

/// <summary>Which layer of the world a signal is on.</summary>
public enum WGPlanetSignalLayer : byte { Ground, Air, Orbit, Underground }

/// <summary>How a tracked person is doing.</summary>
public enum WGPlanetSignalCondition : byte { None, Alive, Critical, Dead }
