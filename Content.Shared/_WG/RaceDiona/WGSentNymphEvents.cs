using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>Which of its two loose nymphs a Diona lets go.</summary>
[Serializable, NetSerializable]
public enum WGNymphPart : byte
{
    Stomach,
    Lungs,
}

/// <summary>A Diona shuts its eyes and looks through the nymph it sent out.</summary>
public sealed partial class WGShutEyesActionEvent : InstantActionEvent;

/// <summary>A Diona opens its own eyes again and leaves the nymph where it is.</summary>
public sealed partial class WGOpenEyesActionEvent : InstantActionEvent;

/// <summary>The nymph puts down what it carries.</summary>
public sealed partial class WGNymphDropActionEvent : InstantActionEvent;

/// <summary>Raised on a Diona that has stood still long enough for a nymph to climb down.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSendNymphDoAfterEvent : DoAfterEvent
{
    [DataField]
    public WGNymphPart Part;

    public WGSendNymphDoAfterEvent(WGNymphPart part)
    {
        Part = part;
    }

    public override DoAfterEvent Clone() => this;
}
