namespace Content.Server._WG.Numob;

/// <summary>Settings and state for how a mob picks cover, fire and clear points.</summary>
[RegisterComponent]
public sealed partial class MobCoverComponent : Component
{
    /// <summary>Takes cover when the gun is empty with no reload, or when reloading needs cover.</summary>
    [DataField]
    public bool WhenGunEmpty = true;

    /// <summary>Tile radius searched for cover.</summary>
    [DataField]
    public int Radius = 7;

    /// <summary>Most candidate tiles checked for line of sight per cover search.</summary>
    [DataField]
    public int Rays = 160;

    /// <summary>
    /// Candidates hidden from the main threat after which a search checks no more sight lines, or 0 to check up to
    /// <see cref="Rays"/>. The best of those found are what the search paths to.
    /// </summary>
    [DataField]
    public int EnoughHidden = 8;

    /// <summary>Sideways offset that must also be out of sight for a point to count as hidden.</summary>
    [DataField]
    public float Margin = 0.35f;

    /// <summary>Most paths requested per search.</summary>
    [DataField]
    public int MaxPaths = 3;

    /// <summary>Closest a picked point may be to the hostile.</summary>
    [DataField]
    public float MinThreatDistance = 4f;

    /// <summary>How much closer to the hostile a cover point may be than the mob is.</summary>
    [DataField]
    public float MaxAdvance = 2f;

    /// <summary>Most candidate tiles checked for line of sight per fire point search.</summary>
    [DataField]
    public int FireRays = 64;

    /// <summary>Tile step for fire point searches.</summary>
    [DataField]
    public int FireStride = 2;

    /// <summary>Wait between fire point searches.</summary>
    [DataField]
    public TimeSpan FireCooldown = TimeSpan.FromSeconds(0.5);

    /// <summary>Wait before the next fire point search after one finds nothing.</summary>
    [DataField]
    public TimeSpan FireFailCooldown = TimeSpan.FromSeconds(2);

    /// <summary>Fire point search width beyond MinThreatDistance when the mob has no engage range or no gun.</summary>
    [DataField]
    public float FireBand = 6f;

    /// <summary>How long a picked tile stays reserved against other mobs.</summary>
    [DataField]
    public TimeSpan ClaimTime = TimeSpan.FromSeconds(6);

    /// <summary>Wait between cover and flank point searches.</summary>
    [DataField]
    public TimeSpan SearchCooldown = TimeSpan.FromSeconds(1.5);

    /// <summary>How long after a search finds no cover the mob stops seeking it.</summary>
    [DataField]
    public TimeSpan NoCoverHold = TimeSpan.FromSeconds(5);

    /// <summary>A mob with no gun charges a gunman closer than this, and takes cover only from one farther.</summary>
    [DataField]
    public float ChargeDistance = 6f;

    /// <summary>Distance from an ally or claimed tile within which a point loses score.</summary>
    [DataField]
    public float SpreadRadius = 2f;

    /// <summary>Score lost per ally or claimed tile within <see cref="SpreadRadius"/>.</summary>
    [DataField]
    public float SpreadWeight = 2f;

    /// <summary>Radius multiplier for the second cover search when the first finds nothing.</summary>
    [DataField]
    public float FallbackScale = 1.5f;

    /// <summary>How long a death keeps its area dangerous.</summary>
    [DataField]
    public TimeSpan DangerMemory = TimeSpan.FromSeconds(60);

    /// <summary>Score lost per recent death in a point's area.</summary>
    [DataField]
    public float DangerWeight = 3f;

    /// <summary>Score lost for a point inside an ally's line of fire.</summary>
    [DataField]
    public float FireLineWeight = 3f;

    /// <summary>Distance from an ally's line of fire that counts as inside it.</summary>
    [DataField]
    public float FireLineClearance = 0.9f;

    /// <summary>Score lost per crossing of an ally's line of fire on the way to a point.</summary>
    [DataField]
    public float PathFireLineWeight = 2f;

    /// <summary>Most score a point may lose, path included, and still be picked.</summary>
    [DataField]
    public float MaxMoveCost = 12f;

    /// <summary>Wait between clear point searches.</summary>
    [DataField]
    public TimeSpan ClearCooldown = TimeSpan.FromSeconds(3);

