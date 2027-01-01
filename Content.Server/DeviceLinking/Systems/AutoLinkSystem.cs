using Content.Server.DeviceLinking.Components;

namespace Content.Server.DeviceLinking.Systems;

/// <summary>
/// This handles automatically linking autolinked entities at round-start.
/// </summary>
public sealed partial class AutoLinkSystem : EntitySystem
{
    [Dependency] private DeviceLinkSystem _deviceLinkSystem = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<AutoLinkTransmitterComponent, MapInitEvent>(OnAutoLinkMapInit);
    }

    private void OnAutoLinkMapInit(EntityUid uid, AutoLinkTransmitterComponent component, MapInitEvent args)
    {
        var xform = Transform(uid);

        // WOLFGATE: a loaded grid is map-initialised while paused, which hid every receiver on it from this query
        // var query = EntityQueryEnumerator<AutoLinkReceiverComponent>();
        var query = AllEntityQuery<AutoLinkReceiverComponent>();
        while (query.MoveNext(out var receiverUid, out var receiver))
        {
            if (receiver.AutoLinkChannel != component.AutoLinkChannel)
                continue; // Not ours.

            var rxXform = Transform(receiverUid);

            if (rxXform.GridUid != xform.GridUid)
                continue;

            // WOLFGATE: links the mapper saved stay as they are; linking the defaults would replace them
            if (_deviceLinkSystem.GetLinks(uid, receiverUid).Count > 0)
                continue;

            _deviceLinkSystem.LinkDefaults(null, uid, receiverUid);
        }
    }
}

