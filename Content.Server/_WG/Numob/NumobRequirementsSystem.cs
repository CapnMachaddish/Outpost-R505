using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// Checks numob HTN trees against the components a mob has. Every branch of a family's own root must be one the
/// family's traits can run; each that can't is logged as an error at startup and after a prototype reload.
/// </summary>
public sealed partial class NumobRequirementsSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private MobTraitSlotSystem _slots = default!;

    private readonly List<Type> _required = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded,
            after: new[] { typeof(NumobSystem), typeof(MobTraitSlotSystem) });
        // The slots may not be filled yet at startup; filling again is harmless.
        _slots.Fill();
        // MobJobSystem checks the job filters once its registry is complete.
        Report(checkJobs: false);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<MobFamilyPrototype>()
            || args.WasModified<MobTraitPrototype>()
            || args.WasModified<HTNCompoundPrototype>())
            Report();
    }

    private void Report(bool checkJobs = true)
    {
        foreach (var problem in Validate(checkJobs))
        {
            Log.Error(problem);
        }
    }

    /// <summary>A message for every branch of a family's own root that the family can never run.</summary>
    public List<string> Validate(bool checkJobs = true)
    {
        var problems = new List<string>();
        foreach (var family in _proto.EnumeratePrototypes<MobFamilyPrototype>())
        {
            if (family.Root is not { } root)
                continue;

            // A family matched by a whitelist of components can count on its members having them.
            var components = _numob.TraitComponents(family);
            components.Add("Numob");
            if (family.Whitelist?.Components is { } names)
                components.UnionWith(names);
            AddParentComponents(family, components);
            CheckRoot(root, components, problems, $"Mob family {family.ID}");
        }

        if (checkJobs)
            CheckJobs(problems);
        return problems;
    }

    /// <summary>
    /// Adds the components every member gets from its own prototype: those a family matched by parent prototypes has
    /// on each of them, since every member inherits one.
    /// </summary>
    private void AddParentComponents(MobFamilyPrototype family, HashSet<string> components)
    {
        // A family that also matches by faction or whitelist has members that inherit none of its parents.
        if (family.Factions.Count > 0 || family.Whitelist != null)
            return;

        HashSet<string>? shared = null;
        foreach (var parent in family.Parents)
        {
            if (!_proto.TryIndex<EntityPrototype>(parent, out var prototype))
                continue;

            var names = new HashSet<string>(prototype.Components.Keys);
            if (shared == null)
                shared = names;
            else
                shared.IntersectWith(names);
        }

        if (shared != null)
            components.UnionWith(shared);
    }

    /// <summary>Adds a message for each branch of the root that a mob with only these components can never run.</summary>
    public void CheckRoot(string root, IReadOnlySet<string> components, List<string> problems, string owner)
    {
        if (!_proto.TryIndex<HTNCompoundPrototype>(root, out var compound))
        {
            problems.Add($"{owner} names the root task {root}, which does not exist.");
            return;
        }

        var live = new Dictionary<string, bool>();
        for (var i = 0; i < compound.Branches.Count; i++)
        {
            if (WhyDead(compound.Branches[i], components, live) is { } why)
                problems.Add($"{owner}: branch {i} of its root task {root} can never run, as {why}.");
        }
    }

    /// <summary>Whether any branch of the compound can run for a mob with only these components.</summary>
    public bool IsLive(string compound, IReadOnlySet<string> components, Dictionary<string, bool> live)
    {
        if (live.TryGetValue(compound, out var known))
            return known;

        // A compound that nests itself counts as live while it is checked.
        live[compound] = true;
        var result = false;
        if (_proto.TryIndex<HTNCompoundPrototype>(compound, out var prototype))
        {
            foreach (var branch in prototype.Branches)
            {
                if (WhyDead(branch, components, live) != null)
                    continue;

                result = true;
                break;
            }
        }

        live[compound] = result;
        return result;
    }

    /// <summary>Why the branch can never run for a mob with only these components, or null when it can.</summary>
    private string? WhyDead(HTNBranch branch, IReadOnlySet<string> components, Dictionary<string, bool> live)
    {
        foreach (var precondition in branch.Preconditions)
        {
            if (Missing(precondition, components) is { } missing)
                return $"{precondition.GetType().Name} needs {missing}";
        }

        foreach (var task in branch.Tasks)
        {
            switch (task)
            {
                case HTNPrimitiveTask primitive:
                    foreach (var precondition in primitive.Preconditions)
                    {
                        if (Missing(precondition, components) is { } missing)
                            return $"{precondition.GetType().Name} needs {missing}";
                    }

                    if (Missing(primitive.Operator, components) is { } needed)
                        return $"{primitive.Operator.GetType().Name} needs {needed}";

                    break;
                case HTNCompoundTask nested:
                    if (!IsLive(nested.Task, components, live))
                        return $"no branch of {nested.Task} can run";

                    break;
            }
        }

        return null;
    }

    /// <summary>The first component the node needs that is not in the set, or null.</summary>
    private string? Missing(object node, IReadOnlySet<string> components)
    {
        _required.Clear();
        NumobRequirements.Collect(node, _required);
        foreach (var type in _required)
        {
            var name = _factory.GetComponentName(type);
            if (!components.Contains(name))
                return name;
        }

        return null;
    }
}
