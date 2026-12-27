using Content.Client._WG.MentorHelp;

namespace Content.Client.UserInterface.Systems.Bwoink;

public sealed partial class AHelpUIController
{
    /// <summary>
    /// When the player picked the how-to topic, hands their text to Mentor Help instead of sending it to staff, and
    /// true. The topic goes back to the first entry once Mentor Help has sent it; text it couldn't send keeps it.
    /// </summary>
    private bool WgSendToMentorHelp(string text)
    {
        // The plain player window or the ticket window, whichever this player has.
        var selector = (UIHelper as UserAHelpUIHandler)?.CategorySelector
                       ?? (UIHelper as Content.Client._WG.AHelpTickets.WGPlayerAHelpUIHandler)?.CategorySelector;
        // Only while the topic is on screen: the ticket window's chat hides it, and its lines go to staff.
        if (selector is not { HowTo: true, VisibleInTree: true })
            return false;

        if (UIManager.GetUIController<MentorHelpUIController>().AskFromAHelp(text))
            selector.Reset();
        return true;
    }
}
