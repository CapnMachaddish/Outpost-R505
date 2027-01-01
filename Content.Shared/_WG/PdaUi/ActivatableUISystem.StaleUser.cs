using Robust.Shared.Network;

namespace Content.Shared.UserInterface;

public sealed partial class ActivatableUISystem
{
    [Dependency] private INetManager _wgNet = default!;

    /// <summary>
    /// Frees a single-user interface whose recorded user no longer has it open. The user is only cleared by their own
    /// close event, so one that never came (their body deleted, or an open that failed after they were recorded) left
    /// the machine in use by nobody: everyone else got "already in use" and an error on every try. Only the server sees
    /// every user's open interfaces; a client can only tell that the recorded user is gone.
    /// </summary>
    private void WgReleaseStaleUser(EntityUid uiEntity, ActivatableUIComponent aui)
    {
        if (!aui.SingleUser || aui.CurrentSingleUser is not { } current || aui.Key == null)
            return;

        var stale = TerminatingOrDeleted(current)
                    || _wgNet.IsServer && !_uiSystem.IsUiOpen(uiEntity, aui.Key, current);
        if (stale)
            SetCurrentSingleUser(uiEntity, null, aui);
    }
}
