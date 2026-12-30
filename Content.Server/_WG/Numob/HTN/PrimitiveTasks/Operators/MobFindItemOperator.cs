using Content.Server.NPC;
using Content.Shared.Whitelist;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Search hands, storage or the floor for a matching item.</summary>
public sealed partial class MobFindItemOperator : MobFindItemBaseOperator, INumobRequirements
{
    private MobBarkSystem _bark = default!;

    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();

    /// <summary>Where to look. The floor needs <see cref="MobItemUseComponent"/>.</summary>
    [DataField]
    public MobItemSources Sources = MobItemSources.All;

    /// <summary>Above zero, skips any gun and any melee weapon with less total damage than this.</summary>
    [DataField]
    public float MinMeleeDamage;

    /// <summary>Skips items that would not do for their use, such as an empty hypospray. Off for rubbish.</summary>
    [DataField]
    public bool CheckUse = true;

    /// <summary>
    /// The item treats the mob itself. Finding none, or failing to fetch it, marks the mob as unable to help itself,
    /// so allies may treat it while it is still on its feet.
    /// </summary>
    [DataField]
    public bool SelfCare;

    /// <summary>Bark the mob gives when the task starts.</summary>
    [DataField]
    public MobBarkKind? Bark;

    public void GetRequirements(List<Type> required)
    {
        if ((Sources & MobItemSources.Ground) != 0)
            required.Add(typeof(MobItemUseComponent));
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _bark = sysManager.GetEntitySystem<MobBarkSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (Bark is { } bark)
            _bark.TryBark(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), bark);
    }

    protected override bool TryFind(EntityUid owner, out EntityUid item)
    {
        var query = new MobItemQuery(Whitelist, Sources, MinMeleeDamage, CheckUse);
        if (Items.TryFindItem(owner, query, out item))
            return true;

        if ((Sources & ~MobItemSources.Held) != 0 && EntManager.TryGetComponent<MobItemUseComponent>(owner, out var use))
            HoldRetry(owner, use.Cooldown);
        FetchFailed(owner);
        return false;
    }

    protected override void FetchFailed(EntityUid owner)
    {
        if (SelfCare)
            Items.SelfCareFailed(owner);
    }
}
