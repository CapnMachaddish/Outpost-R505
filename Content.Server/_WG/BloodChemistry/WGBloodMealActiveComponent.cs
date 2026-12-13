using Content.Shared._WG.BloodChemistry;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry;

/// <summary>The blood meal whose boon or cost is running on a drinker, with when each starts and ends.</summary>
[RegisterComponent, Access(typeof(WGBloodMealSystem))]
public sealed partial class WGBloodMealActiveComponent : Component
{
    [ViewVariables]
    public ProtoId<WGBloodMealPrototype> Meal;

    [ViewVariables]
    public TimeSpan BoonEnd;

    /// <summary>When the cost starts: at once, or when the boon ends for a meal whose cost follows it.</summary>
    [ViewVariables]
    public TimeSpan CostStart;

    [ViewVariables]
    public TimeSpan CostEnd;

    /// <summary>Whether the boon's components have been granted and not yet taken back.</summary>
    [ViewVariables]
    public bool BoonRunning;

    /// <summary>Whether the cost's components have been granted and not yet taken back.</summary>
    [ViewVariables]
    public bool CostRunning;

    /// <summary>Component types the boon added, which it removes when it ends.</summary>
    [ViewVariables]
    public List<Type> BoonGranted = new();

    /// <summary>Component types the cost added, which it removes when it ends.</summary>
    [ViewVariables]
    public List<Type> CostGranted = new();

    [ViewVariables]
    public TimeSpan NextTick;
}
