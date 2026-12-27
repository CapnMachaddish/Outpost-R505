using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared._WG.FactionLock;
using Content.Shared.Eui;
using Robust.Shared.Network;

namespace Content.Server._WG.FactionLock;

/// <summary>Server half of one staff member's faction lock panel: whom it shows, and what they do there.</summary>
public sealed partial class WGFactionLockEui : BaseEui
{
    [Dependency] private ILogManager _logs = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    /// <summary>Accounts a search in the window returns at most.</summary>
    private const int MaxFound = 30;

    private readonly WGFactionLockSystem _locks;
    private string _username = string.Empty;
    private List<WGFactionLockCharacter>? _characters;
    private List<WGFactionLockChange> _changes = new();
    private (WGFactionLockPlace, int?) _place;
    private string _result = string.Empty;
    private bool _resultError;

    /// <summary>Counts the reads, so the answer of an earlier one is dropped.</summary>
    private int _reads;

    /// <summary>The player shown; null until one is picked.</summary>
    public NetUserId? User { get; private set; }

    public WGFactionLockEui(WGFactionLockSystem locks)
    {
        IoCManager.InjectDependencies(this);
        _locks = locks;
    }

    public override void Opened()
    {
        base.Opened();
        _locks.PanelOpened(this);
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _locks.PanelClosed(this);
    }

    public override EuiStateBase GetNewState()
    {
        // States are sent later than they are asked for; the rights may be gone by now.
        if (!_locks.CanLook(Player))
            return new WGFactionLockEuiState();

        var state = new WGFactionLockEuiState
        {
            User = User,
            Username = _username,
            Characters = _characters,
            Changes = _changes,
            CanChange = _locks.CanChange(Player),
            Result = _result,
            ResultError = _resultError,
        };
        if (User is { } user)
            (state.Place, state.ActiveSlot) = _place = _locks.PlaceOf(user);
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown)
            return;

        if (!_locks.CanLook(Player))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case WGFactionLockSelectMessage select:
                Select(select.User);
                break;
            case WGFactionLockFindMessage find:
                Guard(Find(find.Name ?? string.Empty));
                break;
            case WGFactionLockSearchMessage search:
                Guard(Search(search.Text ?? string.Empty));
                break;
            case WGFactionLockSetMessage set:
                Guard(Set(set));
                break;
            case WGFactionLockClearAllMessage clear:
                Guard(ClearAll(clear));
                break;
        }
    }

    /// <summary>Shows a player.</summary>
    public void Select(NetUserId user, string? username = null)
    {
        if (User != user)
        {
            _characters = null;
            _changes = new List<WGFactionLockChange>();
            _username = string.Empty;
            _result = string.Empty;
        }

        User = user;
        if (username != null)
            _username = username;
        StateDirty();
        Reload();
    }

    /// <summary>Reads the player's characters again and sends them.</summary>
    public void Reload()
    {
        if (!IsShutDown)
            Guard(Read());
    }

    /// <summary>Looks whether the player has moved between lobby and round, joined or left.</summary>
    public void Refresh(bool stale)
    {
        if (User is { } user && (stale || _locks.PlaceOf(user) != _place))
            Reload();
    }

    private async Task Read()
    {
        if (User is not { } user)
            return;

        var read = ++_reads;
        try
        {
            var username = _username.Length > 0 ? _username : await _locks.NameOfAsync(user);
            var (characters, changes) = await _locks.ReadPlayerAsync(user);
            if (read != _reads || IsShutDown)
                return;

            _username = username;
            _characters = characters;
            _changes = changes;
            StateDirty();
        }
        catch (Exception e)
        {
            _logs.GetSawmill("wg.factionlock").Error($"Reading the faction locks of {user} for {Player.Name} failed: {e}");
            if (read != _reads || IsShutDown)
                return;

            _characters ??= new List<WGFactionLockCharacter>();
            Finish(false, Loc.GetString("wg-faction-lock-panel-result-error"));
        }
    }

    private async Task Find(string name)
    {
        name = name.Trim();
        if (name.Length == 0)
            return;

        var found = await _locator.LookupIdByNameOrIdAsync(name);
        if (IsShutDown || !_locks.CanLook(Player))
            return;

        if (found == null)
            Finish(false, Loc.GetString("wg-faction-lock-cmd-player-not-found", ("player", name)));
        else
            Select(found.UserId, found.Username);
    }

    private async Task Search(string text)
    {
        var found = await _locks.FindAccountsAsync(text, MaxFound);
        if (!IsShutDown && _locks.CanLook(Player))
            SendMessage(new WGFactionLockFoundMessage(text, found));
    }

    private async Task Set(WGFactionLockSetMessage msg)
    {
        if (!MayChange(msg.User))
            return;

        var username = _username;
        var (outcome, before) = await _locks.ChangeLockAsync(Player, msg.User, username, msg.Slot, msg.Faction, msg.Reason, (msg.ProfileId, msg.Seen));
        if (IsShutDown || User != msg.User)
            return;

        var name = before?.CharacterName ?? string.Empty;
        switch (outcome)
        {
            case WGFactionLockOutcome.Done when msg.Faction == null:
                Finish(true, Loc.GetString("wg-faction-lock-panel-result-cleared", ("name", name)));
                break;
            case WGFactionLockOutcome.Done:
                Finish(true, Loc.GetString("wg-faction-lock-panel-result-set", ("name", name), ("faction", _locks.FactionName(msg.Faction!))));
                break;
            default:
                Finish(false, Loc.GetString($"wg-faction-lock-panel-result-{outcome.ToString().ToLowerInvariant()}"));
                break;
        }
    }

    private async Task ClearAll(WGFactionLockClearAllMessage msg)
    {
        if (!MayChange(msg.User))
            return;

        var username = _username;
        var (outcome, cleared) = await _locks.ClearAllLocksAsync(Player, msg.User, username, msg.Reason);
        if (IsShutDown || User != msg.User)
            return;

        if (outcome == WGFactionLockOutcome.NoRights)
            Finish(false, Loc.GetString("wg-faction-lock-panel-result-norights"));
        else
            Finish(cleared > 0, Loc.GetString("wg-faction-lock-panel-result-cleared-all", ("player", username), ("count", cleared)));
    }

    private bool MayChange(NetUserId user)
    {
        if (!_locks.CanChange(Player))
        {
            Finish(false, Loc.GetString("wg-faction-lock-panel-result-norights"));
            return false;
        }

        // A press meant for the player who was shown before must not land on this one.
        if (User == user && _characters != null)
            return true;

        Finish(false, Loc.GetString("wg-faction-lock-panel-result-changed"));
        return false;
    }

    private void Finish(bool done, string text)
    {
        _result = text;
        _resultError = !done;
        StateDirty();
    }

    /// <summary>Waits for work a message started, and tells the viewer if it failed.</summary>
    private async void Guard(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception e)
        {
            _logs.GetSawmill("wg.factionlock").Error($"The faction lock panel of {Player.Name} failed: {e}");
            if (!IsShutDown)
                Finish(false, Loc.GetString("wg-faction-lock-panel-result-error"));
        }
    }
}
