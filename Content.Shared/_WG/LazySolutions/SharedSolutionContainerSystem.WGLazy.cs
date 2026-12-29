using System.Diagnostics.CodeAnalysis;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.FixedPoint;
using Content.Shared.Kitchen.Components;
using Robust.Shared.Containers;

namespace Content.Shared.Chemistry.EntitySystems;

/// <summary>
/// Leaves the solutions that are seldom touched (what is in food, organs and limbs, and what an item grinds into) as
/// data on their owner, and makes each one's entity the first time something asks for it.
/// </summary>
public abstract partial class SharedSolutionContainerSystem
{
    /// <summary>Whether a map init leaves such solutions unmade. Ones already left are still made when asked for.</summary>
    protected bool WGLazy;

    /// <summary>Whether power cells and smokes are among them.</summary>
    protected bool WGLazyItems;

    /// <summary>Whether open water and the blood a body is about to spill are among them.</summary>
    protected bool WGLazyPools;

    /// <summary>Solution names that are lazy on any entity; what an item grinds into is too, whatever its name.</summary>
    private static readonly HashSet<string> WGLazyNames = new() { "food", "organ", "limb" };

    /// <summary>Solution names that are lazy while <see cref="WGLazyItems"/> is on: a power cell's, and a cigarette's.</summary>
    private static readonly HashSet<string> WGLazyItemNames = new() { "battery", "smokable" };

    /// <summary>
    /// Solution names that are lazy while <see cref="WGLazyPools"/> is on: a water tile's, and the one lost blood gathers in
    /// until there is enough for a puddle.
    /// </summary>
    private static readonly HashSet<string> WGLazyPoolNames = new() { "pool", "bloodstreamTemporary" };

    /// <summary>
    /// Whether a solution can wait. One shown on its owner's sprite or examine text, or poured, scooped or dropped in a
    /// glass by hand, can't: the client reads those and can't make a solution itself.
    /// </summary>
    private bool WGCanWait(EntityUid uid, string name, Solution solution)
    {
        if (!WGLazy)
            return false;

        if (!WGLazyNames.Contains(name)
            && !(WGLazyItems && WGLazyItemNames.Contains(name))
            && !(WGLazyPools && WGLazyPoolNames.Contains(name))
            && (!TryComp(uid, out ExtractableComponent? extractable) || extractable.GrindableSolution != name))
            return false;

        return !HasComp<SolutionContainerVisualsComponent>(uid)
               && !HasComp<ExaminableSolutionComponent>(uid)
               && !HasComp<SolutionTransferComponent>(uid)
               && !HasComp<SolutionSpikerComponent>(uid)
               && !HasComp<ScoopableSolutionComponent>(uid)
               && !WGMarksOwner(solution);
    }

    /// <summary>Whether making this solution changes its owner, as a street drug does, so that it can't be put off.</summary>
    protected virtual bool WGMarksOwner(Solution solution) => false;

    /// <summary>Takes the solutions that can wait out of what a map init is about to make; null when there are none.</summary>
    private Dictionary<string, Solution>? WGTakeWaiting(Entity<SolutionContainerManagerComponent> entity, Dictionary<string, Solution> prototypes)
    {
        Dictionary<string, Solution>? waiting = null;
        foreach (var (name, solution) in prototypes)
        {
            // Something has already made this one and the prototype is to be poured into it.
            if (entity.Comp.Containers.Contains(name) || !WGCanWait(entity, name, solution))
                continue;

            waiting ??= new Dictionary<string, Solution>(SolutionContainerManagerComponent.DefaultCapacity);
            waiting.Add(name, solution);
        }

        if (waiting == null)
            return null;

        // Making a solution gave its owner one of these, and whatever walks an item's containers counts on it.
        EnsureComp<ContainerManagerComponent>(entity);
        foreach (var name in waiting.Keys)
        {
            prototypes.Remove(name);
        }

        return waiting;
    }

    /// <summary>
    /// Whether a solution is still data. Something that ensures one on a loaded entity before its life stage is set lists
    /// it again beside the one it was saved with, so one whose container exists has been made, whatever the list says.
    /// </summary>
    private static bool WGIsUnmade(SolutionContainerManagerComponent comp, string name)
    {
        return comp.Solutions?.ContainsKey(name) == true && !comp.Containers.Contains(name);
    }

    /// <summary>
    /// Whether what can be drained from an entity is still data, so that no client can have predicted a pour from it.
    /// Always false on a client.
    /// </summary>
    public bool WGDrainWaits(EntityUid uid)
    {
        return NetManager.IsServer
               && TryComp(uid, out DrainableSolutionComponent? drain)
               && TryComp(uid, out SolutionContainerManagerComponent? comp)
               && WGIsUnmade(comp, drain.Solution);
    }

    /// <summary>Takes a solution still left as data off its owner, for its entity to be made from.</summary>
    private bool WGTakeUnmade(EntityUid uid, SolutionContainerManagerComponent comp, string name, [NotNullWhen(true)] out Solution? solution)
    {
        solution = null;
        if (NetManager.IsClient
            || comp.Solutions is not { } unmade
            || LifeStage(uid) != EntityLifeStage.MapInitialized
            || !unmade.Remove(name, out solution))
            return false;

        if (unmade.Count == 0)
            comp.Solutions = null;

        return true;
    }

    /// <summary>Makes the entity of a solution still left as data; false if there is none by that name.</summary>
    private bool WGMake(Entity<SolutionContainerManagerComponent?> container, string name, [NotNullWhen(true)] out Entity<SolutionComponent>? entity)
    {
        entity = null;
        if (NetManager.IsClient
            || !Resolve(container, ref container.Comp, false)
            || !WGIsUnmade(container.Comp, name)
            || LifeStage(container) != EntityLifeStage.MapInitialized)
            return false;

        return EnsureSolutionEntity(container, name, out _, out entity);
    }

    /// <summary>Makes every solution an entity still holds as data.</summary>
    private void WGMakeAll(Entity<SolutionContainerManagerComponent> container)
    {
        if (NetManager.IsClient || container.Comp.Solutions is not { Count: > 0 } unmade || LifeStage(container) != EntityLifeStage.MapInitialized)
            return;

        foreach (var name in new List<string>(unmade.Keys))
        {
            if (WGIsUnmade(container.Comp, name))
                EnsureSolutionEntity((container.Owner, container.Comp), name, out _, out _);
        }
    }
}
