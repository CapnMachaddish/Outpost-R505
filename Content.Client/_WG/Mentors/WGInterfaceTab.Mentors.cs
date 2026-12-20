using Content.Shared._WG.Mentors;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Mentor settings in the Interface section of the Wolfgate Interface tab.</summary>
public sealed partial class WGInterfaceTab
{
    private void WgAddMentorOptions()
    {
        Control.AddOptionCheckBox(MentorCVars.ShowIcons, ShowMentorIconsCheckBox);
    }
}
