#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Contracts;
using Content.Client._WG.PdaUi;
using Content.Shared._WG.Contracts;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Report 2986: the Contracts app's tabs fit their names once the ledger arrives, without a resize.</summary>
[TestFixture]
[TestOf(typeof(ContractsUiFragment))]
public sealed class ContractsPdaTabsTest
{
    [Test]
    public async Task TabsFitTheirNamesWhenTheLedgerArrives()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();

        await client.WaitAssertion(() =>
        {
            var scale = client.CfgMan.GetCVar(CVars.DisplayUIScale);
            client.CfgMan.SetCVar(CVars.DisplayUIScale, 1f);
            var menu = new PdaOsMenu();
            try
            {
                menu.OpenCenteredLeft();
                Frames(ui);

                // The app opens and is laid out before the server has sent the ledger that names its tabs.
                var fragment = new ContractsUiFragment();
                menu.ProgramView.AddChild(fragment);
                menu.ToProgramView("Contracts");
                Frames(ui);

                fragment.UpdateState(State(1, null));
                Frames(ui);
                AssertTabsFit(fragment, "the first ledger");

                // The customs line showing or hiding moves the tabs in the same update that renames one.
                fragment.UpdateState(State(1000, "A customs report"));
                Frames(ui);
                AssertTabsFit(fragment, "a customs report");

                fragment.UpdateState(State(1000000, null));
                Frames(ui);
                AssertTabsFit(fragment, "the customs report going");
            }
            finally
            {
                menu.Close();
                client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static WGContractBoardState State(int maxActive, string? customs)
    {
        return new WGContractBoardState { CanHold = true, MaxActive = maxActive, NextSlotAt = 2, Character = "Tester", Customs = customs };
    }

    private static void AssertTabsFit(ContractsUiFragment fragment, string after)
    {
        var tabs = Descendants(fragment).OfType<WGContractTabButton>().ToList();
        Assert.That(tabs, Has.Count.EqualTo(Enum.GetValues<WGContractBoardWindow.Tab>().Length));
        var end = 0f;
        foreach (var tab in tabs)
        {
            var name = tab.Children.OfType<WGContractLetters>().Single();
            Assert.That(name.Text, Is.Not.Empty);
            Assert.That(tab.Width, Is.GreaterThanOrEqualTo(name.DesiredSize.X - 0.5f), $"After {after}, {name.Text} runs out of its tab.");
            Assert.That(tab.Position.X, Is.GreaterThanOrEqualTo(end - 0.5f), $"After {after}, {name.Text} overlaps the tab before it.");
            end = tab.Position.X + tab.Width;
        }
    }

    /// <summary>Runs the interface's own frames, which test clients don't, so layout happens as it does in game.</summary>
    private static void Frames(IUserInterfaceManager ui)
    {
        var frame = ui.GetType().GetMethod("FrameUpdate")!;
        for (var i = 0; i < 5; i++)
        {
            frame.Invoke(ui, new object[] { new FrameEventArgs(0.05f) });
        }
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}