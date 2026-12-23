using Content.Shared._CorvaxNext.Silicons.Borgs.Components;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>The body an AI's player is in: the cyborg it has gone out in, or else the AI itself.</summary>
    public EntityUid WGBodyOf(EntityUid ai)
    {
        // The AI can still name a cyborg it was let go of. The cyborg's controller is what counts.
        return CompOrNull<StationAiHeldComponent>(ai)?.CurrentConnectedEntity is { } borg
            && CompOrNull<AiRemoteControllerComponent>(borg)?.AiHolder == ai
                ? borg
                : ai;
    }

    /// <summary>The AI behind a body: itself in its core, or the one driving a cyborg. Null for anyone else.</summary>
    public EntityUid? WGAiIn(EntityUid body)
    {
        return HasComp<StationAiHeldComponent>(body) ? body : CompOrNull<AiRemoteControllerComponent>(body)?.AiHolder;
    }
}
