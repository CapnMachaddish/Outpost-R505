using System.Linq;
using System.Threading.Tasks;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BioAugments;
using Content.Shared.Cargo.Components;
using Robust.Shared.Map;

namespace Content.Server._WG.BioAugments;

public sealed partial class WGBioAugmentSystem
{
    private async void OnWithdrawChemical(EntityUid uid, BankATMComponent component, WGWithdrawChemicalMessage args)
    {
        if (args.UiKey is not BankATMMenuUiKey || args.Actor is not { Valid: true } user)
            return;

        if (!await WithdrawChemical(uid, user, args.Reagent, args.Amount) && Exists(uid) && Exists(user))
            _popup.PopupEntity(Loc.GetString("wg-bio-withdraw-failed"), uid, user);
    }

    /// <summary>Prepare the full dose out of reach and release it only after the debit commits.</summary>
    private async Task<bool> WithdrawChemical(EntityUid atm, EntityUid user, string reagent, int amount)
    {
        if (amount <= 0 || !_power.IsPowered(atm) || !_mobs.IsAlive(user)
            || _hardware.FindBioAccount(user) is not { } account
            || WGBankedChemical.All.FirstOrDefault(c => c.Reagent == reagent) is not { } chemical
            || amount > chemical.Balance(account.Profile))
            return false;

        var location = Transform(user).Coordinates;
        var fallback = _transform.GetMapCoordinates(atm);
        var (prototype, solution) = amount <= 120 ? ("LargeBeaker", "beaker") : ("MetalBarrelBlack", "tank");
        var vessel = Spawn(prototype, MapCoordinates.Nullspace);
        var committed = false;
        try
        {
            if (!_solutions.TryGetSolution(vessel, solution, out var container, out var liquid)
                || liquid.Volume != 0 || liquid.AvailableVolume < amount
                || !_solutions.TryAddReagent(container.Value, chemical.Reagent, amount))
                return false;

            // Rebanking the contents must not mint sellable empty containers.
            if (TryComp<StaticPriceComponent>(vessel, out var price))
                price.Price = 0;

            committed = await _hardware.ChangeChemicalBalance(account, chemical, -amount);
            if (!committed)
                return false;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to withdraw {reagent} for {account.Session.UserId}: {e}");
            return false;
        }
        finally
        {
            if (!committed)
                QueueDel(vessel);
        }

        // Keep the original drop point if the body disappeared during the write.
        if (!TerminatingOrDeleted(user) && Transform(user).Coordinates.IsValid(EntityManager))
            location = Transform(user).Coordinates;
        if (location.IsValid(EntityManager))
            _transform.SetCoordinates(vessel, location);
        else
            _transform.SetMapCoordinates(vessel, fallback);
        SpawnAtPosition("EffectFlashBluespace", Transform(vessel).Coordinates);
        _hardware.RefreshChemicals(account);
        if (Exists(user))
            _popup.PopupEntity(Loc.GetString("wg-bio-withdrawn", ("amount", amount),
                ("chemical", Loc.GetString(chemical.Name))), vessel, user);
        return true;
    }
}
