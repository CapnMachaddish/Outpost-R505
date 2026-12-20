using Content.Shared.Administration;
using Robust.Shared.Network;

namespace Content.Server._WG.AHelpTickets;

public sealed partial class AHelpTicketSystem
{
    /// <summary>
    /// A Mentor Help ticket sent to staff, as a line of the player's ahelp: added to their open ticket, or opening one
    /// that waits for staff like a player's first line.
    /// </summary>
    public void WGMentorHelpLine(NetUserId player, string senderName, string text)
    {
        if (!_open.ContainsKey(player))
            Open(player, DateTime.UtcNow);

        OnLine(player, AHelpLineSource.System, SharedBwoinkSystem.SystemUserId, senderName, text, false);
    }
}
