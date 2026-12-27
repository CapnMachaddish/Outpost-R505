using System.Linq;
using System.Threading.Tasks;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Pay and items earned while away wait for the next board visit; unpaid pay is banked at shift end.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>Story items earned by characters away from their body, handed over when they are back.</summary>
    private readonly Dictionary<WGContractHolder, List<WGContractCallInItem>> _owedItems = new();

    /// <summary>Hands over story items a character earned while away, once they are in their body.</summary>
    private void GiveOwedItems(WGContractHolder holder)
    {
        if (MobOf(holder) is not { } mob || !_owedItems.Remove(holder, out var items))
            return;

        var at = Transform(mob).Coordinates;
        foreach (var item in items)
        {
            foreach (var spawned in SpawnCallInItems(item, at))
            {
                _hands.PickupOrDrop(mob, spawned);
            }
        }

        Tell(holder, Loc.GetString("wg-contract-owed-items"));
    }

    /// <summary>At shift end, banks owed pay into saved profiles and logs owed story items for admins.</summary>
    private void SettleOwed()
    {
        foreach (var (holder, items) in _owedItems)
        {
            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{holder.Character} ({holder.User}) was owed story items at the shift's end and did not get them: {string.Join(", ", items.Select(i => $"{i.Amount} {i.Id}"))}");
        }

        _owedItems.Clear();
        var banking = _cfg.GetCVar(MonoCVars.DepositEnabled);
        foreach (var (holder, amount) in _owed)
        {
            if (amount <= 0)
                continue;

            if (banking)
                _ = BankOwed(holder, amount);
            else
                Log.Warning($"Deposits are off: {holder.Character} ({holder.User}) loses the {amount} contract pay owed at the shift's end");
        }
    }

    /// <summary>Banks pay owed into a character's saved account, whether or not the player is still connected.</summary>
    private async Task BankOwed(WGContractHolder holder, int amount)
    {
        try
        {
            var prefs = _prefs.TryGetCachedPreferences(holder.User, out var cached)
                ? cached
                : await _db.GetPlayerPreferencesAsync(holder.User, default);
            var banked = Task.FromResult(false);
            if (prefs?.Characters.Values.OfType<HumanoidCharacterProfile>().FirstOrDefault(p => p.Name == holder.Character) is { } profile)
            {
                using (_bankLedger.Reason(WGBankLedgerKind.Contract, Loc.GetString("wg-bank-ledger-note-contract-owed")))
                    banked = _bank.TryBankDepositOffline(holder.User, prefs, profile, amount);
            }

            if (await banked)
            {
                Log.Info($"Banked the {amount} contract pay owed to {holder.Character} ({holder.User}) at the shift's end");
                return;
            }

            // A character deleted or renamed away from the name has no account to pay into.
            Log.Warning($"No character to bank the {amount} contract pay owed to {holder.Character} ({holder.User}) at the shift's end");
        }
        catch (Exception e)
        {
            Log.Error($"Could not bank the {amount} contract pay owed to {holder.Character} ({holder.User}): {e}");
        }
    }
}
