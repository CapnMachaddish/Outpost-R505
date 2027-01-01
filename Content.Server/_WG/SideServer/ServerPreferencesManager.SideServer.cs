using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.SideServer;
using Content.Shared._WG.SideServer;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>Waits for the payments and chemical transfers of a player's characters that are being saved.</summary>
    Task WaitForTransfers(NetUserId user);

    /// <summary>
    /// Changes the augments or cyborg modules of a character, online or not, and nothing else of it. Unlike
    /// <see cref="EditProfile"/> it also reaches a character whose account a side server holds: a loss on the main server
    /// can't be dodged by going there. A change that can't be saved is thrown.
    /// </summary>
    /// <param name="edit">Called once at most. Returns the changed profile, or null to leave it alone.</param>
    /// <returns>Whether it was changed.</returns>
    Task<bool> EditHardware(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public async Task WaitForTransfers(NetUserId user)
    {
        await WaitForViperPayment(user);
        await WaitForChemicalWrites(user, CancellationToken.None);
    }

    /// <summary>How often <see cref="EditHardware"/> tries, a second apart, while the account is on its way between servers.</summary>
    private const int HardwareTries = 10;

    /// <inheritdoc/>
    public async Task<bool> EditHardware(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        if (_wgSide.Role != WGSideRole.Main)
            return await EditProfile(user, slot, edit);

        // The edit may have effects of its own, so a later try uses what it made of the profile the first time.
        var asked = false;
        HumanoidCharacterProfile? changed = null;
        HumanoidCharacterProfile? Once(HumanoidCharacterProfile latest)
        {
            if (asked)
                return changed == null ? null : latest.WithAugmentsOf(changed);

            asked = true;
            return changed = edit(latest);
        }

        for (var tries = 1; ; tries++)
        {
            if (await _wgSide.Hold(user))
            {
                try
                {
                    return await EditHeldProfile(user, slot, Once, 0);
                }
                finally
                {
                    _ = _wgSide.Release(user);
                }
            }

            if (await _db.HeldBySide(user) && await EditHardwareElsewhere(user, slot, Once) is { } done)
                return done;

            if (tries >= HardwareTries)
                throw new WGLeaseLostException($"The augments or modules of {user}'s character {slot} could not be changed: the account is neither this server's nor a side server's.");

            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>Null if the side server let go of the account before the change was saved.</summary>
    private async Task<bool?> EditHardwareElsewhere(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        while (_chemicalWrites.TryGetValue((user, slot), out var other))
            await other.Task;

        // A player who comes here meanwhile loads their characters after the change.
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _chemicalWrites.Add((user, slot), writing);
        try
        {
            var stored = await _db.GetPlayerPreferencesAsync(user, default);
            if (stored?.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile || edit(profile) is not { } saved)
                return false;

            return await _db.SaveHardware(user, slot, saved) ? true : null;
        }
        finally
        {
            _chemicalWrites.Remove((user, slot));
            writing.SetResult();
        }
    }

    /// <summary>
    /// What a client may not decide about a character it saves: which purse its balance is of, and on a side server its
    /// name, as standing with the contractors is kept under the name.
    /// </summary>
    private HumanoidCharacterProfile WGSideEdit(HumanoidCharacterProfile sent, HumanoidCharacterProfile? stored)
    {
        if (stored != null)
        {
            var kept = sent.WithPurse(stored.Purse, stored.BankBalance);
            return _wgSide.IsSide ? kept.WithName(stored.Name) : kept;
        }

        return sent.WithPurse(_wgSide.Purse, _wgSide.Purse switch
        {
            WGPurse.Bank => sent.BankBalance,
            WGPurse.Wallet => _wgSide.WalletStart,
            _ => WGPurseRules.Plenty,
        });
    }

    private bool WGHasOldMoney(PlayerPreferences? prefs)
    {
        return _wgSide.IsSide && prefs != null
               && prefs.Characters.Values.Any(c => c is HumanoidCharacterProfile profile && profile.Purse != _wgSide.Purse);
    }

    private void WGTellSide(NetUserId user, LocId message)
    {
        if (_playerManager.TryGetSessionById(user, out var session))
            _entityManager.System<SharedPopupSystem>().PopupCursor(Loc.GetString(message), session, PopupType.MediumCaution);
    }
}
