using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Actions;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;

namespace Content.Client._WG.UserInterface.Wheels;

/// <summary>Where a wheel that an action opens goes.</summary>
public static class WGWheelPlacement
{
    /// <summary>
    /// Opens a wheel in the middle of the screen if its action was clicked, since the mouse is then on a bar at the screen's
    /// edge, and at the mouse if a hotkey was used. The window is kept on the screen by its size, so give the wheel a
    /// <c>MinSize</c>.
    /// </summary>
    /// <param name="source">The entity the wheel is on, which is the one its action comes from.</param>
    public static void Open(RadialMenu wheel, EntityUid source)
    {
        if (IoCManager.Resolve<IUserInterfaceManager>().GetUIController<ActionUIController>().WgTakeClick(source))
        {
            wheel.OpenCentered();
            return;
        }

        var mouse = IoCManager.Resolve<IInputManager>().MouseScreenPosition.Position;
        wheel.OpenCenteredAt(mouse / IoCManager.Resolve<IClyde>().ScreenSize);
    }
}
