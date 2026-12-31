using System.Diagnostics.CodeAnalysis;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._WG.Savings;

/// <summary>
/// Counts the minutes a new character is played: one for each check that finds its player in a living body.
/// </summary>
public sealed partial class WGSavingsSystem
{
    [Dependency] private IServerPreferencesManager _prefs = default!;

    /// <summary>How many minutes are counted before they are saved with the character.</summary>
    private const int SaveEvery = 5;

    private TimeSpan _nextMinute;

    /// <summary>Minutes each character has played that aren't saved yet. They outlast a round, a disconnect and a new body.</summary>
    private readonly Dictionary<(NetUserId User, int Slot), int> _unsaved = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextMinute)
            return;

        _nextMinute = _timing.CurTime + TimeSpan.FromMinutes(1);
        CountMinute();
    }

    /// <summary>Counts a minute for every new character whose player is in a living body now.</summary>
    public void CountMinute()
    {
        if (_side.IsSide)
            return;

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } body || !HasComp<BankAccountComponent>(body) || _mobState.IsDead(body))
                continue;

            var user = session.UserId;
            if (!TryGetCharacter(user, out var slot, out var profile) || !WGStartingMoney.IsMarked(profile))
                continue;

            var minutes = _unsaved.GetValueOrDefault((user, slot)) + 1;
            _unsaved[(user, slot)] = minutes;

            // A payment being saved would be undone by a save of the character as it is now.
            if (minutes < SaveEvery || _bank.ViperPaymentPending(user))
                continue;

            _unsaved.Remove((user, slot));
            SaveCharacter(user, slot, WGStartingMoney.Play(profile, minutes));
        }
    }

    private bool TryGetCharacter(NetUserId user, out int slot, [NotNullWhen(true)] out HumanoidCharacterProfile? profile)
    {
        slot = 0;
        profile = null;
        if (!_prefs.TryGetCachedPreferences(user, out var prefs))
            return false;

        slot = prefs.SelectedCharacterIndex;
        profile = prefs.SelectedCharacter as HumanoidCharacterProfile;
        return profile != null;
    }

    private async void SaveCharacter(NetUserId user, int slot, HumanoidCharacterProfile profile)
    {
        try
        {
            await _prefs.SetProfile(user, slot, profile);
        }
        catch (Exception e)
        {
            Log.Error($"Saving the play time of a new character of {user} failed: {e}");
        }
    }
}
