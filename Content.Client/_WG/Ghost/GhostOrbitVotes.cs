using System.Linq;
using Content.Client.UserInterface.Screens;
using Content.Client.Voting.UI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The votes at the top left, as the ghost menu sees them: where they stand, and a way to lift them over the menu where it
/// can't keep clear of them.
/// </summary>
public sealed class GhostOrbitVotes(IUserInterfaceManager ui)
{
    /// <summary>The votes lifted over the menu, with the container they came from, where they stood in it and how clear they were.</summary>
    private readonly List<(VotePopup Vote, Control Home, UIBox2 Box, Color Modulate)> _lifted = new();

    /// <summary>Whether the votes stand over the menu now.</summary>
    public bool Lifted => _lifted.Count > 0;

    /// <summary>The space all running votes take up, or null when there are none on screen.</summary>
    public UIBox2? Space()
    {
        // A vote that ended or was put up anew leaves the tree.
        _lifted.RemoveAll(lifted => lifted.Vote.Parent != ui.PopupRoot);

        // One that came up this frame has no place yet and doesn't count.
        return GhostOrbitRoom.Around(Standing().Select(vote => GhostOrbitRoom.Shown(vote)).Concat(_lifted.Select(lifted => (UIBox2?) lifted.Box)));
    }

    /// <summary>Puts every vote over the windows, where it stands.</summary>
    public void Lift()
    {
        foreach (var vote in Standing().ToList())
        {
            if (vote.Parent is not { } home || GhostOrbitRoom.Shown(vote) is not { } box)
                continue;

            _lifted.Add((vote, home, box, vote.Modulate));
            vote.Orphan();
            ui.PopupRoot.AddChild(vote);
            LayoutContainer.SetMarginLeft(vote, box.Left);
            LayoutContainer.SetMarginRight(vote, box.Right);
            LayoutContainer.SetMarginTop(vote, box.Top);
            LayoutContainer.SetMarginBottom(vote, box.Bottom);
            vote.Modulate = Color.White;
        }
    }

    /// <summary>Puts the votes back among the rest of the screen.</summary>
    public void Lower()
    {
        foreach (var (vote, home, _, modulate) in _lifted)
        {
            if (vote.Parent != ui.PopupRoot)
                continue;

            vote.Orphan();
            vote.Modulate = modulate;
            home.AddChild(vote);
        }

        _lifted.Clear();
    }

    private IEnumerable<VotePopup> Standing()
    {
        var menu = ui.ActiveScreen switch
        {
            DefaultGameScreen game => game.VoteMenu,
            SeparatedChatGameScreen separated => separated.VoteMenu,
            _ => null,
        };
        return menu?.Children.OfType<VotePopup>() ?? Enumerable.Empty<VotePopup>();
    }
}
