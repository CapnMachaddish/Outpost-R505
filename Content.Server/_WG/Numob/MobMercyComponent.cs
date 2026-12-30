using Content.Shared.Whitelist;

namespace Content.Server._WG.Numob;

/// <summary>
/// Makes a calm mob treat its downed foes like downed allies and then leave them alone, until they attack again.
/// </summary>
[RegisterComponent]
public sealed partial class MobMercyComponent : Component
{
    /// <summary>The mob cuffs a living foe before it heals it.</summary>
    [DataField]
    public bool Arrest;

    /// <summary>The mob takes the weapons off a foe before it heals it.</summary>
    [DataField]
    public bool Disarm;

    /// <summary>Which foes the mob has mercy on.</summary>
    [DataField]
    public EntityWhitelist Foes = new() { Components = new[] { "HumanoidAppearance" } };

    /// <summary>What counts as a weapon to take.</summary>
    [DataField]
    public EntityWhitelist Weapons = new() { Components = new[] { "Gun", "ExplodeOnTrigger" } };

    /// <summary>A melee weapon that deals at least this much is a weapon to take too. 0 leaves melee weapons.</summary>
    [DataField]
    public float MinMeleeDamage = 10f;

    /// <summary>A weapon lying this close to the foe is taken too. 0 leaves what lies on the floor.</summary>
    [DataField]
    public float LooseRange = 1f;

    /// <summary>What the mob cuffs a foe with.</summary>
    [DataField]
    public EntityWhitelist Cuffs = new() { Components = new[] { "Handcuff" } };

    /// <summary>How far the mob looks for a downed foe to disarm or cuff.</summary>
    [DataField]
    public float Range = 12f;

    /// <summary>Time between two such looks.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>The shortest time one weapon takes to come off a foe.</summary>
    [DataField]
    public TimeSpan TakeInterval = TimeSpan.FromSeconds(1);

    /// <summary>Tries to cuff one foe before the mob gives up on it.</summary>
    [DataField]
    public int CuffTries = 3;

    /// <summary>Starts for one foe that never reach it before the mob gives up on it.</summary>
    [DataField]
    public int SeekTries = 3;

    /// <summary>Starts closer together than this count as one.</summary>
    [DataField]
    public TimeSpan SeekGap = TimeSpan.FromSeconds(3);

    /// <summary>How long the mob leaves a foe it gave up on.</summary>
    [DataField]
    public TimeSpan GiveUpTime = TimeSpan.FromSeconds(60);

    /// <summary>Time between two looks for an armoury to bring taken weapons to.</summary>
    [DataField]
    public TimeSpan StashInterval = TimeSpan.FromSeconds(10);

    /// <summary>The downed foe the mob means to disarm or cuff, and the cuffs for it.</summary>
    [ViewVariables]
    public EntityUid? Foe;

    [ViewVariables]
    public EntityUid? CuffItem;

    /// <summary>The weapon being taken off the foe, and when it comes off.</summary>
    [ViewVariables]
    public EntityUid? Pending;

    public TimeSpan NextTake;

    /// <summary>Tries to cuff the current foe so far.</summary>
    public int Tries;

    public TimeSpan NextCheck;
    public TimeSpan NextStash;

    /// <summary>The foe the mob last set out for, and how many times in a row.</summary>
    public EntityUid? Seeking;
    public int SeekCount;
    public TimeSpan LastSeek;

    /// <summary>Weapons the mob took off foes and still carries.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Taken = new();

    /// <summary>The armoury the mob brings them to.</summary>
    [ViewVariables]
    public EntityUid? Armoury;

    /// <summary>Weapons no bag took, left on the floor and not picked up again.</summary>
    public HashSet<EntityUid> Left = new();

    /// <summary>Foes and armouries the mob gave up on, and until when.</summary>
    public Dictionary<EntityUid, TimeSpan> GaveUp = new();
}
