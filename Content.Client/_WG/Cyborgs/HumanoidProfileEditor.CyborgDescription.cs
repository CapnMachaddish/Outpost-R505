using Content.Client._WG.Humanoid;
using Content.Shared.CCVar;

namespace Content.Client.Lobby.UI;

/// <summary>The cyborg description button under the description, which opens an editor for what a cyborg shows.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WolfgateDescriptionWindow? _cyborgDescriptionWindow;

    private void InitializeCyborgDescription()
    {
        CyborgDescriptionButton.ToolTip = Loc.GetString("wg-cyborg-description-tooltip");
        CyborgDescriptionButton.OnPressed += _ => OpenCyborgDescriptionWindow();
        UpdateCyborgDescription();
    }

    /// <summary>Syncs the button with the loaded profile and closes an editor opened for the previous one.</summary>
    private void UpdateCyborgDescription()
    {
        CloseCyborgDescriptionWindow();
        RefreshCyborgDescription();
        UpdateCyborgDescriptionButton();
    }

    /// <summary>Shows the button while descriptions are allowed, and closes the editor when they stop being.</summary>
    private void RefreshCyborgDescription()
    {
        var allowed = _cfgManager.GetCVar(CCVars.FlavorText);
        CyborgDescriptionButton.Visible = allowed;
        if (!allowed)
            CloseCyborgDescriptionWindow();
    }

    private void UpdateCyborgDescriptionButton()
    {
        CyborgDescriptionButton.Text = Loc.GetString(string.IsNullOrEmpty(Profile?.CyborgDescription)
            ? "wg-cyborg-description-button-add"
            : "wg-cyborg-description-button-edit");
    }

    private void OpenCyborgDescriptionWindow()
    {
        if (_cyborgDescriptionWindow is { Disposed: false })
        {
            _cyborgDescriptionWindow.MoveToFront();
            return;
        }

        _cyborgDescriptionWindow = new WolfgateDescriptionWindow(
            Profile?.CyborgDescription ?? string.Empty,
            Loc.GetString("wg-cyborg-description-placeholder"),
            Loc.GetString("wg-cyborg-description-title"));
        _cyborgDescriptionWindow.OnTextChanged += text => SetCyborgDescription(text.Trim());
        _cyborgDescriptionWindow.OnClose += () => _cyborgDescriptionWindow = null;
        _cyborgDescriptionWindow.OpenCentered();
    }

    private void SetCyborgDescription(string text)
    {
        if (Profile == null || Profile.CyborgDescription == text)
            return;

        Profile = Profile.WithCyborgDescription(text);
        UpdateCyborgDescriptionButton();
        SetDirty();
    }

    private void CloseCyborgDescriptionWindow()
    {
        _cyborgDescriptionWindow?.Close();
        _cyborgDescriptionWindow = null;
    }
}
