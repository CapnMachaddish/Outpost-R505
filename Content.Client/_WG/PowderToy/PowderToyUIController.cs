using Content.Client._WG.UserInterface.WindowPopout;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client._WG.PowderToy;

/// <summary>Keeps one game window for the whole session, across reconnects, so that opening it never loses a drawing.</summary>
public sealed partial class PowderToyUIController : UIController
{
    [Dependency] private WindowPopoutUIController _popout = default!;

    private PowderToyWindow? _window;

    /// <summary>Opens the game, or brings it back to the front of the game window if it is open.</summary>
    public void Open()
    {
        if (_window is not { IsOpen: true })
        {
            _window = new PowderToyWindow();
            _window.OpenCentered();
            return;
        }

        if (_popout.IsPoppedOut(_window))
            _popout.Toggle(_window);

        _window.MoveToFront();
    }
}
