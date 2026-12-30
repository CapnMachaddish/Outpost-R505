using Content.Shared._Mono.CorticalBorer;
using Content.Shared.Interaction.Events;
using Robust.Shared.Containers;

namespace Content.Shared._WG.CorticalBorer;

/// <summary>
/// Keeps a cortical borer inside a host from touching anything out in the world, such as the host's seat belt.
/// </summary>
public sealed partial class BorerInsideHostSystem : EntitySystem
{
    /// <summary>
    /// The container CorticalBorerInfestedSystem puts the borer in. The client isn't told the borer's host, but knows this.
    /// </summary>
    private const string HostContainer = "InfestationContainer";

    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CorticalBorerComponent, InteractionAttemptEvent>(OnInteractionAttempt);
    }

    private void OnInteractionAttempt(Entity<CorticalBorerComponent> ent, ref InteractionAttemptEvent args)
    {
        // The borer's own actions have no target, and its windows are on itself.
        if (args.Target is not { } target || target == ent.Owner)
            return;

        if (_container.TryGetContainingContainer((ent.Owner, null, null), out var container)
            && container.ID == HostContainer)
        {
            args.Cancelled = true;
        }
    }
}
