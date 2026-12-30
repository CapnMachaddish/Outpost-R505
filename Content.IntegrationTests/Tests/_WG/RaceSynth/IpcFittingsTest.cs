#nullable enable
using System.Linq;
using Content.Server._WG.Biotype;
using Content.Server._WG.RaceSynth.EnergyCoil;
using Content.Server._WG.RaceSynth.SpareBay;
using Content.Server._WG.RaceSynth.Workshop;
using Content.Server._WG.Synthetics;
using Content.Server.Body.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Content.Shared._WG.RaceSynth.SpareBay;
using Content.Shared._WG.RaceSynth.Workshop;
using Content.Shared._WG.Synthetics;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>The spare bay, energy coil and converter in an IPC: the same as a Synth's, through its own bay and off its own cell.</summary>
[TestFixture]
[TestOf(typeof(WGSynthFrameComponent))]
public sealed class IpcFittingsTest : SynthGameTest
{
    private const string Steel = "Steel";

    protected override string Species => "MobIPC";

    private WGChassisBaySystem Chassis => SEntMan.System<WGChassisBaySystem>();
    private WGSpareBaySystem Bay => SEntMan.System<WGSpareBaySystem>();
    private WGEnergyCoilSystem Coils => SEntMan.System<WGEnergyCoilSystem>();
    private WGConverterSystem Workshop => SEntMan.System<WGConverterSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private Entity<WGSpareBayComponent> Spare => (Synth, SEntMan.GetComponent<WGSpareBayComponent>(Synth));
    private Entity<WGCoilBodyComponent> CoilBody => (Synth, SEntMan.GetComponent<WGCoilBodyComponent>(Synth));
    private Entity<WGConverterBodyComponent> ConverterBody => (Synth, SEntMan.GetComponent<WGConverterBodyComponent>(Synth));

    private Entity<WGEnergyCoilComponent> Coil
    {
        get
        {
            Assert.That(Coils.TryGetCoil(CoilBody, out var coil), Is.True, "the IPC has no coil.");
            return coil;
        }
    }

    private Entity<WGConverterComponent> Converter
    {
        get
        {
            Assert.That(Workshop.TryGetConverter(ConverterBody, out var converter), Is.True, "the IPC has no converter.");
            return converter;
        }
    }

