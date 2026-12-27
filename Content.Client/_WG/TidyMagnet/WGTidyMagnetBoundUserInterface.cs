using Content.Shared._WG.TidyMagnet;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client._WG.TidyMagnet;

/// <summary>Opens a tidy magnet's window, and marks its area and its links in the world while the window is open.</summary>
public sealed partial class WGTidyMagnetBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _players = default!;

    [ViewVariables]
    private WGTidyMagnetWindow? _window;

    private WGTidyMagnetAreaOverlay? _overlay;
    private WGTidyMagnetPickSystem? _pick;
    private bool _asked;

    protected override void Open()
    {
        base.Open();

        // The engine opens a window twice when it was open before the client first heard of the machine, as it is for a
        // magnet that was just placed.
        if (_window != null)
            return;

        _window = this.CreateWindow<WGTidyMagnetWindow>();
        _window.OnApply += settings => SendMessage(new WGTidyMagnetSettingsMessage(settings));
        _window.OnPass += start => SendMessage(new WGTidyMagnetPassMessage(start));
        _window.OnClearTarget += overflow => SendMessage(new WGTidyMagnetClearTargetMessage(overflow));

        _window.OnPick += TogglePick;

        _pick = EntMan.System<WGTidyMagnetPickSystem>();
        _pick.Changed += ShowPicking;
        _overlay = new WGTidyMagnetAreaOverlay(Owner, _window);
        _overlays.AddOverlay(_overlay);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not WGTidyMagnetState magnet || _window == null)
            return;

        _window.UpdateState(magnet);

        // Whoever just placed it goes straight on to its drop-off.
        if (_asked || magnet.PickFor is not { } net || EntMan.GetEntity(net) != _players.LocalEntity)
            return;

        _asked = true;
        TogglePick(false);
    }

    /// <summary>Starts picking the drop-off or the disposal unit, or calls it off if that is being picked already.</summary>
    private void TogglePick(bool overflow)
    {
        if (_pick == null || _window?.State is not { StaffOnly: true } state)
            return;

        if (_pick.Magnet == Owner && _pick.Overflow == overflow)
        {
            _pick.Stop(Owner);
            return;
        }

        _pick.Start(Owner, overflow, state.TargetRange, pick =>
            SendMessage(new WGTidyMagnetPickMessage(overflow, EntMan.GetNetEntity(pick.Target), EntMan.GetNetCoordinates(pick.Spot))));
    }

    private void ShowPicking()
    {
        _window?.ShowPicking(_pick?.Magnet == Owner ? _pick.Overflow : null);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        if (_pick != null)
        {
            _pick.Changed -= ShowPicking;
            _pick.Stop(Owner);
            _pick = null;
        }

        if (_overlay == null)
            return;

        _overlays.RemoveOverlay(_overlay);
        _overlay = null;
    }
}
