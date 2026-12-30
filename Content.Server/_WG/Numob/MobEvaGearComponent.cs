using System.Numerics;

namespace Content.Server._WG.Numob;

/// <summary>A piece of gear a crewman wears to live and move where the ship has lost its air or gravity.</summary>
public enum MobEvaPiece : byte
{
    Suit,
    Helmet,
    Mask,
    Tank,
    Magboots,
    Jetpack,
}

/// <summary>
/// Lets a mob fetch and wear the pressure gear on its home grid, fly a jetpack across open space and put the gear
/// back after. Its air is <see cref="MobEvaComponent"/>'s. See <see cref="MobEvaGearSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class MobEvaGearComponent : Component
{
    /// <summary>The pieces it wants, in the order it puts them on.</summary>
    [DataField]
    public List<MobEvaPiece> Pieces = new()
    {
        MobEvaPiece.Suit,
        MobEvaPiece.Helmet,
        MobEvaPiece.Mask,
        MobEvaPiece.Tank,
        MobEvaPiece.Magboots,
        MobEvaPiece.Jetpack,
    };

    /// <summary>The slots each piece may be worn in, tried in order.</summary>
    [DataField]
    public Dictionary<MobEvaPiece, List<string>> Slots = new()
    {
        { MobEvaPiece.Suit, new() { "outerClothing" } },
        { MobEvaPiece.Helmet, new() { "head" } },
        { MobEvaPiece.Mask, new() { "mask" } },
        { MobEvaPiece.Tank, new() { "suitstorage", "belt", "pocket1", "pocket2" } },
        { MobEvaPiece.Magboots, new() { "shoes" } },
        { MobEvaPiece.Jetpack, new() { "back", "suitstorage" } },
    };

    /// <summary>
    /// The pieces that take the place of what is already worn in their slot. The rest need an empty slot.
    /// </summary>
    [DataField]
    public HashSet<MobEvaPiece> Displaces = new()
    {
        MobEvaPiece.Suit,
        MobEvaPiece.Helmet,
        MobEvaPiece.Mask,
        MobEvaPiece.Magboots,
    };

    /// <summary>
    /// The pieces that move what is worn in their slot into the crewman's hand, such as the rifle where the tank goes.
    /// </summary>
    [DataField]
    public HashSet<MobEvaPiece> ToHand = new() { MobEvaPiece.Tank };

    /// <summary>
    /// The pieces only a crewman in a suit fetches, so a ship's few kits end up whole on a few crewmen and not spread
    /// one piece each over the crew.
    /// </summary>
    [DataField]
    public HashSet<MobEvaPiece> AfterSuit = new()
    {
        MobEvaPiece.Helmet,
        MobEvaPiece.Tank,
        MobEvaPiece.Magboots,
        MobEvaPiece.Jetpack,
    };

    /// <summary>
    /// The pieces that only help a mob that floats, fetched only with no gravity where it stands or at home, or to go
    /// after a hostile off the grid. Bad air under gravity calls for none of them.
    /// </summary>
    [DataField]
    public HashSet<MobEvaPiece> FloatOnly = new() { MobEvaPiece.Magboots, MobEvaPiece.Jetpack };

    /// <summary>
    /// The pieces the mob wears whenever its home grid has one free, with no danger needed and no suit first, and
    /// never puts back.
    /// </summary>
    [DataField]
    public HashSet<MobEvaPiece> Keeps = new();

    /// <summary>The low pressure protection a suit or helmet needs to count.</summary>
    [DataField]
    public float MinProtection = 100f;

    /// <summary>Other gases, in kPa, the air may hold and still count as breathable.</summary>
    [DataField]
    public float Contaminants = 1f;

    /// <summary>Dresses when the air on its tile or the next tile of its path is bad.</summary>
    [DataField]
    public bool DressOnBadAir = true;

    /// <summary>
    /// Dresses when its hostile is off any grid or on a grid it cannot walk to.
    /// </summary>
    [DataField]
    public bool DressOnHostileAway = true;

    /// <summary>
    /// Seconds the mob goes on wanting gear after bad air on its way stopped it, such as a repairman short of a
    /// breach, so it fetches a suit and can go on.
    /// </summary>
    [DataField]
    public float AheadTime = 30f;

    /// <summary>Until when bad air that stopped the mob on its way counts as a reason to dress.</summary>
    [ViewVariables]
    public TimeSpan AheadUntil;

    /// <summary>
    /// Dresses when the air at its leash home, such as a crewman's post, is bad, so it can go back there.
    /// </summary>
    [DataField]
    public bool DressOnBadHome = true;

    /// <summary>How near such a hostile has to be, in tiles, for the mob to dress for it. 0 for any distance.</summary>
    [DataField]
    public float AwayRange;

    /// <summary>Drift speed in open space above which the jetpack is switched on to stop it.</summary>
    [DataField]
    public float JetDriftSpeed = 0.5f;

    /// <summary>Drift speed down to which a brake that has started goes on.</summary>
    [DataField]
    public float JetStopSpeed = 0.1f;

    /// <summary>Speed in open space under which a mob in range of where it flies to has arrived.</summary>
    [DataField]
    public float ArriveSpeed = 1f;

    /// <summary>The mob is braking its drift, which keeps the jetpack on.</summary>
    [ViewVariables]
    public bool Braking;

    /// <summary>The drift the brake in progress started against.</summary>
    public Vector2 BrakeDrift;

    /// <summary>Off any grid the mob's moves go straight at their target, since a path needs a floor.</summary>
    [DataField]
    public bool FliesStraight = true;

    /// <summary>Seconds between two searches that found nothing.</summary>
    [DataField]
    public float SearchCooldown = 5f;

    /// <summary>Seconds the ship's list of gear is kept before it is read again.</summary>
    [DataField]
    public float GearRefresh = 20f;

    /// <summary>Seconds a piece stays reserved for the crewman walking to it.</summary>
    [DataField]
    public float ClaimTime = 30f;

    /// <summary>Seconds a crewman leaves a piece alone after its walk to it failed.</summary>
    [DataField]
    public float FetchFailWait = 60f;

    /// <summary>Seconds between checks of its magboots and jetpack.</summary>
    [DataField]
    public float ToggleInterval = 1f;

    /// <summary>Puts gear taken from storage back once the ship is safe.</summary>
    [DataField]
    public bool ReturnGear = true;

    /// <summary>Seconds the ship has to stay safe before gear goes back.</summary>
    [DataField]
    public float ReturnDelay = 60f;

    /// <summary>Gear it took, with the storage it came from.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, EntityUid> Taken = new();

    /// <summary>What it took off to make room, with the slot it came from.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, string> Dropped = new();

    [ViewVariables]
    public TimeSpan NextSearch;

    [ViewVariables]
    public TimeSpan NextToggle;

    /// <summary>When it last had a reason to be dressed.</summary>
    [ViewVariables]
    public TimeSpan LastWanted;
}
