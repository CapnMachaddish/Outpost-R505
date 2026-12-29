namespace Content.Shared.Chemistry.EntitySystems;

public sealed partial class SolutionTransferSystem
{
    /// <summary>
    /// Whether the pour under way draws on a solution that was still data when it began. No client can have predicted
    /// it, so the server shows the user its popups.
    /// </summary>
    private bool _wgUnseen;

    /// <summary>Shows the user a popup about a pour, from the client that predicted it or else from the server.</summary>
    private void WGPopup(string message, EntityUid uid, EntityUid user)
    {
        if (_wgUnseen)
            _popup.PopupEntity(message, uid, user);
        else
            _popup.PopupClient(message, uid, user);
    }
}
