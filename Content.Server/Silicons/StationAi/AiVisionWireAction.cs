using Content.Server.Wires;
using Content.Shared.Doors;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Content.Shared.SurveillanceCamera.Components; // WOLFGATE(Cyborgs)
using Content.Shared.Wires;

namespace Content.Server.Silicons.StationAi;

/// <summary>
/// Handles StationAiVision functionality for the attached entity.
/// </summary>
public sealed partial class AiVisionWireAction : ComponentWireAction<StationAiVisionComponent>
{
    public override string Name { get; set; } = "wire-name-ai-vision-light";
    public override Color Color { get; set; } = Color.White;
    public override object StatusKey => AirlockWireStatus.AiVisionIndicator;

    public override StatusLightState? GetLightState(Wire wire, StationAiVisionComponent component)
    {
        return component.Enabled ? StatusLightState.On : StatusLightState.Off;
    }

    public override bool Cut(EntityUid user, Wire wire, StationAiVisionComponent component)
    {
        // WOLFGATE(Cyborgs) START: the wire of a camera that is dark already can be cut too
        // return EntityManager.System<SharedStationAiSystem>()
        //     .SetVisionEnabled((component.Owner, component), false, announce: true);
        EntityManager.System<SharedStationAiSystem>()
            .SetVisionEnabled((component.Owner, component), false, announce: true);
        return true;
        // WOLFGATE END
    }

    public override bool Mend(EntityUid user, Wire wire, StationAiVisionComponent component)
    {
        // WOLFGATE(Cyborgs) START: a mended wire doesn't light up a camera without power
        // return EntityManager.System<SharedStationAiSystem>()
        //     .SetVisionEnabled((component.Owner, component), true);
        if (!EntityManager.TryGetComponent(wire.Owner, out SurveillanceCameraComponent? camera) || camera.Active)
        {
            EntityManager.System<SharedStationAiSystem>()
                .SetVisionEnabled((component.Owner, component), true);
        }

        return true;
        // WOLFGATE END
    }

    public override void Pulse(EntityUid user, Wire wire, StationAiVisionComponent component)
    {
        // TODO: This should turn it off for a bit
        // Need timer cleanup first out of scope.
    }
}
