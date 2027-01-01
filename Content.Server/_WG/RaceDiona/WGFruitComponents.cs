using Content.Server.Botany;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can swallow a seed and bear its fruit.</summary>
[RegisterComponent, Access(typeof(WGFruitSystem))]
public sealed partial class WGFruitBearerComponent : Component
{
    /// <summary>The only seeds that take. Plain food crops, with no drug, poison or rare one among them.</summary>
    [DataField]
    public List<ProtoId<SeedPrototype>> Crops = new();

    /// <summary>How long a graft needs in bright light, with food and water to spare.</summary>
    [DataField]
    public TimeSpan GrowTime = TimeSpan.FromMinutes(20);

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(10);

    /// <summary>What a whole crop costs, spread over the time it grows. A full stomach is 200, and full of water is 600.</summary>
    [DataField]
    public float HungerCost = 66f;

    [DataField]
    public float ThirstCost = 120f;

    /// <summary>It stops growing rather than starve or parch its bearer past these.</summary>
    [DataField]
    public float HungerFloor = 50f;

    [DataField]
    public float ThirstFloor = 150f;

    [DataField]
    public int MinFruit = 2;

    [DataField]
    public int MaxFruit = 3;

    [DataField]
    public TimeSpan PickTime = TimeSpan.FromSeconds(2);

    /// <summary>Whether others may pick, and the player who said so. It doesn't hold for anyone else in this body.</summary>
    [ViewVariables]
    public bool Shared;

    [ViewVariables]
    public NetUserId? SharedBy;
}

/// <summary>A seed that has taken hold in a Diona's branches, until its last fruit is picked.</summary>
[RegisterComponent, Access(typeof(WGFruitSystem))]
public sealed partial class WGGraftComponent : Component
{
    [DataField]
    public ProtoId<SeedPrototype> Crop;

    /// <summary>How long it has grown so far. Only time in the light counts.</summary>
    [DataField]
    public TimeSpan Grown;

    /// <summary>Ripe fruit left to pick.</summary>
    [DataField]
    public int Ripe;

    [ViewVariables]
    public TimeSpan NextGrow;

    /// <summary>Why it isn't growing, as the name of a string, or null while it does.</summary>
    [ViewVariables]
    public string? Stalled;
}

/// <summary>Fruit a Diona bore, or a slice of it. It is food and nothing else: no seeds come out of it, and nobody pays for it.</summary>
[RegisterComponent]
public sealed partial class WGBorneFruitComponent : Component;
