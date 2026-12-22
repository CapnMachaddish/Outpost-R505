using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared._WG.FactionLock;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.FactionLock;

/// <summary>Caches the local player's per-character faction locks and checks job eligibility for the UI.</summary>
public sealed partial class WGFactionLockClientSystem : EntitySystem
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private JobRequirementsManager _requirements = default!;

    private readonly Dictionary<int, string> _locks = new();
    private WGFactionLockWarningWindow? _warning;

    /// <summary>Current locked faction ids by character slot.</summary>
    public IReadOnlyDictionary<int, string> Locks => _locks;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGFactionLockState>(OnState);
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _client.RunLevelChanged -= OnRunLevelChanged;
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs e)
    {
        if (e.NewLevel != ClientRunLevel.Initialize)
            return;
        _locks.Clear();
        _warning?.Close();
        _warning = null;
    }

    private void OnState(WGFactionLockState ev)
    {
        _locks.Clear();
        foreach (var (slot, faction) in ev.Locks)
            _locks[slot] = faction;
        _requirements.NotifyFactionLockUpdated();
    }

    /// <summary>Returns the locked faction id for <paramref name="profile"/> (or the selected character if null), or null.</summary>
    public string? GetLock(HumanoidCharacterProfile? profile)
    {
        if (_preferences.Preferences is not { } prefs)
            return null;
        int slot;
        if (profile != null && prefs.IndexOfCharacter(profile) is >= 0 and var found)
            slot = found;
        else
            slot = prefs.SelectedCharacterIndex;
        return _locks.TryGetValue(slot, out var faction) ? faction : null;
    }

    /// <summary>
    /// Runs <paramref name="proceed"/> at once, or after the player confirms a warning when spawning as one of
    /// <paramref name="jobs"/> would lock the selected, still unlocked character to a faction.
    /// </summary>
    public void ConfirmJobs(IEnumerable<string> jobs, Action proceed)
    {
        var locking = new List<(string Job, string Faction)>();
        if (GetLock(null) == null)
        {
            foreach (var id in jobs.Distinct())
            {
                if (_prototypes.TryIndex<JobPrototype>(id, out var job) &&
                    WGFactionLockPolicy.LockedFactionOf(job.AssignedCompany.Id) is { } faction)
                    locking.Add((job.LocalizedName, WGFactionLockPolicy.DisplayName(faction, _prototypes)));
            }
        }
        if (locking.Count == 0)
        {
            proceed();
            return;
        }

        _warning?.Close();
        _warning = new WGFactionLockWarningWindow(_preferences.Preferences?.SelectedCharacter.Name ?? string.Empty, locking, proceed);
        _warning.OpenCentered();
    }

    /// <summary>Like <see cref="ConfirmJobs"/>, for every job the selected character has any priority set for.</summary>
    public void ConfirmPriorities(Action proceed)
    {
        var jobs = _preferences.Preferences?.SelectedCharacter is HumanoidCharacterProfile profile
            ? profile.JobPriorities.Where(entry => entry.Value != JobPriority.Never).Select(entry => entry.Key.Id)
            : Enumerable.Empty<string>();
        ConfirmJobs(jobs, proceed);
    }

    /// <summary>Returns whether <paramref name="profile"/> may play <paramref name="job"/>, with a localized reason when blocked.</summary>
    public bool IsAllowed(JobPrototype job, HumanoidCharacterProfile? profile, [NotNullWhen(false)] out FormattedMessage? reason)
    {
        reason = null;
        var locked = GetLock(profile);
        if (WGFactionLockPolicy.IsAllowed(locked, job))
            return true;

        if (WGFactionLockPolicy.IsCommandPost(job))
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-faction-lock-disallowed-command",
                ("locked", WGFactionLockPolicy.DisplayName(locked!, _prototypes))));
            return false;
        }

        var attempted = WGFactionLockPolicy.LockedFactionOf(job.AssignedCompany.Id) ?? job.AssignedCompany.Id;
        reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-faction-lock-disallowed",
            ("locked", WGFactionLockPolicy.DisplayName(locked!, _prototypes)),
            ("attempted", WGFactionLockPolicy.DisplayName(attempted, _prototypes))));
        return false;
    }
}
