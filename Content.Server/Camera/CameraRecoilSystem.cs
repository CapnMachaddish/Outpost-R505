using System.Numerics;
using Content.Shared.Camera;
using Robust.Shared.Player;

namespace Content.Server.Camera;

public sealed class CameraRecoilSystem : SharedCameraRecoilSystem
{
    // WOLFGATE(Performance) START: kicks are the client's alone, so the server has none to ease
    public override void Update(float frameTime)
    {
    }
    // WOLFGATE END

    public override void KickCamera(EntityUid euid, Vector2 kickback, CameraRecoilComponent? component = null)
    {
        if (!Resolve(euid, ref component, false))
            return;

        RaiseNetworkEvent(new CameraKickEvent(GetNetEntity(euid), kickback), euid);
    }
}
