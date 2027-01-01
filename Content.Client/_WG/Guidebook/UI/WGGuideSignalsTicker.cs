using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>An empty control that reports each frame while the guidebook is open, for sending reading signals on a timer.</summary>
public sealed class WGGuideSignalsTicker : Control
{
    /// <summary>Raised every frame while the window is open.</summary>
    public event Action? Ticked;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Ticked?.Invoke();
    }
}
