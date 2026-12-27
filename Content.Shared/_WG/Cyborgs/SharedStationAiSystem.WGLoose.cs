using Content.Shared._WG.AiCoreCell;
using Content.Shared.Construction.Components;
using Content.Shared.Movement.Components;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>How far an AI sees round a core that is loose or has no eye, in tiles.</summary>
    public const float WGNearSight = 3.5f;

    /// <summary>Whether a core that can be wrenched down isn't.</summary>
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
    /// Whether something is the core an AI looks out of. It always reaches that, asleep too, or its right-click menu would be empty
    /// and the way out of the core with it. It still works nothing there: that takes a core that is wrenched down and has power.
    /// </summary>
    private bool WGIsCoreAround(EntityUid ai, EntityUid target)
    {
        return WGTryGetCore(ai, out var core) && core.Owner == target && WGLooksFromCore(ai);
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
        WGSetNearView(ai);
    }

    /// <summary>Has the server send an AI that looks out of its core little of what is round it, and one that sleeps next to nothing.</summary>
    public void WGSetNearView(EntityUid ai)
    {
        var scale = !WGLooksFromCore(ai) ? 1f : HasComp<WGAiAsleepComponent>(ai) ? 0.1f : 0.4f;
        _eye.SetPvsScale(ai, scale);
    }
}
