using System.Numerics;
using Content.Client.Lobby;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.BioAugments;
using Content.Shared.Guidebook;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.BioAugments;

/// <summary>Personal ATM controls backed by the deployed character's private preferences.</summary>
internal static class WGChemicalWithdrawal
{
    /// <summary>Track the row's lifetime even when the server disposes the ATM without calling Close.</summary>
    private sealed class WithdrawalRow(IClientPreferencesManager prefs, Action refresh) : BoxContainer
    {
        protected override void EnteredTree()
        {
            base.EnteredTree();
            prefs.OnServerDataLoaded += refresh;
            refresh();
        }

        protected override void ExitedTree()
        {
            prefs.OnServerDataLoaded -= refresh;
            base.ExitedTree();
        }
    }

    /// <summary>Show the same reserves at both full-service and withdrawal-only ATMs.</summary>
    public static void Attach(FancyWindow window, BoxContainer panel, Action<WGWithdrawChemicalMessage> send)
    {
        var prefs = IoCManager.Resolve<IClientPreferencesManager>();
        var deployment = IoCManager.Resolve<IEntityManager>().System<WGBioOverlaySystem>().Deployment;
        if (deployment.Slot is not { } slot)
            return;

        window.HelpGuidebookIds = new List<ProtoId<GuideEntryPrototype>> { "WGBlackGoo" };
        window.SetSize = window.MinSize += new Vector2(0, 72 * WGBankedChemical.All.Count);
        foreach (var chemical in WGBankedChemical.All)
        {
            var label = new Label();
            var edit = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("wg-bio-withdraw-units") };
            var button = new Button { Text = Loc.GetString("wg-bio-withdraw") };
            var balance = 0;
            bool Valid(out int amount) => int.TryParse(edit.Text, out amount) && amount > 0 && amount <= balance;
            void Refresh()
            {
                balance = prefs.Preferences?.Characters.GetValueOrDefault(slot) is HumanoidCharacterProfile profile
                    ? chemical.Balance(profile) : 0;
                label.Text = Loc.GetString("wg-bio-withdraw-balance", ("chemical", Loc.GetString(chemical.Name)),
                    ("amount", balance), ("cap", WGBioOrder.BankCapacity));
                button.Disabled = !Valid(out _);
            }

            edit.OnTextChanged += args => button.Disabled = !Valid(out _);
            button.OnPressed += _ =>
            {
                if (!Valid(out var amount))
                    return;
                send(new WGWithdrawChemicalMessage(chemical.Reagent, amount));
                edit.Text = string.Empty;
                button.Disabled = true;
            };
            panel.AddChild(label);
            panel.AddChild(new WithdrawalRow(prefs, Refresh) { Children = { edit, button } });
        }
    }
}
