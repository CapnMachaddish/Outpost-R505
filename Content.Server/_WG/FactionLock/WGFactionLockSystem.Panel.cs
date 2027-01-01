using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Companies;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._WG.FactionLock;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.FactionLock;

/// <summary>The staff panel for faction locks: opens it, reads what it shows and keeps the open ones true.</summary>
public sealed partial class WGFactionLockSystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGCompanySystem _companies = default!;

    private static readonly TimeSpan PanelInterval = TimeSpan.FromSeconds(2);

    private readonly Dictionary<ICommonSession, WGFactionLockEui> _panels = new();

    /// <summary>Players whose locks or characters changed without staff since the panels last looked.</summary>
    private readonly HashSet<NetUserId> _stale = new();

    private TimeSpan _panelTimer;

    /// <summary>The panels that are open, one for each staff member.</summary>
    public IReadOnlyCollection<WGFactionLockEui> Panels => _panels.Values;

    /// <summary>
    /// Opens the faction lock panel for a staff member, on a player if one is named, or turns the one they have open to
    /// that player. Does nothing without the right to look.
    /// </summary>
    public void OpenPanel(ICommonSession staff, NetUserId? user = null, string? username = null)
    {
        if (!CanLook(staff))
            return;

        if (_panels.TryGetValue(staff, out var panel))
            panel.SendMessage(new WGFactionLockFrontMessage());
        else
            _eui.OpenEui(panel = new WGFactionLockEui(this), staff);

        if (user is { } picked)
            panel.Select(picked, username);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_panels.Count == 0)
            return;

        _panelTimer += TimeSpan.FromSeconds(frameTime);
        if (_panelTimer < PanelInterval)
            return;

        _panelTimer = TimeSpan.Zero;
        foreach (var panel in _panels.Values.ToArray())
            panel.Refresh(panel.User is { } user && _stale.Contains(user));
        _stale.Clear();
    }

    /// <summary>Called by a panel that has opened.</summary>
    public void PanelOpened(WGFactionLockEui panel) => _panels[panel.Player] = panel;

    /// <summary>Called by a panel that has closed.</summary>
    public void PanelClosed(WGFactionLockEui panel)
    {
        if (_panels.TryGetValue(panel.Player, out var open) && open == panel)
            _panels.Remove(panel.Player);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (!_panels.TryGetValue(args.Player, out var panel))
            return;
        if (CanLook(args.Player))
            panel.StateDirty();
        else
            panel.Close();
    }

    private void ReloadPanels(NetUserId user)
    {
        foreach (var panel in _panels.Values.ToArray())
        {
            if (panel.User == user)
                panel.Reload();
        }
    }

    private void MarkStale(NetUserId user)
    {
        if (_panels.Count > 0)
            _stale.Add(user);
    }

    /// <summary>Where a player is, and the slot they play in the round or have selected in the lobby.</summary>
    public (WGFactionLockPlace Place, int? Slot) PlaceOf(NetUserId user)
    {
        if (!_players.TryGetSessionById(user, out var session))
            return (WGFactionLockPlace.Offline, null);
        return _ticker.UserHasJoinedGame(user)
            ? (WGFactionLockPlace.Round, _companies.PlayedSlot(session))
            : (WGFactionLockPlace.Lobby, _preferences.GetPreferencesOrNull(user)?.SelectedCharacterIndex);
    }

    /// <summary>The username of an account, or its id when nobody knows one.</summary>
    public async Task<string> NameOfAsync(NetUserId user)
    {
        if (_players.TryGetPlayerData(user, out var data))
            return data.UserName;
        return (await _db.GetPlayerRecordByUserId(user))?.LastSeenUserName ?? user.ToString();
    }

    /// <summary>What the panel shows of a player: every character with its lock, and what staff changed lately.</summary>
    public async Task<(List<WGFactionLockCharacter> Characters, List<WGFactionLockChange> Changes)> ReadPlayerAsync(NetUserId user)
    {
        var entries = await ReadLocksAsync(user);
        var profiles = entries.Count == 0
            ? null
            : (_preferences.GetPreferencesOrNull(user) ?? await _db.GetPlayerPreferencesAsync(user, default))?.Characters;
        var characters = new List<WGFactionLockCharacter>();
        foreach (var entry in entries)
        {
            var profile = profiles?.GetValueOrDefault(entry.Slot) as HumanoidCharacterProfile;
            var job = profile?.JobPriorities
                .Where(priority => priority.Value != JobPriority.Never)
                .OrderByDescending(priority => priority.Value)
                .ThenBy(priority => priority.Key.Id, StringComparer.Ordinal)
                .Select(priority => priority.Key.Id)
                .FirstOrDefault();
            characters.Add(new WGFactionLockCharacter(entry.Slot, entry.ProfileId, entry.CharacterName,
                profile?.Species.ToString() ?? string.Empty, job, entry.Faction));
        }
        return (characters, await ReadChangesAsync(user));
    }

    /// <summary>Accounts with this text in their username, those that start with it first. Empty for a text that is too short.</summary>
    public async Task<List<WGFactionLockAccount>> FindAccountsAsync(string text, int limit)
    {
        text = text.Trim();
        if (text.Length < WGFactionLockPanel.MinSearch)
            return new List<WGFactionLockAccount>();
        return (await _db.FindFactionLockAccountsAsync(text, limit))
            .Select(account => new WGFactionLockAccount(new NetUserId(account.User), account.Username))
            .ToList();
    }
}
