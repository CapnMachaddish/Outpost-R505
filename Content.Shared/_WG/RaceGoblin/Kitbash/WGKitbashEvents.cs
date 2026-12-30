using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceGoblin.Kitbash;

/// <summary>Raised on whoever finished rigging a tool out of rubbish.</summary>
[Serializable, NetSerializable]
public sealed partial class WGRigToolDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public EntProtoId Tool;

    private WGRigToolDoAfterEvent()
    {
    }

    public WGRigToolDoAfterEvent(EntProtoId tool)
    {
        Tool = tool;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }
}

/// <summary>Raised on whoever finished lashing the tool they hold to another.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLashToolsDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a rigged or lashed tool that someone took apart.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakeApartDoAfterEvent : SimpleDoAfterEvent;
