using Content.Shared._WG.Intimacy;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

internal sealed partial class IntimacyWindow
{
    private void ControlButton(string key, IntimacyCommand command)
    {
        var button = new Button { Name = $"Control{command}", Text = Loc.GetString(key), MinHeight = 32 };
        button.OnPressed += _ => _send(new IntimacyRequest(Revision, command));
        _body.AddChild(button);
    }

    private void Equipment(IntimacyView view)
    {
        if (!view.Equipment)
            return;
        if (view.CanUnlockPartner)
            ControlButton("wg-intimacy-partner-unlock", IntimacyCommand.UnlockPartner);
        if (view.WornBelt)
        {
            Note(view.LockedBelt ? "wg-intimacy-locked" : "wg-intimacy-unlocked");
            if (view.HoldingKey)
                ControlButton(view.LockedBelt ? "wg-intimacy-unlock" : "wg-intimacy-lock",
                    view.LockedBelt ? IntimacyCommand.Unlock : IntimacyCommand.Lock);
            if (view.LockedBelt)
                ControlButton("wg-intimacy-safety", IntimacyCommand.SafetyRelease);
        }
        Note("wg-intimacy-gear-hint");
    }
}
