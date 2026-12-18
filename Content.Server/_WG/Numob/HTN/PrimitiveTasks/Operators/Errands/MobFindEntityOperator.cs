using Content.Server.NPC;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Where a thing a mob looks for has to be.</summary>
public enum MobFindPlacement : byte
{
    Any,

    /// <summary>Lying loose: not fixed down and not in a bag, a hand or a container.</summary>
    Loose,

    /// <summary>Fixed down, as a machine or a piece of furniture is.</summary>
    Anchored,
}

/// <summary>Find the nearest available object matching the filter.</summary>
[NumobRequires]
public sealed partial class MobFindEntityOperator : MobFindOperator
{
    [Dependency] private IComponentFactory _factory = default!;
    private SharedContainerSystem _containers = default!;
    private EntityWhitelistSystem _whitelist = default!;

    private readonly HashSet<Entity<IComponent>> _withComponent = new();
    private readonly HashSet<EntityUid> _near = new();

    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();

    /// <summary>Things that pass this are left out.</summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    [DataField]
    public MobFindPlacement Placement = MobFindPlacement.Any;

    /// <summary>
    /// How long every mob leaves the thing alone when a step of the plan fails with it still lying where it was, so
    /// one that can't be reached or taken isn't gone for again at once. A plan cut off by a fight or a command
    /// rejects nothing.
    /// </summary>
    [DataField]
    public TimeSpan Reject;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _containers = sysManager.GetEntitySystem<SharedContainerSystem>();
        _whitelist = sysManager.GetEntitySystem<EntityWhitelistSystem>();
    }

    protected override IEnumerable<EntityUid> Candidates(EntityUid owner, TransformComponent xform, MapCoordinates origin)
    {
        if (SameGrid && xform.GridUid == null)
            yield break;

        // Planning runs one find at a time, so the sets are reused; the base checks distance, grid and claims.
        var flags = FlagsFor(Placement);

        // A whitelist every match of which has one component: only the things in range that have it are looked at.
        if (Whitelist.Components is { Length: > 0 } names && OnlyComponent(names)
            && _factory.TryGetRegistration(names[0], out var registration))
        {
            _withComponent.Clear();
            Lookup.GetEntitiesInRange(registration.Type, origin, SearchRadius, _withComponent, flags);
            foreach (var (uid, _) in _withComponent)
            {
                yield return uid;
            }

            yield break;
        }

        _near.Clear();
        Lookup.GetEntitiesInRange(origin.MapId, origin.Position, SearchRadius, _near, flags);
        foreach (var uid in _near)
        {
            yield return uid;
        }
    }

    /// <summary>
    /// Whether everything the whitelist passes has its first component: it names all it needs, or names one
    /// component and nothing else it would match on.
    /// </summary>
    private bool OnlyComponent(string[] names)
    {
        // Sizes match on their own, whatever RequireAll says.
        if (Whitelist.Sizes is { Count: > 0 })
            return false;

        return Whitelist.RequireAll
            || names.Length == 1 && Whitelist.Tags is not { Count: > 0 } && Whitelist.MindRoles is not { Length: > 0 };
    }

    protected override bool Accept(EntityUid owner, EntityUid candidate, TransformComponent xform)
    {
        if (!_whitelist.IsValid(Whitelist, candidate) || _whitelist.IsWhitelistPass(Blacklist, candidate))
            return false;

        return Placement switch
        {
            MobFindPlacement.Loose => !xform.Anchored && !_containers.IsEntityInContainer(candidate),
            MobFindPlacement.Anchored => xform.Anchored,
            _ => true,
        };
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        // Before the base drops the key.
        if (Reject > TimeSpan.Zero && PlanFailed(blackboard)
            && blackboard.TryGetValue<EntityUid>(Key, out var target, EntManager)
            && !Errands.ClaimedByOther(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), target)
            && EntManager.TryGetComponent<TransformComponent>(target, out var xform)
            && !xform.Anchored && !_containers.IsEntityInContainer(target))
            Errands.Reject(target, Reject);

        base.PlanShutdown(blackboard);
    }
}
