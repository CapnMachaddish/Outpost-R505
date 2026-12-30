using Content.Shared._WG.TitleScreen;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI;

public sealed partial class LobbyGui
{
    /// <summary>How far the test merge box runs on past the menu column, in UI units: about an inch.</summary>
    public const float TestMergeReach = 96f;

    /// <summary>The least room left between the test merge box and the character preview.</summary>
    private const float TestMergeGap = 8f;

    /// <summary>Hands the text title to the wordmark, lights the menu and charges the neon rule on joining or readying up.</summary>
    private void InitializeTitleScreen()
    {
        TitleWordmark.Fallback = ServerName;
        TitleWordmark.Rule = TitleRule;
        WordmarkOverlay.Wordmark = TitleWordmark;
        SetAnchorPreset(WordmarkOverlay, LayoutPreset.Wide);
        MenuGlow.Follow(LobbyHousing);
        ReadyButton.OnPressed += _ =>
        {
            // The toggle has already flipped: a press that leaves it up is the player unreadying.
            if (!ReadyButton.ToggleMode || ReadyButton.Pressed)
                TitleRule.PlayIfEnabled(WGNeonEffect.Charge);
        };
    }

    /// <summary>Sets the lobby title: the pixel wordmark for Wolfgate's own name where the skin has it, else the text.</summary>
    public void SetTitle(string title)
    {
        ServerName.SetMessage(FormattedMessage.FromUnformatted(title));
        TitleWordmark.Title = title;
    }

    /// <summary>
    /// Keeps the menu's copy of the countdown and the test merge box's width in step with the character column, and the
    /// text fields in step with the skin.
    /// </summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        SyncCountdown();
        SyncTestMergeWidth();
        SyncFields();
    }

    /// <summary>Lines the test merge box up with the menu's left edge and runs it on to the right, short of the character.</summary>
    public void SyncTestMergeWidth()
    {
        var reach = 0f;
        if (CharacterHero.Visible)
        {
            var room = CharacterPreview.GlobalPosition.X - (LobbyMenu.GlobalPosition.X + LobbyMenu.Width) - TestMergeGap;
            reach = MathF.Floor(Math.Clamp(room, 0f, TestMergeReach));
        }

        var margin = new Thickness(LobbyHousing.Margin.Left, TestMerges.Margin.Top, -reach, 0);
        if (TestMerges.Margin != margin)
            TestMerges.Margin = margin;
    }

    /// <summary>Shows the round start countdown in the menu while the character column, which normally holds it, is hidden.</summary>
    public void SyncCountdown()
    {
        var text = StartTime.Text ?? string.Empty;
        if (MenuStartTime.Text != text)
            MenuStartTime.Text = text;
        MenuStartTime.Visible = _countdownShown && !CharacterHero.Visible && text.Length > 0;
    }
}
