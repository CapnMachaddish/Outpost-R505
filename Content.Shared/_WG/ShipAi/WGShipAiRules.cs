using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.ShipAi;

/// <summary>The job of a ship's AI in Crew Setup, and the ships it can be played on.</summary>
public static class WGShipAiRules
{
    /// <summary>The job whose player wakes up in the core of their crew's ship.</summary>
    public const string Job = "WGShipAi";

    /// <summary>The station AI job; a ban on it is a ban on being a ship's AI too.</summary>
    public const string StationJob = "StationAi";

    /// <summary>Marks a vessel whose map has an AI core.</summary>
    public static readonly ProtoId<TagPrototype> VesselTag = "WGAiVessel";

    /// <summary>Whether a design is sold with an AI core.</summary>
    public static bool HasCore(VesselPrototype vessel) => vessel.Tags.Contains(VesselTag);
}
