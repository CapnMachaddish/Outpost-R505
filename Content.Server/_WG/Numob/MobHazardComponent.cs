using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Lets a mob see hazard tiles, stay off them and get away from what hurts it.</summary>
[RegisterComponent]
public sealed partial class MobHazardComponent : Component
{
    /// <summary>The hazard entities this mob avoids.</summary>
    [DataField]
    public ProtoId<MobHazardSetPrototype> Set = "Default";

    /// <summary>
    /// Damage types with no attacker that count as hurt from the tile. A burning mob's own heat follows it and marks
    /// no tile; cold follows the mob as well.
    /// </summary>
    [DataField]
    public List<ProtoId<DamageTypePrototype>> HurtTypes = new() { "Shock", "Caustic", "Radiation", "Heat" };

    /// <summary>Tiles round a fire that are a hazard to a mob already burning, so it leaves the fire before rolling.</summary>
    [DataField]
    public int FireClearance = 2;

    /// <summary>
    /// Escapes in a row that find no way out, with no hurt in between, before the mob stops taking its ground for a
    /// hazard for <see cref="AreaIgnore"/>.
    /// </summary>
    [DataField]
    public int EscapeFailLimit = 5;

    /// <summary>How long after the last failed escape the count of them starts over.</summary>
    [DataField]
    public TimeSpan EscapeFailWindow = TimeSpan.FromSeconds(60);

    /// <summary>Whether the mob knows a primed explosive for what it is and gets out of its reach.</summary>
    [DataField]
    public bool Explosives;

    /// <summary>How far from a primed explosive that lies loose the mob counts tiles as hazards.</summary>
    [DataField]
    public float BlastRange = 3.5f;

    /// <summary>Seconds a mob keeps escaping after it was last hurt by its surroundings.</summary>
    [DataField]
    public TimeSpan HurtMemory = TimeSpan.FromSeconds(2);

    /// <summary>Most tiles searched outward when looking for a safe one.</summary>
    [DataField]
    public int EscapeRange = 8;

    /// <summary>Tiles the mob puts between itself and a spot where something it cannot see hurt it.</summary>
    [DataField]
    public float HurtClearance = 3f;

    /// <summary>The wait before the mob looks for a way out again after it found none.</summary>
    [DataField]
    public TimeSpan EscapeRetry = TimeSpan.FromSeconds(3);

    /// <summary>Different tiles hurt within <see cref="AreaWindow"/> that show the hurt follows the mob.</summary>
    [DataField]
    public int AreaTiles = 3;

    /// <summary>Window for <see cref="AreaTiles"/>.</summary>
    [DataField]
    public TimeSpan AreaWindow = TimeSpan.FromSeconds(10);

    /// <summary>How long the mob stops learning and escaping once the hurt follows it.</summary>
    [DataField]
    public TimeSpan AreaIgnore = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether a hit from an attacker off the mob's grid, such as another ship's guns, marks the tiles round it as
    /// under fire for every mob that avoids hazards.
    /// </summary>
    [DataField]
    public bool LearnsGunfire;

    /// <summary>Tiles round the hit that count as under fire with it.</summary>
    [DataField]
    public int GunfireRadius = 1;

    /// <summary>How long after the last hit a tile still counts as under fire.</summary>
    [DataField]
    public TimeSpan GunfireMemory = TimeSpan.FromSeconds(20);

    /// <summary>Until when the mob counts as hurt by its surroundings.</summary>
    [ViewVariables]
    public TimeSpan HurtUntil;

    /// <summary>Until when hurt is ignored, because it came on tile after tile.</summary>
    [ViewVariables]
    public TimeSpan AreaHurtUntil;

    /// <summary>Failed escapes in a row with no hurt in between.</summary>
    [ViewVariables]
    public int EscapeFails;

    /// <summary>When the last escape failed.</summary>
    [ViewVariables]
    public TimeSpan EscapeFailedAt;

    /// <summary>Until when the mob takes no hazard on its own ground, only hurt, as a reason to escape.</summary>
    [ViewVariables]
    public TimeSpan GroundIgnoreUntil;

    /// <summary>Tiles the mob was recently hurt on, newest last.</summary>
    [ViewVariables]
    public List<(EntityUid Grid, Vector2i Tile, TimeSpan At)> RecentHurt = new();
}
