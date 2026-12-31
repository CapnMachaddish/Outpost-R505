using Content.Shared.Inventory;
using Content.Shared.SurveillanceCamera.Components;

namespace Content.Server._Rat.Overwatch;

public sealed partial class OverwatchSystem
{
    private readonly Dictionary<EntityUid, EntityUid> _wgWatchedCameraByWatcher = new();

    /// <summary>Gets the body camera someone wears in any neck slot, preferring one that is on.</summary>
    public bool WGTryGetWornCamera(EntityUid wearer, out Entity<SurveillanceCameraComponent> camera)
    {
        camera = default;
        if (!_inventorySystem.TryGetContainerSlotEnumerator(wearer, out var slots, SlotFlags.NECK))
            return false;

        while (slots.NextItem(out var item))
        {
            if (TryComp<SurveillanceCameraComponent>(item, out var comp) && (camera.Comp == null || comp.Active && !camera.Comp.Active))
                camera = (item, comp);
        }

        return camera.Comp != null;
    }

    /// <summary>Ends a watcher's feed on the camera it began on, whatever the wearer has on now.</summary>
    private void WGReleaseCamera(EntityUid watcher)
    {
        if (_wgWatchedCameraByWatcher.Remove(watcher, out var camera) && TryComp<SurveillanceCameraComponent>(camera, out var comp))
            _cameraSystem.RemoveActiveViewer(camera, watcher, component: comp);
    }
}