    /// <summary>Plate out, cradle in, module in, bay shut, tools out: all by hand, and paid for from the cell.</summary>
    [Test]
    public async Task SpareBayFromStartToFinishTest()
    {
        await Arrive();
        EntityUid cradle = default, module = default;
        var own = 0;
        await Server.WaitAssertion(() =>
        {
            own = HandCount;
            Assert.That(Chassis.TryStartPull(Synth, Organ(Synth, "sparebay"), Synth), Is.False, "a part comes out of a shut bay.");
            SetBay(true);
            Assert.That(Chassis.TryStartPull(Synth, Organ(Synth, "sparebay"), Synth), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            foreach (var held in Hands.EnumerateHeld(Synth).ToList())
                SEntMan.DeleteEntity(held);

            cradle = Here("WGIpcSpareCradle");
            Assert.That(Chassis.TryStartInstall(Synth, Here("WGSynthSpareCradle"), Synth), Is.False, "a Synth's cradle fits an IPC.");
            Assert.That(Chassis.TryStartInstall(Synth, cradle, Synth), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Spare.Comp.Cradle, Is.EqualTo(cradle));
            module = Here("BorgModuleTool");
            Assert.That(Bay.TryStartSeat(Spare, module, Synth), Is.True);
        });
        await RunSeconds(4.5f);

        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bay.GetModule(cradle), Is.EqualTo(module));
            SetBay(false);
            before = Charge(Cell());
            Assert.That(Bay.TryUnfold(Spare), Is.True);
            Assert.That(HandCount, Is.GreaterThan(own));
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(before - Charge(Cell()), Is.EqualTo(10f).Within(2f), "the tools don't draw from the IPC's cell.");
            SEntMan.System<SharedEmpSystem>().DoEmpEffects(Synth, 0f, TimeSpan.FromSeconds(1));
            Assert.That(HandCount, Is.EqualTo(own), "a pulse leaves the tools out.");
            Assert.That(Bay.UnfoldRefusal(Spare)?.Id, Is.EqualTo("wg-spare-refuse-locked"));
            Assert.That(SEntMan.GetComponent<ItemBorgModuleComponent>(module).ProvidedContainer.ContainedEntities, Is.Not.Empty);
        });
    }

    /// <summary>An IPC made organic with a module in its bay keeps no button for tools it hasn't got.</summary>
    [Test]
    public async Task ConvertedKeepsNoActionTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var torso = Torso(Synth);
            Assert.That(Bodies.RemoveOrgan(Organ(Synth, "sparebay")), Is.True);
            var cradle = Here("WGIpcSpareCradle");
            Assert.That(Bodies.InsertOrgan(torso, cradle, "sparebay"), Is.True);
            SetBay(true);
            Assert.That(SEntMan.System<ItemSlotsSystem>()
                .TryInsert(cradle, SEntMan.GetComponent<WGSpareCradleComponent>(cradle).SlotId, Here("BorgModuleTool"), null), Is.True);
            Assert.That(ToolActions(), Is.EqualTo(1), "Precondition: the module gives the action.");

            SEntMan.System<WGBiotypeSystem>().Apply(Synth, WGBiotype.Organic, Server.ProtoMan.Index<SpeciesPrototype>("IPC"));
            Assert.That(ToolActions(), Is.Zero);
        });
    }

    private int ToolActions() => SEntMan.System<SharedActionsSystem>().GetActions(Synth)
        .Count(action => SEntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == "WGActionSpareTools");

    /// <summary>The coil fills at an APC and fills the IPC's cell. Hot, a pulse dumps it.</summary>
    [Test]
    public async Task EnergyCoilTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Coil.Comp.Charge, Is.Zero);
            SetCell(0.1f);
            Assert.That(Coils.TryStartFill(CoilBody, Here("APCBasic")), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Coil.Comp.Charge, Is.EqualTo(5000f).Within(1f));
            Assert.That(Coils.TryStartGive(CoilBody, Synth), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(Cell()), Is.EqualTo(Cell().Comp.MaxCharge).Within(5f), "the coil didn't fill the cell.");
            Assert.That(Coil.Comp.Charge, Is.EqualTo(5000f - Cell().Comp.MaxCharge * 0.9f).Within(5f), "the charge isn't paid for.");

            Coils.SetCharge(Synth, Coil, 15000f);
            Assert.That(SEntMan.HasComponent<WGCoilHotComponent>(Synth), Is.True);
            SEntMan.System<SharedEmpSystem>().DoEmpEffects(Synth, 0f, TimeSpan.FromSeconds(1));
            Assert.That(Coil.Comp.Charge, Is.Zero);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(Synth), Is.True);
        });
    }

    /// <summary>The converter takes steel and prints an IPC's hand for 40 charge. It is no stomach: an IPC still can't eat.</summary>
    [Test]
    public async Task ConverterTest()
    {
        await Arrive();
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bodies.GetBodyOrgans(Synth).Any(organ => SEntMan.HasComponent<StomachComponent>(organ.Id)), Is.False);
            var sheets = Here("SheetSteel");
            SEntMan.System<SharedStackSystem>().SetCount(sheets, 10);
            Assert.That(Workshop.TryStartFeed(ConverterBody, sheets), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Converter.Comp.Stock[Steel], Is.EqualTo(700));
            Converter.Comp.Stock["Plastic"] = 100;
            Converter.Comp.Stock["Glass"] = 250;
            Converter.Comp.Patterns.Add("LeftHandIPC");
            before = Charge(Cell());
            Assert.That(Workshop.TryPrint(ConverterBody, "LeftHandIPC"), Is.True);
            Assert.That(before - Charge(Cell()), Is.EqualTo(40f).Within(0.5f));
        });
        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            var printed = Hands.EnumerateHeld(Synth).Single();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(printed).EntityPrototype?.ID, Is.EqualTo("LeftHandIPC"));
            Assert.That(SEntMan.HasComponent<WGSynthPrintedComponent>(printed), Is.True);
        });
    }

    /// <summary>On low power none of it works. A pulled coil empties itself, and goes back in through the bay.</summary>
    [Test]
    public async Task LowPowerAndRefitTest()
    {
        await Arrive();
        EntityUid coil = default;
        await Server.WaitAssertion(() =>
        {
            var power = SEntMan.System<WGLowPowerSystem>();
            Assert.That(power.SetLowPower(Synth, true), Is.True);
            Assert.That(Coils.TryStartFill(CoilBody, Here("APCBasic")), Is.False, "the coil fills on low power.");
            Assert.That(Workshop.TryStartFeed(ConverterBody, Here("SheetSteel1")), Is.False, "the converter works on low power.");
            power.SetLowPower(Synth, false);

            coil = Coil.Owner;
            Coils.SetCharge(Synth, Coil, 4000f);
            SetBay(true);
            Assert.That(Chassis.TryStartPull(Synth, coil, Synth), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGCoilBodyComponent>(Synth), Is.False);
            Assert.That(SEntMan.GetComponent<WGEnergyCoilComponent>(coil).Charge, Is.Zero, "a coil leaves the body with charge in it.");
            Assert.That(Chassis.TryStartInstall(Synth, coil, Synth), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() => Assert.That(Coil.Owner, Is.EqualTo(coil)));
    }

    /// <summary>Someone of another species with a synthetic body has none of it, and an IPC of flesh keeps none of it.</summary>
    [Test]
    public async Task OnlyAnIpcHasThemTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var biotypes = SEntMan.System<WGBiotypeSystem>();
            var human = Here("MobHuman");
            biotypes.Apply(human, WGBiotype.Synthetic, Server.ProtoMan.Index<SpeciesPrototype>("Human"));
            Assert.That(SEntMan.System<WGChassisPanelSystem>().BuildState(human).Synth, Is.Null, "a converted body has the tab.");
            AssertBare(human);
            foreach (var part in new[] { "WGIpcSpareCradle", "WGOrganIpcEnergyCoil", "WGOrganIpcConverter" })
            {
                var item = Here(part);
                Assert.That(Bodies.InsertOrgan(Torso(human), item, SlotOf(item)), Is.False, $"{part} fits a converted body.");
            }

            var panel = SEntMan.System<WGChassisPanelSystem>().BuildState(Synth).Synth;
            Assert.That(panel?.Coil, Is.Not.Null);
            Assert.That(panel!.Converter, Is.Not.Null);
            Assert.That(panel.Software, Is.Not.Null);

            biotypes.Apply(Synth, WGBiotype.Organic, Server.ProtoMan.Index<SpeciesPrototype>("IPC"));
            AssertBare(Synth);
        });
    }

    private string SlotOf(EntityUid organ) => SEntMan.GetComponent<Content.Shared.Body.Organ.OrganComponent>(organ).SlotId;

    private void AssertBare(EntityUid body)
    {
        Assert.That(SEntMan.HasComponent<WGSpareBayComponent>(body), Is.False);
        Assert.That(SEntMan.HasComponent<WGCoilBodyComponent>(body), Is.False);
        Assert.That(SEntMan.HasComponent<WGConverterBodyComponent>(body), Is.False);
    }
}