    /// <summary>Score added to a clear point with cover beside it.</summary>
    [DataField]
    public float ClearCoverBonus = 3f;

    /// <summary>Closest the path to a clear point may come to the hostile.</summary>
    [DataField]
    public float ClearPathDistance = 1.5f;

    /// <summary>Damage share above which a mob with its shot blocked takes cover.</summary>
    [DataField]
    public float BlockedCoverHurt = 0.35f;

    /// <summary>Suppression above which a mob with its shot blocked takes cover.</summary>
    [DataField]
    public float BlockedCoverSuppression = 0.05f;

    /// <summary>The mob stops seeking cover until this time, after a search found none.</summary>
    [ViewVariables]
    public TimeSpan NoCoverUntil;

    /// <summary>Ducks into cover when an armed hostile is seen.</summary>
    [DataField]
    public bool WhenThreatHasGun = true;

    /// <summary>Duck on first contact as well as between bursts.</summary>
    [DataField]
    public bool DuckOnSight = true;

    /// <summary>Shortest duck in seconds.</summary>
    [DataField]
    public float DuckMin = 1.5f;

    /// <summary>Longest duck in seconds.</summary>
    [DataField]
    public float DuckMax = 3f;

    /// <summary>Chance to duck again each time the mob's aim pauses.</summary>
    [DataField]
    public float DuckChance = 1f;

    /// <summary>Most other armed hostiles a cover point must also hide from.</summary>
    [DataField]
    public int MaxThreats = 2;

    /// <summary>Side size ratio over the hostiles at which the mob ducks less.</summary>
    [DataField]
    public float PushRatio = 3f;

    /// <summary>Duck chance multiplier once <see cref="PushRatio"/> is reached.</summary>
    [DataField]
    public float PushDuckScale = 0.5f;

    /// <summary>Score added to the last picked point, so a new point has to be clearly better to replace it.</summary>
    [DataField]
    public float KeepBonus = 3f;

    /// <summary>How long the last picked point keeps its bonus.</summary>
    [DataField]
    public TimeSpan KeepTime = TimeSpan.FromSeconds(6);

    /// <summary>Earliest time of the next cover search.</summary>
    [ViewVariables]
    public TimeSpan NextSearch;

    /// <summary>Grid of the last picked point.</summary>
    [ViewVariables]
    public EntityUid? LastPickGrid;

    /// <summary>Tile of the last picked point.</summary>
    [ViewVariables]
    public Vector2i LastPickTile;

    /// <summary>What the last picked point was for.</summary>
    [ViewVariables]
    public CoverPointMode LastPickMode;

    /// <summary>When the last point was picked.</summary>
    [ViewVariables]
    public TimeSpan LastPickAt;

    /// <summary>Earliest time of the next fire point search.</summary>
    [ViewVariables]
    public TimeSpan NextFireSearch;

    /// <summary>Earliest time of the next clear point search.</summary>
    [ViewVariables]
    public TimeSpan NextClearSearch;

    /// <summary>The mob ducks into cover until this time.</summary>
    [ViewVariables]
    public TimeSpan DuckUntil;

    /// <summary>
    /// After a wait in cover ends on a clear shot, the mob takes that shot for this long before cover is asked for
    /// again, so leaving cover to fire is a commitment and not a plan that restarts every tick.
    /// </summary>
    [DataField]
    public TimeSpan FireWindow = TimeSpan.FromSeconds(3);

    /// <summary>End of the current fire window (<see cref="FireWindow"/>).</summary>
    [ViewVariables]
    public TimeSpan FireUntil;

    /// <summary>The armed hostile the last duck was rolled for.</summary>
    [ViewVariables]
    public EntityUid? GunSeenOn;

    /// <summary>The aim pause the last duck was rolled for, so each new pause rolls once.</summary>
    [ViewVariables]
    public TimeSpan LastPause;

    /// <summary>How long a point the mob found no way to is left out of its picks.</summary>
    [DataField]
    public TimeSpan RefuseTime = TimeSpan.FromSeconds(20);

    /// <summary>How many such points are kept before the list is emptied.</summary>
    [DataField]
    public int MaxRefused = 16;

    /// <summary>Points the mob found no way to, and until when each is left out.</summary>
    [ViewVariables]
    public Dictionary<Vector2i, TimeSpan> Refused = new();
}
