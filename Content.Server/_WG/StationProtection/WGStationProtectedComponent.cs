using Content.Shared.Damage.Components;

namespace Content.Server._WG.StationProtection;

/// <summary>On a part its station protects: what the station gave it, which goes when the part leaves the station.</summary>
[RegisterComponent, Access(typeof(WGStationProtectionSystem))]
public sealed partial class WGStationProtectedComponent : Component
{
    [DataField]
    public WGStationProtection Given;

    /// <summary>
    /// The godmode the station gave, so one put on the part since is told apart from it; null on a part loaded from a save.
    /// </summary>
    public GodmodeComponent? Godmode;
}

/// <summary>What a station can give a part.</summary>
[Flags]
public enum WGStationProtection : byte
{
    None = 0,
    Godmode = 1 << 0,
    NoHack = 1 << 1,
    NoDeconstruct = 1 << 2,
}
