namespace Content.Shared.NightVision;

public abstract partial class SharedNightVisionSystem
{
    /// <summary>Has a viewer's night vision look again at whether it shows, after something went over their eyes or came off.</summary>
    public void WgRefreshOverlay(EntityUid viewer)
    {
        RefreshOverlay(viewer);
    }
}
