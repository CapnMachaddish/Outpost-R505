#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.RaceSynth;
using Content.Client._WG.Synthetics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.RaceSynth.SpareBay;
using Content.Shared._WG.RaceSynth.Workshop;
using Content.Shared._WG.Synthetics;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>The chassis panel's FITTINGS tab and the program window: what they show, and that their buttons send what they say.</summary>
[TestFixture]
public sealed class FittingsTabTest : GameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task TabTest()
    {
        WGChassisPanelWindow? window = null;
        var sent = new List<BoundUserInterfaceMessage>();
        await Client.WaitPost(() =>
        {
            window = new WGChassisPanelWindow();
            window.OnFitting += sent.Add;
            window.OpenCentered();
            window.Update(new WGChassisPanelState());
            Assert.That(window.HasFittings, Is.False, "a chassis with no Synth parts has the tab.");
            window.Update(State());
            Assert.That(window.HasFittings, Is.True);
            window.CurrentTab = 2;
        });
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var panel = window!;
            Assert.That(panel.CurrentTab, Is.EqualTo(2));
            WGButtonTestInput.Click(panel.SpareFoldControl);
            WGButtonTestInput.Click(panel.CoilToCellControl);
            WGButtonTestInput.Click(panel.PrintControls.Single());
            Assert.That(sent, Has.Count.EqualTo(3));
            Assert.That((sent[0] as WGSpareToolsMessage)?.Out, Is.True);
            Assert.That(sent[1], Is.InstanceOf<WGCoilToCellMessage>());
            Assert.That((sent[2] as WGConverterPrintMessage)?.Recipe, Is.EqualTo("Wrench"));

            // A closed program loads, a running one closes.
            sent.Clear();
            foreach (var program in panel.ProgramControls)
                WGButtonTestInput.Click(program);
            Assert.That(sent, Has.Count.EqualTo(2));
            Assert.That((sent[0] as WGProgramLoadMessage)?.Program, Is.EqualTo("WGProgramBatch"));
            Assert.That((sent[1] as WGProgramCloseMessage)?.Program, Is.EqualTo("WGProgramBrownout"));

            // An empty chest still draws, and offers nothing. Without a core there is no software.
            Assert.That(panel.HasSoftware, Is.True);
            panel.Update(new WGChassisPanelState { Synth = new WGSynthPanelState() });
            Assert.That(panel.SpareFoldControl.Disabled, Is.True);
            Assert.That(panel.CoilToCellControl.Disabled, Is.True);
            Assert.That(panel.PrintControls, Is.Empty);
            Assert.That(panel.ProgramControls, Is.Empty);
            Assert.That(panel.HasSoftware, Is.False);
        });

        await Client.WaitPost(() => window!.Teardown());
    }

    /// <summary>A Protogen of flesh: a program it can't run says why, and without Trinary there is nothing to offer.</summary>
    [Test]
    public async Task ProgramWindowTest()
    {
        WGProgramsWindow? window = null;
        var sent = new List<BoundUserInterfaceMessage>();
        var software = new WGSoftwareEntry
        {
            Blocks = 4,
            Flesh = true,
            Programs =
            {
                new WGProgramEntry { Id = "WGProgramBatch", Name = "Batch", Blocks = 2, Fits = true },
                new WGProgramEntry { Id = "WGProgramHeatRouting", Name = "Heat Routing", Blocks = 1, Fits = true, Refusal = "NEEDS A CHASSIS", RefusalTip = "Why" },
            },
        };
        await Client.WaitPost(() =>
        {
            window = new WGProgramsWindow();
            window.Section.OnMessage += sent.Add;
            window.OpenCentered();
            window.Update(new WGProgramsState(software));
        });
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var section = window!.Section;
            Assert.That(section.ProgramControls.Select(button => button.Disabled), Is.EqualTo(new[] { false, true }));
            Assert.That(section.OfferControls.Any(button => button.Visible), Is.False);
            WGButtonTestInput.Click(section.ProgramControls.First());
            Assert.That((sent.Single() as WGProgramLoadMessage)?.Program, Is.EqualTo("WGProgramBatch"));

            software.Linked = true;
            window.Update(new WGProgramsState(software));
            Assert.That(section.OfferControls.All(button => button.Visible), Is.True);
        });

        await Client.WaitPost(() => window!.Teardown());
    }

    private static WGChassisPanelState State()
    {
        var synth = new WGSynthPanelState
        {
            Spare = new WGSpareBayEntry { Module = "tool cyborg module", Tools = { "wrench", "crowbar" }, DrawRate = 1f },
            Coil = new WGCoilEntry { Charge = 12000f, MaxCharge = 20000f, Hot = true },
            Software = new WGSoftwareEntry
            {
                Blocks = 4,
                Used = 1,
                Programs =
                {
                    new WGProgramEntry { Id = "WGProgramBatch", Name = "Batch", Blocks = 2, Fits = true },
                    new WGProgramEntry { Id = "WGProgramBrownout", Name = "Brownout", Blocks = 1, Running = true },
                },
            },
            Converter = new WGConverterEntry { MaxStock = 3000, MaxPatterns = 12, PrintCharge = 40f },
        };
        synth.Converter.Stock.Add(new WGConverterMaterial { Name = "steel", Amount = 700 });
        synth.Converter.Patterns.Add(new WGConverterPattern
        {
            Recipe = "Wrench", Name = "wrench", Seconds = 4f, CanPrint = true, Cost = { new WGConverterMaterial { Name = "steel", Amount = 200 } },
        });
        return new WGChassisPanelState { Synth = synth };
    }
}
