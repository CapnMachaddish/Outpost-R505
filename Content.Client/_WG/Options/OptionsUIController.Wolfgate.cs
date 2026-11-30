using Content.Client._WG.Options;

namespace Content.Client.UserInterface.Systems.EscapeMenu;

/// <summary>Links to single settings, such as staff share in an ahelp.</summary>
public sealed partial class OptionsUIController
{
    /// <summary>Every setting a link can name, read from the options window, which is built if need be.</summary>
    public List<WGOptionsSetting> WgSettings()
    {
        EnsureWindow();
        return _optionsWindow.WgSettings();
    }

    /// <summary>The setting a link names, if the window has it.</summary>
    public WGOptionsSetting? WgFindSetting(string key)
    {
        foreach (var setting in WgSettings())
        {
            if (setting.Key == key)
                return setting;
        }

        return null;
    }

    /// <summary>Opens the options window on one setting. False, and nothing opened, if there is no such setting.</summary>
    public bool WgOpenSetting(string key)
    {
        if (WgFindSetting(key) == null)
            return false;

        OpenWindow();
        return _optionsWindow.WgShowSetting(key);
    }
}
