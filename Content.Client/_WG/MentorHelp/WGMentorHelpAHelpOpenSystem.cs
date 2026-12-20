using Content.Client.UserInterface.Systems.Bwoink;
using Content.Shared._WG.MentorHelp;
using Robust.Client.UserInterface;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// A Mentor Help question went to staff: opens the asker's ahelp window, or for staff the ticket panel on the asker's
/// ticket. Opening a window doesn't move keyboard focus, so typing elsewhere carries on.
/// </summary>
public sealed partial class WGMentorHelpAHelpOpenSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorHelpOpenAHelpEvent>(OnOpenAHelp);
    }

    private void OnOpenAHelp(WGMentorHelpOpenAHelpEvent ev)
    {
        var ahelp = _ui.GetUIController<AHelpUIController>();
        ahelp.EnsureUIHelper();
        if (ahelp.UIHelper is not { } helper)
            return;

        if (helper.IsAdmin)
            ahelp.Open(ev.Player);
        else if (!helper.IsOpen)
            ahelp.Open();
    }
}
