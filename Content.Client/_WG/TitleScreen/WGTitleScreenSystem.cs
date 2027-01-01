using Content.Client.GameTicking.Managers;
using Content.Shared._WG.TitleScreen;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>Keeps the server's shift status and test merges, and writes the shift details into the window title.</summary>
/// <remarks>The title is rebuilt each minute for the shift clock.</remarks>
public sealed partial class WGTitleScreenSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TitleWindowManager _titleWindow = default!;
    [Dependency] private ClientGameTicker _ticker = default!;

    /// <summary>The last status the server sent, if any.</summary>
    public WGServerStatusEvent? Status { get; private set; }

    /// <summary>The test merges this build carries.</summary>
    public IReadOnlyList<WGTestMergeEntry> TestMerges { get; private set; } = Array.Empty<WGTestMergeEntry>();

    /// <summary>Raised when the test merge list arrives.</summary>
    public event Action? TestMergesChanged;

    /// <summary>How the lobby title's neon rule behaves, as the server last said.</summary>
    public WGNeonSettings NeonSettings { get; private set; } = new();

    /// <summary>Raised when the panel sets an effect off for everyone.</summary>
    public event Action<WGNeonEffect>? NeonTriggered;

    /// <summary>How the lobby title's letters behave, as the server last said.</summary>
    public WGLetterSettings LetterSettings { get; private set; } = new();

    /// <summary>Raised when the letters' settings arrive.</summary>
    public event Action? LettersChanged;

    /// <summary>Raised when the panel plays a reaction for everyone.</summary>
    public event Action<WGLetterReaction>? LetterTriggered;

    /// <summary>Raised when the panel clicks a letter for everyone.</summary>
    public event Action<WGLetterReaction, int>? LetterPressed;

    /// <summary>What the panel set for the title screen's text fields, as the server last said.</summary>
    public WGTitleFieldSettings FieldSettings { get; private set; } = new();

    /// <summary>Raised when the fields' values arrive.</summary>
    public event Action? FieldsChanged;

    /// <summary>What the title was last built from, so it is only rebuilt when that changes.</summary>
    private (WGServerStatusEvent? Status, bool Started, long Minutes)? _shownFor;

    /// <summary>Listens for the status, test merges, neon, letter and field settings the server sends.</summary>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGServerStatusEvent>(ev => Status = ev);
        SubscribeNetworkEvent<WGTestMergesEvent>(ev => SetTestMerges(ev.Merges));
        SubscribeNetworkEvent<WGNeonSettingsEvent>(ev => NeonSettings = ev.Settings);
        SubscribeNetworkEvent<WGNeonTriggerEvent>(ev => NeonTriggered?.Invoke(ev.Effect));
        SubscribeNetworkEvent<WGLetterSettingsEvent>(ev => SetLetterSettings(ev.Settings));
        SubscribeNetworkEvent<WGLetterTriggerEvent>(ev => LetterTriggered?.Invoke(ev.Reaction));
        SubscribeNetworkEvent<WGLetterPressEvent>(ev => LetterPressed?.Invoke(ev.Reaction, ev.Letter));
        SubscribeNetworkEvent<WGTitleFieldsEvent>(ev => SetFieldSettings(ev.Settings));
    }

    /// <summary>Takes the fields' values and tells the lobby.</summary>
    public void SetFieldSettings(WGTitleFieldSettings settings)
    {
        FieldSettings = settings;
        FieldsChanged?.Invoke();
    }

    /// <summary>Takes the letters' settings and tells the title.</summary>
    public void SetLetterSettings(WGLetterSettings settings)
    {
        LetterSettings = settings;
        LettersChanged?.Invoke();
    }

    /// <summary>Replaces the test merge list and tells the lobby panel.</summary>
    public void SetTestMerges(IReadOnlyList<WGTestMergeEntry> merges)
    {
        TestMerges = merges;
        TestMergesChanged?.Invoke();
    }

    /// <summary>Clears the window title's shift details.</summary>
    public override void Shutdown()
    {
        base.Shutdown();
        _shownFor = null;
        _titleWindow.SetDetails(null);
    }

    /// <summary>Rebuilds the window title when the shift clock reaches a new minute or the status changes.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var key = (Status, _ticker.IsGameStarted, (long) Elapsed().TotalMinutes);
        if (_shownFor == key)
            return;

        _shownFor = key;
        _titleWindow.SetDetails(Details());
    }

    private TimeSpan Elapsed()
    {
        var elapsed = _timing.CurTime - _ticker.RoundStartTimeSpan;
        return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
    }

    /// <summary>"Shift #510 · 1h 19m · 75 Players · DEFCON 4", or null before the server has said.</summary>
    private string? Details()
    {
        if (Status is not { } status)
            return null;

        var parts = new List<string>();
        if (_ticker.IsGameStarted)
        {
            if (status.RoundId > 0)
                parts.Add(Loc.GetString("wg-title-screen-shift", ("round", status.RoundId)));
            var elapsed = Elapsed();
            parts.Add(Loc.GetString("wg-title-screen-duration",
                ("hours", (int) elapsed.TotalHours),
                ("minutes", elapsed.Minutes)));
        }
        else
        {
            parts.Add(Loc.GetString("wg-title-screen-lobby"));
        }

        parts.Add(Loc.GetString("wg-title-screen-players", ("count", status.PlayerCount)));
        // Only during a shift: after a restart the last status can still carry the old one until the next arrives.
        if (_ticker.IsGameStarted && status.Defcon is { } defcon)
            parts.Add(Loc.GetString("wg-title-screen-defcon", ("level", defcon)));

        return string.Join(Loc.GetString("wg-title-screen-separator"), parts);
    }
}
