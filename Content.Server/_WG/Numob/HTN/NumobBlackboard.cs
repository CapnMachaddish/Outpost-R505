namespace Content.Server._WG.Numob.HTN;

/// <summary>Blackboard keys numob adds to the upstream HTN planner, and the shared keys its operators read and write.</summary>
public static class NumobBlackboard
{
    /// <summary>Set while a plan shuts down because one of its own steps failed, not because a better plan cut it off.</summary>
    public const string PlanFailed = "WGPlanFailed";

    /// <summary>The last plan that ended because one of its steps failed, for the trace.</summary>
    public const string FailedPlan = "WGFailedPlan";

    /// <summary>
    /// The plan's target: the hostile a fight plan picked from the senses, which they retarget while the plan fights, or
    /// another step's pick, such as a utility query's.
    /// </summary>
    public const string Target = "Target";

    /// <summary>The mob's hostile, as its senses keep it; unlike <see cref="Target"/>, written whatever the plan.</summary>
    public const string Hostile = "WGHostile";

    /// <summary>Where <see cref="Target"/> stands.</summary>
    public const string TargetCoordinates = "TargetCoordinates";

    /// <summary>The thing an errand's find picked; apart from <see cref="Target"/>, which a fight retargets.</summary>
    public const string ErrandTarget = "ErrandTarget";

    /// <summary>Where <see cref="ErrandTarget"/> stands.</summary>
    public const string ErrandTargetCoordinates = "ErrandTargetCoordinates";

    /// <summary>The held item a step uses, eats or reloads with.</summary>
    public const string Item = "Item";

    /// <summary>Where <see cref="Item"/> stands, for the walk to it.</summary>
    public const string ItemCoordinates = "ItemCoordinates";

    /// <summary>How close to an item's take spot the walk has to end (<see cref="MobItemUseSystem.TakeRange"/>).</summary>
    public const string TakeRange = "ItemTakeRange";

    /// <summary>Upstream's arrival range for the stock move task.</summary>
    public const string MovementRange = "MovementRange";

    /// <summary>The point a point operator picked for the mob to move to.</summary>
    public const string TacticalCoordinates = "TacticalCoordinates";

    /// <summary>The angle the mob faces once at its point.</summary>
    public const string RotateTarget = "RotateTarget";

    /// <summary>The seat an errand picked.</summary>
    public const string Seat = "Seat";

    /// <summary>Where <see cref="Seat"/> stands.</summary>
    public const string SeatCoordinates = "SeatCoordinates";

    /// <summary>The vending machine an errand picked.</summary>
    public const string Vendor = "Vendor";

    /// <summary>Where <see cref="Vendor"/> stands.</summary>
    public const string VendorCoordinates = "VendorCoordinates";

    /// <summary>The prototype of the item to buy from <see cref="Vendor"/>.</summary>
    public const string VendItem = "VendItem";

    /// <summary>
    /// How near the target a melee swing may plan: a little past <c>MeleeRange</c>, since the swing's range check is
    /// strict and the walk before it stops at exactly <c>MeleeRange</c>, as on the next tile centre.
    /// </summary>
    public const string MeleeSwingRange = "MobMeleeSwingRange";

    /// <summary>A point a mob walks straight to without pathing (steering's direct move).</summary>
    public const string DirectMoveTarget = "DirectMoveTarget";

    /// <summary>The place a find picked (<c>MobFindPlaceOperator</c>), and its coordinates.</summary>
    public const string Place = "Place";

    /// <summary>The coordinates of <see cref="Place"/>.</summary>
    public const string PlaceCoordinates = "PlaceCoordinates";

    /// <summary>Upstream's sight range keys, private on NPCBlackboard.</summary>
    public const string VisionRadius = "VisionRadius";

    /// <summary>Sight range while the mob has a hostile.</summary>
    public const string AggroVisionRadius = "AggroVisionRadius";

    /// <summary>Upstream's melee reach key.</summary>
    public const string MeleeRange = "MeleeRange";

    /// <summary>Set while the debug watch follows the mob's plans.</summary>
    public const string Watch = "WGWatchPlan";

    /// <summary>The meal a worker eats, then its wrapper once eaten.</summary>
    public const string Meal = "Meal";

    /// <summary>The job filter a <c>MobJobFilterOperator</c> set for the steps after it.</summary>
    public const string JobFilter = "MobJobFilter";

    /// <summary>The job stage a job step planned for.</summary>
    public const string JobStage = "MobJobStage";

    /// <summary>The job a job step planned for.</summary>
    public const string JobStep = "MobJobStepJob";

    /// <summary>The job a job goal walk planned for.</summary>
    public const string JobGoal = "MobJobGoalJob";

    /// <summary>The job stage a job goal walk planned for.</summary>
    public const string JobGoalStage = "MobJobGoalStage";
}
