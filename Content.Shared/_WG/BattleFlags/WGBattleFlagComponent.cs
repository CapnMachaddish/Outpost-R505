using System.Numerics;
using Content.Shared._Mono.Company;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.BattleFlags;

/// <summary>
/// A faction's colours. Raised, by one of its own carrying it or planted in the ground, it steadies its side nearby.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGBattleFlagComponent : Component
{
    /// <summary>The companies that rally to the flag, and whose members may raise it.</summary>
    [DataField(required: true)]
    public List<ProtoId<CompanyPrototype>> Companies = new();

    /// <summary>How far the flag reaches, in tiles.</summary>
    [DataField]
    public float Range = 7f;

    /// <summary>What stamina damage is multiplied by under the flag.</summary>
    [DataField]
    public float StaminaCoefficient = 0.75f;

    /// <summary>Pain suppressed under the flag.</summary>
    [DataField]
    public float PainSuppression = 25f;

    /// <summary>What walking and sprinting speed is multiplied by under the flag.</summary>
    [DataField]
    public float SpeedModifier = 1f;

    /// <summary>What the time of timed actions (reloading, treating, building) is multiplied by under the flag.</summary>
    [DataField]
    public float DoAfterMultiplier = 1f;

    /// <summary>Seconds to plant the flag.</summary>
    [DataField]
    public float PlantDelay = 2f;

    /// <summary>Seconds a flag set down from the hands stands planted before it steadies anyone.</summary>
    [DataField]
    public float PlantCooldown = 20f;

    /// <summary>When a planted flag takes hold.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ActiveAt;

    /// <summary>Whether the last sweep found the flag raised, to tell its side when that changes.</summary>
    [ViewVariables]
    public bool WasRaised;

    /// <summary>Whether the flag stands planted in the ground.</summary>
    [DataField, AutoNetworkedField]
    public bool Planted;

    /// <summary>The cloth texture, hoist on its left edge.</summary>
    [DataField(required: true)]
    public ResPath Cloth;

    /// <summary>The staff texture, butt at its bottom edge.</summary>
    [DataField]
    public ResPath Pole = new("/Textures/_WG/BattleFlags/pole.png");

    /// <summary>The cloth's length and drop, in tiles.</summary>
    [DataField]
    public Vector2 ClothSize = new(0.75f, 0.5f);

    /// <summary>The staff's width and height, in tiles.</summary>
    [DataField]
    public Vector2 PoleSize = new(0.15625f, 1.625f);
}

/// <summary>A body standing under its side's raised flag. Kept up by the flag and lost soon after leaving it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGUnderColoursComponent : Component
{
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    /// <summary>What stamina damage is multiplied by until then.</summary>
    [DataField, AutoNetworkedField]
    public float StaminaCoefficient = 1f;

    /// <summary>What walking and sprinting speed is multiplied by until then.</summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 1f;

    /// <summary>What the time of timed actions is multiplied by until then.</summary>
    [DataField, AutoNetworkedField]
    public float DoAfterMultiplier = 1f;
}

[Serializable, NetSerializable]
public enum WGBattleFlagVisuals : byte
{
    Planted,
}

[Serializable, NetSerializable]
public sealed partial class WGBattleFlagPlantDoAfterEvent : SimpleDoAfterEvent;
