using Content.Shared._NF.Cloning;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>The time of year a Diona's body is in. One that never turned, or turned back, is in none.</summary>
[Serializable, NetSerializable]
public enum WGSeason : byte
{
    None,
    Spring,
    Summer,
    Autumn,
    Winter,
}

/// <summary>
/// A body that turns with the seasons. What a season does is always worked out from which one it is, and the body's own
/// colours are kept beside the ones it wears, so a clone or a change of shape can't make either drift.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSeasonsComponent : Component, ITransferredByCloning
{
    [DataField, AutoNetworkedField]
    public WGSeason Season;

    /// <summary>Whether a summer body stands in bright light, as of the last look.</summary>
    [DataField, AutoNetworkedField]
    public bool Sunlit;

    /// <summary>How long turning takes, standing still, and how long a season then has to be kept.</summary>
    [DataField]
    public TimeSpan TurnTime = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan KeepTime = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan CanTurnAt;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>What a body in each season stands up to. One not listed has the first set, the race's own.</summary>
    [DataField]
    public ProtoId<DamageModifierSetPrototype> OwnArmour = "Diona";

    [DataField]
    public Dictionary<WGSeason, ProtoId<DamageModifierSetPrototype>> Armour = new();

    /// <summary>The colour each season turns skin and leaves toward, and how far.</summary>
    [DataField]
    public Dictionary<WGSeason, Color> Colours = new();

    [DataField]
    public float ColourShare = 0.5f;

    [DataField]
    public float SummerSpeed = 1.1f;

    [DataField]
    public float WinterSpeed = 0.8f;

    /// <summary>The body's own colours, and the ones the season gave it. A colour changed since is left as it is.</summary>
    [DataField]
    public Color? OwnSkin;

    [DataField]
    public Color? WornSkin;

    [DataField]
    public Dictionary<string, List<Color>> OwnMarkings = new();

    [DataField]
    public Dictionary<string, List<Color>> WornMarkings = new();

    [ViewVariables]
    public TimeSpan NextLook;

    /// <summary>Food and water at the last look, to give back what standing in the summer light should not cost.</summary>
    [ViewVariables]
    public float LastHunger;

    [ViewVariables]
    public float LastThirst;
}

/// <summary>Raised on a Diona that has turned.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTurnSeasonDoAfterEvent : DoAfterEvent
{
    [DataField]
    public WGSeason Season;

    public WGTurnSeasonDoAfterEvent(WGSeason season)
    {
        Season = season;
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>Raised on a Diona in spring when someone has tapped it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTapSapDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a patient when pressed sap has set on a wound.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPressSapDoAfterEvent : SimpleDoAfterEvent;
