using Content.Client.Stylesheets;
using Robust.Shared.Timing;

namespace Content.Client.Lobby.UI;

/// <summary>Keeps the button that confirms deleting a character locked for a moment, counting down.</summary>
public sealed partial class CharacterPickerButton
{
    /// <summary>How long the confirm button stays locked after Delete is pressed, in seconds.</summary>
    public const float WgDeleteDelay = 3f;

    /// <summary>Most a single frame counts for. The frame that takes the click may cover a freeze from before it.</summary>
    private const float WgMaxFrame = 0.1f;

    private float _wgDeleteWait;

    /// <summary>Puts the locked confirm button in place of the delete button.</summary>
    public void WgAskDelete()
    {
        DeleteButton.Visible = false;
        ConfirmDeleteButton.Visible = true;
        ConfirmDeleteButton.Disabled = true;
        ConfirmDeleteButton.ModulateSelfOverride = StyleNano.ButtonColorCautionDisabled;
        _wgDeleteWait = WgDeleteDelay;
        WgShowDeleteWait();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        WgWaitDelete(MathF.Min(args.DeltaSeconds, WgMaxFrame));
    }

    /// <summary>Moves the countdown on, and unlocks the confirm button once it is over.</summary>
    public void WgWaitDelete(float seconds)
    {
        if (_wgDeleteWait <= 0f)
            return;

        _wgDeleteWait -= seconds;
        if (_wgDeleteWait > 0f)
        {
            WgShowDeleteWait();
            return;
        }

        ConfirmDeleteButton.Disabled = false;
        ConfirmDeleteButton.ModulateSelfOverride = StyleNano.ButtonColorCautionDefault;
        ConfirmDeleteButton.Text = Loc.GetString("character-setup-gui-character-picker-button-confirm-delete-button");
    }

    private void WgShowDeleteWait()
    {
        ConfirmDeleteButton.Text = Loc.GetString("wg-character-delete-wait", ("seconds", (int) MathF.Ceiling(_wgDeleteWait)));
    }
}