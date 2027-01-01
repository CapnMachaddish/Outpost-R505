using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server._WG.Augments;
using Content.Server._WG.CyborgModules;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>
    /// Changes the cyborg modules of a character, online or not. A pending contract payment is waited for first, so the
    /// profile <paramref name="edit"/> gets has it. If the save fails, the change is taken back and can be tried again.
    /// </summary>
    /// <param name="edit">Returns the changed profile, or null to leave it alone.</param>
    Task<WGCyborgModuleSave> EditCyborgModules(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit);
}

/// <summary>What became of a change to a character's modules.</summary>
public enum WGCyborgModuleSave : byte
{
    /// <summary>Not saved, or the player's profiles are still loading.</summary>
    Failed,

    /// <summary>There was nothing to change, or no such character.</summary>
    Unchanged,

    Saved,
}

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// Pays out the cyborg modules a client put up for sale, before anything is bought. Only what the stored profile owns
    /// is sold, so a sale sent twice pays once. A module out of its cyborg this shift can't be sold and stays owned.
    /// </summary>
    /// <param name="profile">The profile as the client sent it, which gets the balance after the sales.</param>
    /// <returns>The stored profile after the sales; null for a new character.</returns>
    private HumanoidCharacterProfile? SellCyborgModules(NetUserId userId,
        int character,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        List<WgAugmentCharge> charges)
    {
        // A side server can't take the module away, so it doesn't pay for it.
        if (_wgSide.IsSide || stored == null || profile.CyborgModuleSales.Count == 0)
            return stored;

        var modules = _entityManager.System<WGCyborgModuleSystem>();
        var owned = stored.CyborgModules.ToList();
        var balance = profile.BankBalance;
        foreach (var id in profile.CyborgModuleSales)
        {
            if (!_protos.TryIndex(id, out var sold) || !owned.Contains(id) || !modules.TrySell(new WGAugmentOwner(userId, character), id))
                continue;

            owned.Remove(id);
            var refund = WGCyborgModuleRules.Refund(stored, sold);
            balance += refund;
            _sawmill.Info($"User {userId} sold cyborg module {id} off {profile.Name} for {refund}.");
            WgCharge(charges, profile.Name, Loc.GetString(sold.Name), refund, balance);
        }

        profile = profile.WithBankBalance(balance);
        return stored.WithBankBalance(balance).WithCyborgModules(owned, stored.CyborgModulesFitted);
    }

    /// <summary>
    /// Buys the cyborg modules a client ordered, out of what the augments left, as far as the bank covers them. One already
    /// owned is never bought again.
    /// </summary>
    /// <param name="sent">The profile as the client sent it.</param>
    /// <param name="profile">The profile settled so far, whose balance is the character's.</param>
    /// <param name="stored">The stored profile after the sales.</param>
    /// <returns>Whether the client's copy is out of date.</returns>
    private bool BuyCyborgModules(NetUserId userId,
        int character,
        HumanoidCharacterProfile sent,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        List<WgAugmentCharge> charges)
    {
        if (_wgSide.IsSide)
            return sent.CyborgModuleOrder.Count > 0 || sent.CyborgModuleSales.Count > 0;

        var held = _entityManager.System<BankSystem>().ViperHold(userId, character);
        var owned = stored?.CyborgModules.ToList() ?? new();
        var free = stored?.CyborgModulesFree.ToList() ?? new();
        var balance = profile.BankBalance;

        // One that couldn't be sold is as it was, after the ones it came after.
        var fitted = sent.CyborgModulesFitted.ToList();
        var order = stored?.CyborgModulesFitted ?? new();
        for (var i = 0; i < order.Count; i++)
        {
            if (!sent.CyborgModuleSales.Contains(order[i]) || !owned.Contains(order[i]) || fitted.Contains(order[i]))
                continue;

            fitted.Insert(order.Take(i).Select(id => fitted.IndexOf(id) + 1).DefaultIfEmpty(0).Max(), order[i]);
        }

        var modules = _entityManager.System<WGCyborgModuleSystem>();
        foreach (var id in sent.CyborgModuleOrder)
        {
            if (!_protos.TryIndex(id, out var bought) || owned.Contains(id) || balance - held < bought.Price
                || modules.IsLosing(new WGAugmentOwner(userId, character), id))
                continue;

            balance -= bought.Price;
            owned.Add(id);
            _sawmill.Info($"User {userId} bought cyborg module {id} on {profile.Name} for {bought.Price}.");
            WgCharge(charges, profile.Name, Loc.GetString(bought.Name), -bought.Price, balance);
        }

        profile = profile.WithBankBalance(balance).WithCyborgModules(owned, fitted, free);
        return sent.CyborgModuleOrder.Count > 0
               || sent.CyborgModuleSales.Count > 0
               || !owned.ToHashSet().SetEquals(sent.CyborgModules)
               || !free.ToHashSet().SetEquals(sent.CyborgModulesFree)
               || !profile.CyborgModulesFitted.SequenceEqual(sent.CyborgModulesFitted);
    }

    /// <inheritdoc/>
    public async Task<WGCyborgModuleSave> EditCyborgModules(NetUserId user,
        int slot,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        if (_wgSide.IsSide)
            return WGCyborgModuleSave.Unchanged;

        try
        {
            await WaitForViperPayment(user);
            if (_cachedPlayerPrefs.TryGetValue(user, out var data))
                return await EditCachedModules(user, slot, data, edit);

            // A stored profile stays as it was if the save fails, so there is nothing to take back.
            if (!await EditHardware(user, slot, edit))
                return WGCyborgModuleSave.Unchanged;

            ResendPreferences(user);
            return WGCyborgModuleSave.Saved;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to save the cyborg modules of user {user} in slot {slot}: {e}");
            return WGCyborgModuleSave.Failed;
        }
    }

    // Nothing here may wait before SetProfile, which updates the cache before its own first wait as no payment is pending.
    private async Task<WGCyborgModuleSave> EditCachedModules(NetUserId user,
        int slot,
        PlayerPrefData data,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        // Still loading, so an edit of the stored profile could be missed.
        if (!data.PrefsLoaded || data.Prefs is not { } before)
            return WGCyborgModuleSave.Failed;

        if (before.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile || edit(profile) is not { } changed)
            return WGCyborgModuleSave.Unchanged;

        var reloads = data.WgReloads;
        var save = SetProfile(user, slot, changed);
        var applied = data.Prefs;
        try
        {
            await save;
            if (ReferenceEquals(applied, before))
                return WGCyborgModuleSave.Failed;
        }
        catch (Exception e) when (!ReferenceEquals(applied, before))
        {
            _sawmill.Error($"Failed to save the cyborg modules of user {user} in slot {slot}: {e}");
            if (ReferenceEquals(data.Prefs, applied))
            {
                data.Prefs = before;
                return WGCyborgModuleSave.Failed;
            }

            // Another change was made on top of this one, such as a payment, and can't be taken back with it: save both.
            await WaitForViperPayment(user);
            if (data.WgReloads != reloads || !ReferenceEquals(_cachedPlayerPrefs.GetValueOrDefault(user), data)
                || data.Prefs?.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile latest)
                return WGCyborgModuleSave.Failed;

            await SetProfile(user, slot, new HumanoidCharacterProfile(latest));
        }

        ResendPreferences(user);
        return WGCyborgModuleSave.Saved;
    }
}
