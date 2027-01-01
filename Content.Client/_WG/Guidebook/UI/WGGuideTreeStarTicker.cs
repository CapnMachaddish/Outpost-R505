using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>An empty control that reports each frame while the guidebook is open, for the contents tree's star hover.</summary>
public sealed class WGGuideTreeStarTicker : Control
{
    /// <summary>Raised every frame while the window is open.</summary>
    public event Action? Ticked;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Ticked?.Invoke();
    }
}
