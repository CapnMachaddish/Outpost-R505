using System.Linq;
using Content.Shared.Database;
using Content.Shared._WG.BankLedger;
using Content.Server.Administration.Logs;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Augments;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    [Dependency] private IComponentFactory _wgFactory = default!;
    [Dependency] private IAdminLogManager _wgAdminLog = default!;

    /// <summary>
    /// Settles the augments of a profile a client saved. Unlocks only come from the stored profile. A copy its player
    /// put up for sale is given up first, sold back for <see cref="WGAugmentRules.RefundPercent"/> of its price if it
    /// was paid for and its hardware hasn't been taken, else for nothing; then a priced augment it hasn't unlocked is
    /// bought from the character's bank if the balance covers it, and dropped otherwise. An owned copy that is neither
    /// picked nor for sale stays owned.
    /// </summary>
    /// <returns>
    /// Whether the client's copy is out of date: something was bought, sold or dropped, or the unlocks or the
    /// balance it sent aren't the settled ones.
    /// </returns>
    private bool SettleAugments(NetUserId userId,
        int character,
        ref HumanoidCharacterProfile profile,
        HumanoidCharacterProfile? stored,
        int? sentBalance,
        List<WgAugmentCharge> charges)
    {
        var sent = profile;
        var hardware = _entityManager.System<WGAugmentSystem>();
        // A side server sells and buys none. Everything stays as it is stored, as after an order that can't be filled.
        if (_wgSide.IsSide || !hardware.TrySettleBio(userId, character, ref profile, stored))
        {
            if (stored != null)
            {
                profile = profile.WithAugmentsOf(stored).WithBankBalance(stored.BankBalance);
                if (stored.BioAugments.Length > 0)
                {
                    foreach (var trait in profile.TraitPreferences)
                    {
                        if (_protos.TryIndex<WGAugmentTraitSlotsPrototype>(trait.Id, out var slots) && slots.Cybernetic)
                            profile = profile.WithoutTraitPreference(trait, _protos);
                    }
                }

                // Keep unrelated edits unless the new anatomy cannot carry the restored loadout.
                var valid = WGAugmentRules.Validate(profile.Species, profile.Augments, profile.TraitPreferences,
                    _protos, _wgFactory, profile.Biotype, profile.BodyRig != null);
                if (stored.BioAugments.Length > 0 && !WGBioOrder.Organic(profile, _protos)
                    || valid.Count != profile.Augments.Count
                    || WGAugmentRules.ValidateImplants(profile.Species, valid, profile.AugmentImplants,
                        profile.TraitPreferences, _protos, _wgFactory, profile.Biotype, profile.BodyRig != null).Count != profile.AugmentImplants.Count)
                    profile = stored.WithName(profile.Name).WithFlavorText(profile.FlavorText);
                return true;
            }

            profile = profile.WithBioAugments("", 0, 0);
            if (_wgSide.IsSide)
            {
                profile = profile.WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>()).WithAugmentImplants([]).WithAugmentUnlocks([]).WithCyborgModules([], []);
                return true;
            }
        }
        else if (profile.BankBalance != sent.BankBalance)
        {
            WgCharge(charges, profile.Name, Loc.GetString("wg-bank-ledger-note-bio-order"),
                profile.BankBalance - sent.BankBalance, profile.BankBalance);
        }

        var storedUnlocks = stored?.AugmentUnlocks ?? new();
        var found = stored?.AugmentFound ?? new();
        var owned = WGAugmentRules.Copies(storedUnlocks);
        var paid = WGAugmentRules.Copies(WGAugmentRules.Less(storedUnlocks, found));
        var picked = WGAugmentRules.Picked(profile).ToHashSet();
        var dropped = stored == null
            ? new List<WGAugmentPick>()
            : WGAugmentRules.Picked(stored).Where(pick => !picked.Contains(pick)).OrderByDescending(pick => pick.Index).ToList();
        var unlocks = new List<ProtoId<WGAugmentPrototype>>();
        var balance = profile.BankBalance;
        var sales = WGAugmentRules.Copies(profile.AugmentSales);
        var held = _entityManager.System<Content.Server._NF.Bank.BankSystem>().ViperHold(userId, character);
        var name = profile.Name;
        var changed = false;

        // Sells an owned copy back, a paid-for one if there is any; one never paid for, or whose hardware someone
        // else has, pays nothing.
        void Sell(ProtoId<WGAugmentPrototype> id)
        {
            owned[id]--;
            if (!_protos.TryIndex(id, out var sold))
                return;

            var at = dropped.FindIndex(pick => pick.Augment == id);
            byte? index = at < 0 ? null : dropped[at].Index;
            if (at >= 0)
                dropped.RemoveAt(at);

            var copies = paid.GetValueOrDefault(id);
            var refund = copies > 0 && hardware.SellPaid(userId, character, id, index, copies) ? WGAugmentRules.Refund(sold) : 0;
            paid[id] = copies - 1;
            balance += refund;
            _sawmill.Info($"User {userId} sold augment {id} off {name} for {refund}.");
            WgCharge(charges, name, sold.ID, refund, balance);
        }

        // A missing pick alone is no sale: the creator also leaves out what stopped fitting the character.
        foreach (var id in WGAugmentRules.Less(storedUnlocks, picked.Select(pick => pick.Augment)).OrderBy(o => o.Id))
        {
            if (sales.GetValueOrDefault(id) <= 0)
                continue;

            sales[id]--;
            changed = true;
            Sell(id);
        }

        // Buys a priced augment the character has no copy of left; false if the bank can't cover it.
        bool Buy(WGAugmentPrototype augment)
        {
            if (augment.Price <= 0)
                return true;
            if (owned.GetValueOrDefault(augment.ID) > 0)
            {
                owned[augment.ID]--;
                unlocks.Add(augment.ID);
                return true;
            }

            changed = true;
            if (balance - held < augment.Price)
                return false;

            balance -= augment.Price;
            unlocks.Add(augment.ID);
            _sawmill.Info($"User {userId} unlocked augment {augment.ID} on {name} for {augment.Price}.");
            WgCharge(charges, name, augment.ID, -augment.Price, balance);
            return true;
        }

        var choices = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
        foreach (var (place, choice) in profile.Augments.OrderBy(c => c.Key))
        {
            if (!_protos.TryIndex(choice.Augment, out var augment))
                changed = true;
            else if (Buy(augment))
                choices[place] = choice;
        }

        // A limb dropped for want of money takes the implants it had room for.
        var fitting = WGAugmentRules.ValidateImplants(profile.Species, choices, profile.AugmentImplants,
            profile.TraitPreferences, _protos, _wgFactory, profile.Biotype, profile.BodyRig != null);
        var implants = new HashSet<WGAugmentPick>();
        foreach (var pick in profile.AugmentImplants.OrderBy(i => i.Augment.Id).ThenBy(i => i.Index))
        {
            if (fitting.Contains(pick) && _protos.TryIndex(pick.Augment, out var implant) && Buy(implant))
            {
                implants.Add(pick);
                continue;
            }

            changed = true;
            dropped.Add(pick);
        }

        // What is left is owned and not picked; it is kept, to be picked again or sold.
        var unfitted = new List<ProtoId<WGAugmentPrototype>>();
        foreach (var (id, copies) in owned.OrderBy(o => o.Key.Id))
        {
            if (!_protos.HasIndex(id))
                continue;

            for (var i = 0; i < copies; i++)
            {
                unlocks.Add(id);
                if (dropped.RemoveAll(pick => pick.Augment == id) > 0)
                    unfitted.Add(id);
            }
        }

        if (unfitted.Count > 0)
            _sawmill.Info($"User {userId} saved {name} without fitting owned augments, which are kept: {string.Join(", ", unfitted)}.");

        profile = profile.WithBankBalance(balance)
            .WithAugmentUnlocks(unlocks)
            .WithAugmentFound(found)
            .WithAugments(choices)
            .WithAugmentImplants(implants)
            .WithAugmentSales(new List<ProtoId<WGAugmentPrototype>>());
        return changed
               || sent.BioOrder.Count != 0
               || sent.AugmentSales.Count != 0
               || !WGBankedChemical.SameBalances(sent, profile) || sent.BioAugments != profile.BioAugments
               || sentBalance != balance
               || !WGAugmentRules.SameCopies(sent.AugmentUnlocks, profile.AugmentUnlocks)
               || !WGAugmentRules.SameCopies(sent.AugmentFound, profile.AugmentFound);
    }

    /// <summary>Sends a player their preferences again, so the creator shows what the server changed.</summary>
    public void ResendPreferences(NetUserId userId)
    {
        if (_cachedPlayerPrefs.TryGetValue(userId, out var data) && data.Prefs is { } prefs)
            ResendPreferences(userId, prefs);
    }

    /// <summary>Sends a player their preferences again, so the creator shows what the server changed.</summary>
    private void ResendPreferences(NetUserId userId, PlayerPreferences prefs)
    {
        if (!_playerManager.TryGetSessionById(userId, out var session))
            return;

        _netManager.ServerSendMessage(new MsgPreferencesAndSettings
        {
            Preferences = prefs,
            Settings = new GameSettings { MaxCharacterSlots = MaxCharacterSlots },
        }, session.Channel);
    }

    /// <summary>
    /// A price paid or refunded for cyberware in the character editor (#1347). It changes the balance directly, not
    /// through the bank system, so it is recorded from here, once the profile that carries it is saved.
    /// </summary>
    private sealed class WgAugmentCharge(string name, string augment, long amount, long balance, DateTime time)
    {
        public readonly string Name = name;
        public readonly string Augment = augment;
        public readonly long Amount = amount;
        public readonly long Balance = balance;
        public readonly DateTime Time = time;
        public bool Recorded;
    }

    /// <summary>
    /// Charges in a cached profile that isn't saved yet. After a save that fails they stay, since the next one that
    /// succeeds stores them too.
    /// </summary>
    private readonly Dictionary<(NetUserId User, int Slot), List<WgAugmentCharge>> _wgCharges = new();

    private void WgCharge(List<WgAugmentCharge> charges, string name, string augment, long amount, long balance)
    {
        if (amount != 0)
            charges.Add(new WgAugmentCharge(name, augment, amount, balance, _entityManager.System<WGBankLedgerSystem>().Stamp()));
    }

    /// <summary>Holds a profile's new charges, and returns all that saving it would store.</summary>
    private WgAugmentCharge[] WgHoldCharges(NetUserId user, int slot, List<WgAugmentCharge> charges)
    {
        if (!_wgCharges.TryGetValue((user, slot), out var held))
        {
            if (charges.Count == 0)
                return Array.Empty<WgAugmentCharge>();

            _wgCharges[(user, slot)] = held = new List<WgAugmentCharge>();
        }

        held.AddRange(charges);
        return held.ToArray();
    }

    /// <summary>Drops charges whose edit was taken back.</summary>
    private void WgDropCharges(NetUserId user, int slot, IReadOnlyCollection<WgAugmentCharge> charges)
    {
        if (!_wgCharges.TryGetValue((user, slot), out var held))
            return;

        held.RemoveAll(charge => charges.Contains(charge));
        if (held.Count == 0)
            _wgCharges.Remove((user, slot));
    }

    /// <summary>Drops every charge held for a player whose cached profiles are gone.</summary>
    private void WgDropCharges(NetUserId user)
    {
        foreach (var key in _wgCharges.Keys.Where(k => k.User == user).ToList())
            _wgCharges.Remove(key);
    }

    /// <summary>
    /// Records charges that are saved now in the character's bank ledger and the admin log, each once however many
    /// saves carried it.
    /// </summary>
    private void WgRecordCharges(NetUserId user, int slot, WgAugmentCharge[] charges)
    {
        if (charges.Length == 0)
            return;

        WgDropCharges(user, slot, charges);
        var ledger = _entityManager.System<WGBankLedgerSystem>();
        foreach (var charge in charges)
        {
            if (charge.Recorded)
                continue;

            charge.Recorded = true;
            var title = _protos.TryIndex<WGAugmentPrototype>(charge.Augment, out var proto) && proto.Name is { } name
                ? Loc.GetString(name)
                : charge.Augment;
            ledger.Record(user.UserId, slot, charge.Amount, charge.Balance, (WGBankLedgerKind.Cyberware, title), charge.Time);
            _wgAdminLog.Add(LogType.Action, LogImpact.Low,
                $"User {user} {(charge.Amount < 0 ? "bought" : "sold back")} cyberware {charge.Augment} on {charge.Name} for {Math.Abs(charge.Amount)}, leaving {charge.Balance} in the bank");
        }
    }
}
