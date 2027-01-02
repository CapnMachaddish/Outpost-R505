using Content.Shared._WG.PlayerPanel;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Panel;

/// <summary>Names of Wolfden's section in the Player Panel.</summary>
public static class WGDenPlayerPanelIds
{
    public const string Section = "Wolfden";

    public const string ToHub = "ToHub";
    public const string ToHome = "ToHome";
    public const string MakeHome = "MakeHome";
    public const string NewLand = "NewLand";
    public const string OpenZone = "OpenZone";
    public const string OpenHome = "OpenHome";
    public const string OpenShared = "OpenShared";
}

/// <summary>Where a player is in Wolfden, and their homes. A link is null where there is nothing.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPlayerPanelData : WGPlayerPanelData
{
    public WGDenZoneLink? Zone;

    /// <summary>The zone their body sleeps in on disk, while they have none anywhere else.</summary>
    public WGDenZoneLink? AsleepIn;
    public WGDenZoneLink? Home;
    public WGDenZoneState HomeState;
    public WGDenHomeDetail? HomeDetail;
    public WGDenZoneLink? Shared;
    public WGDenZoneState SharedState;
    public bool OwnsShared;

    /// <summary>Where the edge of the hub leads them.</summary>
    public WGDenZoneLink? Head;
    public string Thinks = string.Empty;
}
