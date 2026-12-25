using Content.Shared._NF.Interaction.Systems;

namespace Content.Server._WG.SafetyDepositBox;

public sealed partial class SafetyDepositBoxSystem
{
    [Dependency] private HandPlaceholderSystem _placeholders = default!;

    /// <summary>
    /// Puts a box in a free hand, or in a cyborg's empty gripper hand. False if it stays on the floor.
    /// </summary>
    private bool GiveBox(EntityUid player, EntityUid box)
    {
        if (!TerminatingOrDeleted(player) && (_placeholders.WgTryPickup(player, box) || _hands.TryPickupAnyHand(player, box)))
            return true;

        _transform.SetLocalRotation(box, Angle.Zero);
        return false;
    }

    /// <summary>The popup for a box handed out, which says so if it is on the floor. One popup, as for a withdrawal.</summary>
    private string BoxPopup(string text, bool held)
    {
        return held ? text : $"{text} {Loc.GetString("safety-deposit-console-box-on-floor")}";
    }
}
