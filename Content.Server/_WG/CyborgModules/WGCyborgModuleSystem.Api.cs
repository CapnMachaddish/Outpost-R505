using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Augments;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CyborgModules;

// For staff tools. What a character owns and switched on is on its profile (CyborgModules, CyborgModulesFitted), and the
// price and the share a sale pays are in WGCyborgModuleRules.
public sealed partial class WGCyborgModuleSystem
{
    /// <summary>The modules in a cyborg now, and which character bought each; null for one nobody did.</summary>
    public List<(EntityUid Module, ProtoId<WGCyborgModulePrototype>? Bought, WGAugmentOwner? Owner)> FittedNow(EntityUid chassis)
    {
        var fitted = new List<(EntityUid, ProtoId<WGCyborgModulePrototype>?, WGAugmentOwner?)>();
        if (!TryComp<BorgChassisComponent>(chassis, out var comp))
            return fitted;

        foreach (var module in comp.ModuleContainer.ContainedEntities)
        {
            if (TryComp<WGCyborgModulePaidComponent>(module, out var paid) && paid.User is { } user)
                fitted.Add((module, paid.Module, new WGAugmentOwner(user, paid.Slot)));
            else
                fitted.Add((module, null, null));
        }

        return fitted;
    }

    /// <summary>
    /// Whether a module can be put in a cyborg as it is now, or why not. One without a type takes none.
    /// </summary>
    public WGCyborgModuleFit WhyNot(EntityUid chassis, ProtoId<WGCyborgModulePrototype> id)
    {
        if (!TryComp<BorgChassisComponent>(chassis, out var comp)
            || !_proto.TryIndex(CompOrNull<BorgSwitchableTypeComponent>(chassis)?.SelectedBorgType, out var type)
            || !_proto.TryIndex(id, out var module)
            || !WGCyborgModuleRules.TypeTakes(type, module.Module, _proto, _factory))
            return WGCyborgModuleFit.WrongType;

        var replaces = false;
        foreach (var installed in comp.ModuleContainer.ContainedEntities)
        {
            var proto = Prototype(installed)?.ID;
            if (proto == module.Module.Id)
                return WGCyborgModuleFit.Duplicate;
            replaces |= module.Replaces is { } old && proto == old.Id;
        }

        return !replaces && comp.ModuleContainer.ContainedEntities.Count >= comp.MaxModules
            ? WGCyborgModuleFit.NoSlot
            : WGCyborgModuleFit.Fits;
    }

    /// <summary>
    /// Gives a character a module and switches it on, online or not. False if it has it, the bank doesn't cover the
    /// price or the save failed. It goes in when the character next spawns as a cyborg.
    /// </summary>
    /// <param name="charge">Whether the character pays the price. One it doesn't pay for sells for nothing.</param>
    public async Task<bool> Give(WGAugmentOwner owner, ProtoId<WGCyborgModulePrototype> id, bool charge)
    {
        if (!_proto.TryIndex(id, out var module))
            return false;

        var price = charge ? module.Price : 0;
        long balance = 0;
        var saved = await Edit(owner, profile =>
        {
            if (profile.CyborgModules.Contains(id) || IsLosing(owner, id) || price > 0 && profile.BankBalance - _bank.ViperHold(owner.User, owner.Slot) < price)
                return null;

            var given = profile.WithBankBalance(profile.BankBalance - price)
                .WithCyborgModules(profile.CyborgModules.Append(id), profile.CyborgModulesFitted.Append(id),
                    charge ? null : profile.CyborgModulesFree.Append(id));
            balance = given.BankBalance;
            return given;
        });
        return saved == WGCyborgModuleSave.Saved && Record(owner, module, -price, balance);
    }

    /// <summary>
    /// Takes a module off a character, online or not, and pays back what is given. The one in its cyborg stays there as
    /// an ordinary module. False if the character doesn't have it or the save failed.
    /// </summary>
    public async Task<bool> Take(WGAugmentOwner owner, ProtoId<WGCyborgModulePrototype> id, int refund = 0)
    {
        if (refund < 0 || !_proto.TryIndex(id, out var module))
            return false;

        long balance = 0;
        var marks = Marks(owner).Where(mark => mark.Paid.Module == id && !mark.Paid.Settled).ToList();
        var taken = await Edit(owner, profile =>
        {
            if (!profile.CyborgModules.Contains(id))
                return null;

            // Worth nothing as loot from here on, whatever the save has to wait for.
            foreach (var (_, paid) in marks)
                paid.Settled = true;

            var left = profile.WithBankBalance(profile.BankBalance + refund)
                .WithCyborgModules(profile.CyborgModules.Where(owned => owned != id), profile.CyborgModulesFitted);
            balance = left.BankBalance;
            return left;
        });
        if (taken == WGCyborgModuleSave.Saved)
        {
            Forget(owner, id);
            return Record(owner, module, refund, balance);
        }

        foreach (var (_, paid) in marks)
            paid.Settled = false;
        return false;
    }

    /// <summary>Puts a module in a cyborg for this shift. It belongs to nobody and is worth what any module is.</summary>
    public bool FitForShift(EntityUid chassis, ProtoId<WGCyborgModulePrototype> id)
    {
        return WhyNot(chassis, id) == WGCyborgModuleFit.Fits
               && TryComp<BorgChassisComponent>(chassis, out var comp)
               && Put((chassis, comp), _proto.Index(id)) != null;
    }

    /// <summary>Takes a module out of a cyborg and deletes it. The character that bought it still owns it.</summary>
    public bool RemoveForShift(EntityUid chassis, EntityUid module)
    {
        if (!TryComp<BorgChassisComponent>(chassis, out var comp) || !comp.ModuleContainer.ContainedEntities.Contains(module))
            return false;

        if (TryComp<WGCyborgModulePaidComponent>(module, out var paid) && paid.User is { } user)
            Forget(new WGAugmentOwner(user, paid.Slot), paid.Module);

        Del(module);
        return true;
    }

    /// <summary>Makes the module a character started with an ordinary one, so nothing more is settled for it.</summary>
    private void Forget(WGAugmentOwner owner, ProtoId<WGCyborgModulePrototype> id)
    {
        if (_played.TryGetValue(owner, out var played))
            played.Fitted.Remove(id);

        foreach (var (module, paid) in Marks(owner))
        {
            if (paid.Module != id)
                continue;

            paid.User = null;
            RemComp<WGCyborgModulePaidComponent>(module);
        }
    }

    /// <summary>Records what a change cost or paid and shows the player their balance.</summary>
    private bool Record(WGAugmentOwner owner, WGCyborgModulePrototype module, int amount, long balance)
    {
        _ledger.Record(owner.User.UserId, owner.Slot, amount, balance, (WGBankLedgerKind.Cyberware, Loc.GetString(module.Name)));
        if (_players.TryGetSessionById(owner.User, out var session) && session.AttachedEntity is { } mob)
            _bank.RefreshBalance(mob);
        return true;
    }
}
