using Content.Shared.Construction.Components;
using Content.Shared.Movement.Components;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>How far an AI sees round a core that is unbolted or has no eye, in tiles.</summary>
    public const float WGNearSight = 3.5f;

    /// <summary>Whether a core that can be bolted down isn't.</summary>
    public bool WGIsLoose(EntityUid core)
    {
        return HasComp<AnchorableComponent>(core) && !Transform(core).Anchored;
    }

    /// <summary>Whether an AI has no eye to send about and only sees what is round its core.</summary>
    public bool WGLooksFromCore(EntityUid ai)
    {
        return WGTryGetCore(ai, out var core) && (core.Comp?.RemoteEntity == null || WGIsLoose(core.Owner));
    }

    /// <summary>
    /// Takes a core's eye away and has its AI look out of the core itself, wherever that goes. Walls block its sight then.
    /// </summary>
    public void WGLookFromCore(Entity<StationAiCoreComponent> core)
    {
        if (_net.IsClient)
            return;

        core.Comp.Remote = true;
        ClearEye(core);
        if (GetInsertedAI(core) is not { } ai)
            return;

        // At once: a new eye may take the relay over in the same tick.
        RemComp<RelayInputMoverComponent>(ai);
        if (!TryComp<EyeComponent>(ai, out var view))
            return;

        _eye.SetTarget(ai, null, view);
        _eye.SetDrawFov(ai, true, view);
    }
}
