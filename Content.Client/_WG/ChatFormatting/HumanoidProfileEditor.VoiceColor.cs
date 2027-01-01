using Content.Client._WG.ChatFormatting;
using Content.Shared._WG.ChatFormatting;

namespace Content.Client.Lobby.UI;

/// <summary>The Voice color row in the Body card. Its colours show in the chat font's line of sample speech.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WGStylePickerWindow? _wgVoiceColorPicker;

    private void InitializeVoiceColor()
    {
        VoiceColorButton.OnPressed += _ => OpenVoiceColor();
        VoiceColorClearButton.OnPressed += _ => SetVoiceColor(string.Empty);
    }

    private void UpdateVoiceColor()
    {
        var picked = Profile != null && WGVoiceColor.Read(Profile.VoiceColor).Length > 0;
        VoiceColorButton.Text = Loc.GetString(picked ? "wg-voice-color-change" : "wg-voice-color-pick");
        VoiceColorClearButton.Disabled = !picked;
    }

    private void OpenVoiceColor()
    {
        if (Profile == null)
            return;

        if (_wgVoiceColorPicker == null)
        {
            _wgVoiceColorPicker = new WGStylePickerWindow(Loc.GetString("wg-voice-color-title"), 1, WGChatStyle.MaxGradientColors);
            _wgVoiceColorPicker.OnApplied += colors => SetVoiceColor(WGVoiceColor.Write(colors));
            _wgVoiceColorPicker.OnRemoved += () => SetVoiceColor(string.Empty);
        }

        // A character with no voice colour starts the picker on white, not on the last character's.
        var colors = WGVoiceColor.Read(Profile.VoiceColor);
        _wgVoiceColorPicker.SetColors(colors.Length > 0 ? colors : new[] { 0xFFFFFF });

        _wgVoiceColorPicker.OpenCentered();
    }

    /// <summary>Gives the character these voice colours, as <see cref="WGVoiceColor"/> stores them; empty for none.</summary>
    private void SetVoiceColor(string colors)
    {
        if (Profile == null || Profile.VoiceColor == colors)
            return;

        Profile = Profile.WithVoiceColor(colors);
        UpdateVoiceColor();
        UpdateChatFont();
        SetDirty();
    }

    private void CloseVoiceColor()
    {
        _wgVoiceColorPicker?.Close();
        _wgVoiceColorPicker = null;
    }
}
