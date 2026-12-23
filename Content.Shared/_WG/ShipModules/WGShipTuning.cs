namespace Content.Shared._WG.ShipModules;

/// <summary>
/// What a ship module changes about its ship while it is on. Factors multiply with those of the ship's other modules;
/// the defaults change nothing.
/// </summary>
[DataDefinition]
public sealed partial class WGShipTuning
{
    /// <summary>Multiplier on linear thrust.</summary>
    [DataField]
    public float Thrust = 1f;

    /// <summary>Multiplier on turning thrust.</summary>
    [DataField]
    public float Turn = 1f;

    /// <summary>Multiplier on the speed past which thrust falls off.</summary>
    [DataField]
    public float TopSpeed = 1f;

    /// <summary>Multiplier on damage the hull's armor, guns, hardpoints and thrusters take, blasts included.</summary>
    [DataField]
    public float DamageTaken = 1f;

    /// <summary>Multiplier on the heat the ship holds.</summary>
    [DataField]
    public float HeatCapacity = 1f;

    /// <summary>Multiplier on the heat the ship sheds, vents included.</summary>
    [DataField]
    public float Cooling = 1f;

    /// <summary>Multiplier on how fast soft heat alone cools, outside a vent.</summary>
    [DataField]
    public float SoftCooling = 1f;

    /// <summary>Heat per second added to the ship's thermal signature.</summary>
    [DataField]
    public float Signature;

    /// <summary>Multiplier on the damage of the ship's guns, shell blasts included. Missile launchers are left alone.</summary>
    [DataField]
    public float GunDamage = 1f;

    /// <summary>Multiplier on the rate of fire of the ship's guns. Missile launchers are left alone.</summary>
    [DataField]
    public float FireRate = 1f;

    /// <summary>Multiplier on the range of the ship's guns. Missile launchers are left alone.</summary>
    [DataField]
    public float GunRange = 1f;

    /// <summary>The ship's guns and launchers can't fire.</summary>
    [DataField]
    public bool GunsSilent;

    /// <summary>The ship's own shield field drops and can't rise.</summary>
    [DataField]
    public bool ShieldsDown;

    /// <summary>The crew can't vent the ship's heat.</summary>
    [DataField]
    public bool NoVent;

    /// <summary>The ship's guns keep firing, and heating it, past the mark where hot guns hold.</summary>
    [DataField]
    public bool NoHeatHold;

    /// <summary>A full ship's field doesn't overload; the heat it can't hold is lost to whatever handles it.</summary>
    [DataField]
    public bool NoOverload;

    /// <summary>Stacks another module's changes onto these.</summary>
    public void Add(WGShipTuning other)
    {
        Thrust *= other.Thrust;
        Turn *= other.Turn;
        TopSpeed *= other.TopSpeed;
        DamageTaken *= other.DamageTaken;
        HeatCapacity *= other.HeatCapacity;
        Cooling *= other.Cooling;
        SoftCooling *= other.SoftCooling;
        Signature += other.Signature;
        GunDamage *= other.GunDamage;
        FireRate *= other.FireRate;
        GunRange *= other.GunRange;
        GunsSilent |= other.GunsSilent;
        ShieldsDown |= other.ShieldsDown;
        NoVent |= other.NoVent;
        NoHeatHold |= other.NoHeatHold;
        NoOverload |= other.NoOverload;
    }
}

/// <summary>A module that does nothing but its <see cref="WGShipModulePrototype.Tuning"/>.</summary>
public sealed partial class WGShipTuningEffect : WGShipModuleEffect;

/// <summary>Modules of one family don't share a ship.</summary>
public enum WGShipModuleFamily : byte
{
    None,

    /// <summary>Extreme gains at an extreme price.</summary>
    IllAdvised,

    /// <summary>Sheds soft heat, the kind a ship's own guns make.</summary>
    SoftSink,
}
