using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._WG.ChatFade;
using Content.Shared._WG.ChatFilters;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.ChatFade;

/// <summary>
/// Fades the floating chat window of the default HUD layout while the cursor is away from it: its background, or with
/// the second option the whole window except the lines that matched a chat filter. It watches where the cursor is
/// each frame and takes no input of its own.
/// </summary>
public sealed partial class WGChatFadeUIController : UIController
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private ResizableChatBox? _box;
    private bool _fadeBackground;
    private bool _fadeAll;

    /// <summary>Seconds the cursor has been away from the chat window.</summary>
    private float _awayFor;

    /// <summary>What the controls were last set to: the fade for the background, and for the tabs and input line.</summary>
    private float _shownBackground;
    private float _shownWindow;

    /// <summary>The first line of the log that may carry a fade, or -1 while none does.</summary>
    private int _fadedFrom = -1;

    /// <summary>Which way the fade is going, and where the current leg of it started; see <see cref="WGChatFade.Shown"/>.</summary>
    private bool _fadingOut;
    private float _fromProgress;
    private float _fromShown;

    /// <summary>The fade right now: 0 fully shown, 1 fully faded.</summary>
    public float Progress { get; private set; }

    /// <summary>The fade as it is shown, eased from <see cref="Progress"/>.</summary>
    public float Shown { get; private set; }

    /// <summary>How solid the log's unmatched lines are: 1 while they are fully shown.</summary>
    public float TextAlpha { get; private set; } = 1;

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OnValueChanged(WGChatFadeCVars.FadeBackground, value => _fadeBackground = value, true);
        _cfg.OnValueChanged(WGChatFadeCVars.FadeAll, value => _fadeAll = value, true);
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var box = UIManager.ActiveScreen?.GetWidget<ResizableChatBox>();
        if (box != _box)
            Attach(box);

        if (box == null)
            return;

        // Docked in the cockpit it is a panel of that screen, not a window over the game.
        var away = (_fadeBackground || _fadeAll) && !box.WgCockpitDocked && !IsEngaged(box);
        Advance(box, away, args.DeltaSeconds);
    }

    /// <summary>Follows another chat box, starting from fully shown; the one before is left as it was found.</summary>
    private void Attach(ResizableChatBox? box)
    {
        if (_box is { Disposed: false } old)
        {
            old.WgEntryAdded -= OnEntryAdded;
            Show(old, 0);
        }

        _box = box;
        Progress = 0;
        Shown = 0;
        _fadingOut = false;
        _fromProgress = 0;
        _fromShown = 0;
        _awayFor = 0;
        _shownBackground = 0;
        _shownWindow = 0;
        TextAlpha = 1;
        _fadedFrom = -1;
        if (box != null)
            box.WgEntryAdded += OnEntryAdded;
    }

    /// <summary>
    /// Moves the fade on by <paramref name="deltaSeconds"/> with the cursor <paramref name="away"/> or not, and shows
    /// it on <paramref name="box"/>.
    /// </summary>
    public void Advance(ResizableChatBox box, bool away, float deltaSeconds)
    {
        if (box != _box)
            Attach(box);

        // Its tab bar is made as it enters the tree.
        if (!box.IsInsideTree)
            return;

        // A new leg starts from what is on show now.
        if (away != _fadingOut)
        {
            _fadingOut = away;
            _fromProgress = Progress;
            _fromShown = Shown;
        }

        _awayFor = away ? _awayFor + deltaSeconds : 0;
        Progress = WGChatFade.Step(Progress, away, _awayFor, deltaSeconds);
        Shown = WGChatFade.Shown(Progress, away, _fromProgress, _fromShown);
        Show(box, Shown);
    }

    /// <summary>
    /// Whether the player is using the chat window: the cursor is over it, it has the keyboard, one of its popups is
    /// open, or it is flashing at a refused message.
    /// </summary>
    private bool IsEngaged(ResizableChatBox box)
    {
        var input = box.ChatInput;
        var hovered = UIManager.CurrentlyHovered;
        return IsInside(hovered, box)
               || IsInPopup(hovered)
               || IsInside(UIManager.KeyboardFocused, box)
               || input.ChannelSelector.Popup.Visible
               || input.FilterButton.Popup.Visible
               || input.WgHelpButton.Popup.Visible
               || input.WgFlashing;
    }

    private static bool IsInside(Control? control, Control ancestor)
    {
        for (var at = control; at != null; at = at.Parent)
        {
            if (at == ancestor)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the cursor is in a popup. A tab's settings and the chat's other menus open outside the window, and it
    /// shouldn't fade from under them; any other menu keeps it shown too, which costs nothing.
    /// </summary>
    private static bool IsInPopup(Control? control)
    {
        for (var at = control; at != null; at = at.Parent)
        {
            if (at is Popup)
                return true;
        }

        return false;
    }

    /// <summary>Shows a fade of <paramref name="eased"/>, already eased, on the box.</summary>
    private void Show(ResizableChatBox box, float eased)
    {
        // The background follows either option. The player's own opacity is its ceiling; the stock handler sets it
        // on this same style box, and on a new one when the setting changes, so it is set every frame of a fade.
        if ((eased > 0 || _shownBackground > 0) && box.ChatWindowPanel.PanelOverride is StyleBoxFlat flat)
        {
            flat.BackgroundColor = flat.BackgroundColor.WithAlpha(
                WGChatFade.Background(_cfg.GetCVar(CCVars.ChatWindowOpacity), eased));
            _shownBackground = eased;
        }

        // The rest only fades with the whole window, and not while its log is in the pop-out window.
        var whole = _fadeAll && !box.WgLogPoppedOut ? eased : 0;
        var solid = WGChatFade.Window(whole);
        if (whole != _shownWindow)
        {
            box.WgTabBar.Modulate = Color.White.WithAlpha(solid);
            // A refused message tints the input line itself while it flashes.
            if (!box.ChatInput.WgFlashing)
            {
                box.ChatInput.Modulate = Color.White.WithAlpha(solid);
                _shownWindow = whole;
            }
        }

        SetTextAlpha(box.WgLog, solid);
    }

    /// <summary>
    /// Fades the log's unmatched lines to <paramref name="alpha"/>. While the fade moves, only the newest lines that
    /// can be on show follow it; the older ones catch up once it settles, fully faded or fully shown. A line that
    /// matched a chat filter is left alone, so it stays as bright as ever.
    /// </summary>
    private void SetTextAlpha(OutputPanel log, float alpha)
    {
        var settled = alpha >= 1 || alpha <= WGChatFade.FadedWindow;
        if (alpha == TextAlpha || !settled && MathF.Abs(alpha - TextAlpha) < WGChatFade.TextStep)
            return;

        if (_fadedFrom < 0)
        {
            // The newest lines are what is on show once the log follows the chat again.
            log.ScrollToBottom();
            _fadedFrom = Math.Max(0, log.EntryCount - WGChatFade.Tail);
        }

        _fadedFrom = Math.Min(_fadedFrom, log.EntryCount);
        var from = settled ? _fadedFrom : Math.Max(_fadedFrom, log.EntryCount - WGChatFade.VisibleLines(log.Height));
        var restore = alpha >= 1;
        for (var i = from; i < log.EntryCount; i++)
        {
            var line = log.GetMessage(i);
            if (restore ? WGChatFade.IsFaded(line) : !WGChatFilterMatcher.IsHit(line))
                log.SetMessage(i, WGChatFade.Scale(line, alpha), tagsAllowed: null);
        }

        TextAlpha = alpha;
        if (restore)
            _fadedFrom = -1;
    }

    /// <summary>A line that arrives while the text is faded is faded to match, unless it matched a filter.</summary>
    private void OnEntryAdded()
    {
        if (TextAlpha >= 1 || _box is not { Disposed: false } box)
            return;

        var log = box.WgLog;
        if (log.EntryCount == 0)
            return;

        // The log was cleared and is being filled again: every line in it is new, and faded as it arrives.
        if (log.EntryCount == 1)
            _fadedFrom = 0;

        var line = log.GetMessage(^1);
        if (!WGChatFilterMatcher.IsHit(line))
            log.SetMessage(^1, WGChatFade.Scale(line, TextAlpha), tagsAllowed: null);
    }
}
