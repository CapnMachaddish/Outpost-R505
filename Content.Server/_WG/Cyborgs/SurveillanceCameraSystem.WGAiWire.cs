using Content.Server.Silicons.StationAi;
using Content.Server.Wires;

namespace Content.Server.SurveillanceCamera;

public sealed partial class SurveillanceCameraSystem
{
    /// <summary>Whether somebody cut the wire that gives an AI this camera's sight.</summary>
    private bool WGAiWireCut(EntityUid camera)
    {
        if (!TryComp<WiresComponent>(camera, out var wires))
            return false;

        foreach (var wire in wires.WiresList)
        {
            if (wire is { IsCut: true, Action: AiVisionWireAction })
                return true;
        }

        return false;
    }
}
