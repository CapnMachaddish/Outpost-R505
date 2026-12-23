using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.ShipModules;

/// <summary>
/// Redline reactor: guns and engines heat the ship with no safety cutoff. Past <see cref="FaultHeat"/> parts of the
/// ship cut out, and at full heat the reactor goes critical and blows a few seconds later, whatever the crew does.
/// </summary>
public sealed partial class WGRedlineReactorEffect : WGShipModuleEffect
{
    /// <summary>Share of the ship's capacity its engines add each second they push.</summary>
    [DataField]
    public float ThrustHeat = 0.015f;

    /// <summary>Share of the ship's capacity the engines alone can heat it to, so flying never sets it off.</summary>
    [DataField]
    public float ThrustHeatLimit = 0.9f;

    /// <summary>Share of the ship's capacity past which guns and thrusters start to cut out.</summary>
    [DataField]
    public float FaultHeat = 0.75f;

    /// <summary>Chance each second that a part cuts out, at full heat; it climbs to this from the fault mark.</summary>
    [DataField]
    public float FaultChance = 0.8f;

    /// <summary>How long a part that cut out stays dead.</summary>
    [DataField]
    public TimeSpan FaultTime = TimeSpan.FromSeconds(5);

    /// <summary>Time from full heat to the blast.</summary>
    [DataField]
    public TimeSpan MeltdownTime = TimeSpan.FromSeconds(5);

    /// <summary>Total intensity of each of the blasts that gut the hull.</summary>
    [DataField]
    public float BlastIntensity = 2000f;

    /// <summary>How fast each blast fades with distance; steep, so little of it leaves the hull.</summary>
    [DataField]
    public float BlastSlope = 8f;

    /// <summary>Most intensity one tile takes from a blast.</summary>
    [DataField]
    public float BlastMaxIntensity = 60f;

    /// <summary>Hull tiles per blast, so a bigger ship gets more of them.</summary>
    [DataField]
    public int TilesPerBlast = 40;

    /// <summary>Most blasts one ship sets off.</summary>
    [DataField]
    public int MaxBlasts = 24;

    /// <summary>Least distance between two blasts, in tiles.</summary>
    [DataField]
    public float BlastSpacing = 6f;

    /// <summary>Distance to a protected grid, such as a station, inside which the reactor shuts down instead of blowing.</summary>
    [DataField]
    public float SafeRange = 200f;

    /// <summary>How long a reactor that shut down leaves the ship dead.</summary>
    [DataField]
    public TimeSpan ScramTime = TimeSpan.FromSeconds(45);

    /// <summary>What a reactor that shut down takes from the ship meanwhile.</summary>
    [DataField]
    public WGShipTuning Scram = new();

    /// <summary>Played to the crew as the heat passes the fault mark.</summary>
    [DataField]
    public SoundSpecifier? WarningSound;

    /// <summary>Played to the crew as the reactor goes critical.</summary>
    [DataField]
    public SoundSpecifier? CriticalSound;
}

/// <summary>On a ship whose redline reactor is about to blow, so every radar that can see it shows the warning.</summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGShipReactorCriticalComponent : Component;

/// <summary>Last argument: once the module's duration ends, the ship is dead for <see cref="BurnoutTime"/>.</summary>
public sealed partial class WGLastArgumentEffect : WGShipModuleEffect
{
    /// <summary>How long the ship is dead afterwards.</summary>
    [DataField]
    public TimeSpan BurnoutTime = TimeSpan.FromSeconds(25);

    /// <summary>What the burnout takes from the ship.</summary>
    [DataField]
    public WGShipTuning Burnout = new();
}

/// <summary>Unshielded reactor: while fitted, the ship's largest generator irradiates it, worse the hotter it runs.</summary>
public sealed partial class WGUnshieldedReactorEffect : WGShipModuleEffect
{
    /// <summary>The radiation source put at the generator.</summary>
    [DataField]
    public EntProtoId Source = "WGUnshieldedReactorSource";

    /// <summary>Rads per second at the source on a cold ship.</summary>
    [DataField]
    public float ColdIntensity = 0.6f;

    /// <summary>Rads per second at the source at full heat.</summary>
    [DataField]
    public float HotIntensity = 4f;
}

/// <summary>Burn the hull: heat the ship can't hold melts its walls and starts fires aboard.</summary>
public sealed partial class WGBurnTheHullEffect : WGShipModuleEffect
{
    /// <summary>Excess heat that makes one burn.</summary>
    [DataField]
    public float HeatPerBurn = 400f;

    /// <summary>Damage one burn does to the wall it hits.</summary>
    [DataField]
    public float WallDamage = 160f;

    /// <summary>Most places burnt in one pass; more heat than that burns each of them harder.</summary>
    [DataField]
    public int MaxBurns = 6;

    /// <summary>Chance a burn starts a fire aboard.</summary>
    [DataField]
    public float FireChance = 0.4f;

    /// <summary>Played on the hull as it burns.</summary>
    [DataField]
    public SoundSpecifier? BurnSound;
}
