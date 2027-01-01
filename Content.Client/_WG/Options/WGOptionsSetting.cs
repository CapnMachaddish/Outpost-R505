namespace Content.Client._WG.Options;

/// <summary>One setting in the options window, as a link names it.</summary>
/// <param name="Key">Control names from the master tab down, joined by dots: <c>WolfgateTabs.ChatTab.FlashAHelpCheckBox</c>.</param>
/// <param name="Path">Tab titles and section, such as "Wolfgate › Chat › Notifications".</param>
/// <param name="Label">The setting's own text.</param>
public readonly record struct WGOptionsSetting(string Key, string Path, string Label);
