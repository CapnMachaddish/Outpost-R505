using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// An empty control that reports each frame and when its window opens or closes, so the window's search and outline
/// can debounce typing and wait for layout without overriding the window's own frame update.
/// </summary>
public sealed class WGGuideSearchTicker : Control
{
    /// <summary>Raised every frame while the window is open, with the seconds since the last frame.</summary>
    public event Action<float>? Ticked;

    /// <summary>Raised when the window opens.</summary>
    public event Action? Attached;

    /// <summary>Raised when the window closes or is disposed while open.</summary>
    public event Action? Detached;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Ticked?.Invoke(args.DeltaSeconds);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        Attached?.Invoke();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        Detached?.Invoke();
    }
}
