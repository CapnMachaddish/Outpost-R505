using Content.Shared.Interaction;
using Content.Shared.Research.Components;
using Content.Shared.Storage;

namespace Content.Shared._WG.ResearchDisks;

/// <summary>Uses a filled research disk case on an R&amp;D server. An empty one is left to sweep the floor as usual.</summary>
public abstract partial class SharedWGResearchDiskCaseSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ResearchServerComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<ResearchServerComponent> server, ref InteractUsingEvent args)
    {
        if (args.Handled
            || !HasComp<WGResearchDiskCaseComponent>(args.Used)
            || !TryComp<StorageComponent>(args.Used, out var storage)
            || storage.Container.ContainedEntities.Count == 0)
        {
            return;
        }

        // Handled on the client too, or it would predict a sweep of the floor around the server.
        args.Handled = true;
        HandIn(server, (args.Used, storage), args.User);
    }

    /// <summary>Gives the server the points of every disk in the case. Only the server knows them.</summary>
    protected virtual void HandIn(Entity<ResearchServerComponent> server, Entity<StorageComponent> diskCase, EntityUid user)
    {
    }
}
