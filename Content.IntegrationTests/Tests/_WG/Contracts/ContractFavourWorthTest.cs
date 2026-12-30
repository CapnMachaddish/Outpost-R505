#nullable enable
using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>The everyday favours are worth what they cost, and their descriptions give the figures they're set to.</summary>
[TestFixture]
[TestOf(typeof(WGContractCallInPrototype))]
public sealed class ContractFavourWorthTest
{
    [Test]
    public async Task FavoursAreWorthTheirCost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            WGContractCallInPrototype CallIn(string id) => protos.Index<WGContractCallInPrototype>(id);
            WGContractCallInItem Item(string id, string item) => ((WGContractCallInGive) CallIn(id).Effect).Items.Single(i => i.Id == item);
            string Text(string id) => loc.GetString(CallIn(id).Description);

            Assert.Multiple(() =>
            {
                // Every shop chit is the same favour, whoever gives it.
                var chits = protos.EnumeratePrototypes<WGContractCallInPrototype>()
                    .Where(c => c.ID.StartsWith("WGCallIn") && c.Name == "wg-contract-callin-chit").ToList();
                Assert.That(chits, Has.Count.EqualTo(8), "Eight contractors should give a shop chit.");
                Assert.That(chits.Select(c => c.Standing), Is.All.EqualTo(75), "Every shop chit should cost 75 standing.");
                var chit = new WGContractChitComponent();
                Assert.That(chit.MaxOff, Is.EqualTo(7500), "A shop chit should take up to 7,500 thalers off.");
                Assert.That(Text("WGCallInPortChit"), Does.Contain(FormattableString.Invariant($"{chit.MaxOff:N0} thalers")),
                    "The chit's description should give its limit.");

                foreach (var id in new[] { "WGCallInPortAdvance", "WGCallInLabAdvance" })
                {
                    var amount = ((WGContractCallInPay) CallIn(id).Effect).Amount;
                    Assert.That(amount, Is.EqualTo(30000), $"{id} should advance 30,000 thalers.");
                    Assert.That(CallIn(id).Standing, Is.EqualTo(250), $"{id} should cost 250 standing.");
                    Assert.That(Text(id), Does.Contain(FormattableString.Invariant($"{amount:N0} thalers")),
                        $"{id}'s description should give the amount advanced.");
                }

                Assert.That(CallIn("WGCallInPortTowGear").Standing, Is.EqualTo(50), "The tow gear should cost 50 standing.");
                Assert.That(Item("WGCallInPortTowGear", "WGTetherInstaller").LoanMinutes, Is.Zero, "The tow gear's installer is taken back.");

                // The same cable and installer cost about 5,185 at a vending machine.
                Assert.That(CallIn("WGCallInPortTowKit").Thalers, Is.EqualTo(4000), "The tow kit should cost 4,000 thalers.");

                Assert.That(Item("WGCallInPortMaintenancePass", "WGContractMaintenancePass").LoanMinutes, Is.EqualTo(120f),
                    "The maintenance pass should last 2 hours.");
                Assert.That(Text("WGCallInPortMaintenancePass"), Does.Contain("2 hours"), "The pass's description should say 2 hours.");

                var loaner = (WGContractCallInLoaner) CallIn("WGCallInPortLoaner").Effect;
                Assert.That(loaner.Minutes, Is.EqualTo(90f), "The loaner shuttle should stay 90 minutes.");
                Assert.That(Text("WGCallInPortLoaner"), Does.Contain("90 minutes"), "The loaner's description should say 90 minutes.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
