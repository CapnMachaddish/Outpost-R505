using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server.NPC.HTN;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// Puts the subtrees traits list under <see cref="MobTraitPrototype.Slots"/> into the slot compounds of the shared
/// layers, so a trait adds behaviour without a family writing its own root. Each branch requires one of its contributing traits.
/// </summary>
public sealed partial class MobTraitSlotSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>The branches put into each slot compound, so a reload can take them out again.</summary>
    private readonly Dictionary<HTNCompoundPrototype, List<HTNBranch>> _added = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        Fill();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<MobTraitPrototype>() || args.WasModified<HTNCompoundPrototype>())
            Fill();
    }

    /// <summary>Rebuilds every slot compound from the traits.</summary>
    public void Fill()
    {
        foreach (var (compound, branches) in _added)
        {
            foreach (var branch in branches)
            {
                compound.Branches.Remove(branch);
            }
        }

        _added.Clear();

        var traits = new List<MobTraitPrototype>();
        foreach (var trait in _proto.EnumeratePrototypes<MobTraitPrototype>())
        {
            if (!trait.Abstract && trait.Slots.Count > 0)
                traits.Add(trait);
        }

        traits.Sort((a, b) => a.Layer != b.Layer ? a.Layer.CompareTo(b.Layer) : string.CompareOrdinal(a.ID, b.ID));

        var owners = new Dictionary<(string, string), MobTraitPrecondition>();
        foreach (var trait in traits)
        {
            foreach (var (slot, subtrees) in trait.Slots)
            {
                if (slot is not ("WGNumobSlotReflex" or "WGNumobSlotCombat" or "WGNumobSlotDuty" or "WGNumobSlotIdle")
                    || !_proto.TryIndex<HTNCompoundPrototype>(slot, out var compound))
                {
                    Log.Error($"Mob trait {trait.ID} fills the slot {slot}, which is not a shared slot.");
                    continue;
                }

                foreach (var subtree in subtrees)
                {
                    if (!_proto.HasIndex<HTNCompoundPrototype>(subtree))
                    {
                        Log.Error($"Mob trait {trait.ID} puts {subtree} in the slot {slot}, which is not an htnCompound.");
                        continue;
                    }

                    if (owners.TryGetValue((slot, subtree), out var gate))
                    {
                        if (!gate.Traits.Contains(trait.ID))
                            gate.Traits.Add(trait.ID);
                        continue;
                    }

                    if (compound.Branches.Count != (_added.TryGetValue(compound, out var added) ? added.Count : 0)
                        || Reaches(subtree, slot, new HashSet<string>()))
                    {
                        Log.Error($"Trait {trait.ID} needs an empty, acyclic slot {slot} for {subtree}.");
                        continue;
                    }

                    gate = new MobTraitPrecondition { Traits = new List<string> { trait.ID } };
                    gate.Initialize(EntityManager.EntitySysManager);
                    owners.Add((slot, subtree), gate);
                    var branch = new HTNBranch();
                    branch.Preconditions.Add(gate);
                    branch.Tasks.Add(new HTNCompoundTask { Task = subtree });
                    compound.Branches.Add(branch);
                    if (!_added.TryGetValue(compound, out var list))
                        _added[compound] = list = new List<HTNBranch>();
                    list.Add(branch);
                }
            }
        }
    }

    /// <summary>Checks existing edges, including previously injected subtrees, before adding a new edge.</summary>
    private bool Reaches(string from, string slot, HashSet<string> visited)
    {
        if (from == slot)
            return true;
        if (!visited.Add(from) || !_proto.TryIndex<HTNCompoundPrototype>(from, out var compound))
            return false;

        foreach (var branch in compound.Branches)
        {
            foreach (var task in branch.Tasks)
            {
                if (task is HTNCompoundTask child && Reaches(child.Task, slot, visited))
                    return true;
            }
        }

        return false;
    }
}
