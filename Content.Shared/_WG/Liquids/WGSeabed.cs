using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Liquids;

/// <summary>Only harvested cells need replicated state on either layer.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHarvestedBedComponent : Component
{
    [AutoNetworkedField] public HashSet<Vector2i> Picked = new();
}

/// <summary>Both views and the harvesting verb use the same colony distribution.</summary>
public static class WGSeabed
{
    /// <summary>Return the art state and its stable variation seed.</summary>
    public static string? Select(string bed, Vector2i at, out uint seed)
    {
        seed = 0;
        if (bed is not ("WGReefBed" or "WGChannelBed" or "WGTrenchBed" or "WGSandBed"))
            return null;

        seed = unchecked((uint) (at.X * 73856093 ^ at.Y * 19349663));
        seed = unchecked((seed ^ (seed >> 16)) * 0x7feb352du);
        seed ^= seed >> 15;
        var colony = MathF.Sin(0.47f * at.X + 0.21f * at.Y) + MathF.Cos(0.52f * at.Y - 0.15f * at.X);
        var density = bed switch
        {
            "WGReefBed" => 34,
            "WGSandBed" => 9,
            "WGTrenchBed" => 15,
            _ => 19,
        };
        if (seed % 100 > MathF.Max(3, density * (1f + 0.52f * colony)))
            return null;

        var pick = (seed >> 9) % 10;
        return bed switch
        {
            "WGSandBed" => pick < 6 ? "shell" : "rocks",
            "WGTrenchBed" => pick < 3 && colony > 0f ? "vent" : pick < 8 ? "rocks" : "tubes",
            "WGReefBed" => pick < 3 ? "fan" : pick < 5 ? "coral" : pick < 8 ? "tubes" : "seaweed1",
            _ => pick < 3 ? "rocks" : pick < 5 ? "tubes" : colony > 0 ? "longseaweed" : "seaweed1",
        };
    }

    /// <summary>Only living beds and shell deposits yield loose specimens.</summary>
    public static string? Yield(string? state, uint seed) => state switch
    {
        "shell" => (seed & 3) == 0 ? "WGFishOyster" : "WGFishClam",
        "seaweed1" or "longseaweed" => "WGJunkAlgae",
        "fan" or "coral" => "WGReefSample",
        "tubes" => "WGFishOyster",
        _ => null,
    };
}

/// <summary>Keep the original cell throughout gathering.</summary>
[Serializable, NetSerializable]
public sealed partial class WGGatherEvent : SimpleDoAfterEvent
{
    public NetEntity Grid;
    public Vector2i Cell;
}

/// <summary>Inflate the attached bag after fastening it to the cargo.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLiftEvent : SimpleDoAfterEvent;
