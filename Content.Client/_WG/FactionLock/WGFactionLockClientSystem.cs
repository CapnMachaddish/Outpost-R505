using System.Diagnostics.CodeAnalysis;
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
public sealed class WGFactionLockClientSystem : EntitySystem
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private JobRequirementsManager _requirements = default!;

    private readonly Dictionary<int, string> _locks = new();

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
        if (e.NewLevel == ClientRunLevel.Initialize)
            _locks.Clear();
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

    /// <summary>Returns whether <paramref name="profile"/> may play <paramref name="job"/>, with a localized reason when blocked.</summary>
    public bool IsAllowed(JobPrototype job, HumanoidCharacterProfile? profile, [NotNullWhen(false)] out FormattedMessage? reason)
    {
        reason = null;
        var locked = GetLock(profile);
        if (WGFactionLockPolicy.IsAllowed(locked, job.AssignedCompany.Id))
            return true;

        var attempted = WGFactionLockPolicy.LockedFactionOf(job.AssignedCompany.Id) ?? job.AssignedCompany.Id;
        reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-faction-lock-disallowed",
            ("locked", WGFactionLockPolicy.DisplayName(locked!, _prototypes)),
            ("attempted", WGFactionLockPolicy.DisplayName(attempted, _prototypes))));
        return false;
    }
}
