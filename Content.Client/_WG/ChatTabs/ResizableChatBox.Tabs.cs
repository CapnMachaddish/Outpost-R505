using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

// The floating chat box shrinks to what is left of it while its log is popped out or collapsed; see
// Content.Client/_WG/ChatTabs.
public sealed partial class ResizableChatBox
{
    private Vector2 _wgDockedMinSize;
    private float _wgDockedMarginBottom;
    private bool _wgShrunk;

    /// <summary>The bottom margin the box was last shrunk to.</summary>
    private float _wgShrunkMarginBottom;

    /// <summary>Whether the box is shrunk to its input line, or to its tabs and input line, and can't be resized.</summary>
    public bool WgShrunk => _wgShrunk;

    /// <summary>In the cockpit the box fills a panel and keeps its log.</summary>
    public override bool WgCanCollapse => !WgCockpitDocked;

    protected override void WgLogMoved(bool poppedOut)
    {
        // In the cockpit the box fills a panel, so it keeps its size and shows the notice like any docked chat box.
        if (!poppedOut || WgCockpitDocked)
            base.WgLogMoved(poppedOut);

        WgFit();
    }

    protected override void WgCollapseChanged()
    {
        WgFit();
    }

    /// <summary>
    /// Keeps a shrunk box shrunk when something else sets its size, as the screen does with the saved chat size when it
    /// loads: that size becomes the one to give back, and the box shrinks again. Called every frame.
    /// </summary>
    public void WgKeepFit()
    {
        if (!_wgShrunk || WgCockpitDocked)
            return;

        var bottom = GetValue<float>(LayoutContainer.MarginBottomProperty);
        if (bottom <= _wgShrunkMarginBottom + 0.5f)
            return;

        _wgDockedMarginBottom = bottom;
        WgFit();
    }

    /// <summary>Shrinks the box to what it shows while its log is popped out or collapsed, or gives it its size back.</summary>
    private void WgFit()
    {
        // The cockpit lays the box out itself; it is fitted again when it leaves.
        if (WgCockpitDocked)
            return;

        var shrink = WgLogPoppedOut || WgCollapsed;
        if (!shrink)
        {
            if (!_wgShrunk)
                return;

            _wgShrunk = false;
            MinSize = _wgDockedMinSize;
            LayoutContainer.SetMarginBottom(this, _wgDockedMarginBottom);

            // The window may have shrunk since; the size given back has to fit it.
            ClampAfterDelay();
            return;
        }

        // Already shrunk, it only fits itself again to what it shows now.
        if (!_wgShrunk)
        {
            _wgShrunk = true;
            _wgDockedMinSize = MinSize;
            _wgDockedMarginBottom = GetValue<float>(LayoutContainer.MarginBottomProperty);
            MinSize = new Vector2(MinSize.X, 0);
        }

        // Anchored by its top edge, so the bottom margin is where the box ends.
        Measure(new Vector2(Size.X, float.PositiveInfinity));
        _wgShrunkMarginBottom = GetValue<float>(LayoutContainer.MarginTopProperty) + DesiredSize.Y;
        LayoutContainer.SetMarginBottom(this, _wgShrunkMarginBottom);

        // A clamp already waiting would read the box's old height and undo this; it starts over.
        if (_clampIn > 0)
            ClampAfterDelay();
    }
}
