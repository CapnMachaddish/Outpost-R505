namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>Drops the references a core and its AI hold to an eye that is being deleted.</summary>
    public void WGForgetEye(Entity<StationAiCoreComponent> core)
    {
        WGLookAway(core);
        core.Comp.RemoteEntity = null;
        Dirty(core);
    }

    /// <summary>
    /// Takes an AI's view off its core's eye before that is deleted. A player who comes back to the AI starts watching its
    /// target, and a deleted one can be neither watched nor sent.
    /// </summary>
    private void WGLookAway(Entity<StationAiCoreComponent> core)
    {
        if (core.Comp.RemoteEntity is { } eye && GetInsertedAI(core) is { } ai && TryComp<EyeComponent>(ai, out var view) && view.Target == eye)
            _eye.SetTarget(ai, null, view);
    }

    /// <summary>The core an AI sits in, even while it has no eye; <see cref="TryGetCore"/> only finds one that has.</summary>
    public bool WGTryGetCore(EntityUid ai, out Entity<StationAiCoreComponent?> core)
    {
        core = (EntityUid.Invalid, null);
        if (!_containers.TryGetContainingContainer((ai, null, null), out var container)
            || container.ID != StationAiCoreComponent.Container
            || !TryComp(container.Owner, out StationAiCoreComponent? comp))
            return false;

        core = (container.Owner, comp);
        return true;
    }

    /// <summary>Makes the next eye of a core without one the roaming kind, not a hologram.</summary>
    public void WGRoamNext(Entity<StationAiCoreComponent> core)
    {
        core.Comp.Remote = true;
        Dirty(core);
    }

    /// <summary>Gives a core without an eye a new one at the core. False if it has one.</summary>
    public bool WGRestoreEye(Entity<StationAiCoreComponent> core)
    {
        if (!SetupEye(core))
            return false;

        AttachEye(core);
        return true;
    }
}
