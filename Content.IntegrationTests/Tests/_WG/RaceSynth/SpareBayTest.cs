#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceSynth.SpareBay;
using Content.Server.Cargo.Systems;
using Content.Server.Cuffs;
using Content.Shared._WG.RaceSynth.SpareBay;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Cuffs.Components;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Lube;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>A Synth's spare bay: which modules fit, tools on extra hands, and every way they go back to their module.</summary>
[TestFixture]
[TestOf(typeof(WGSpareBaySystem))]
public sealed class SpareBayTest : SynthGameTest
{
    private const string Module = "BorgModuleTool";

    private EntityUid _cradle;
    private EntityUid _module;

    private WGSpareBaySystem Bay => SEntMan.System<WGSpareBaySystem>();
    private Entity<WGSpareBayComponent> Body => (Synth, SEntMan.GetComponent<WGSpareBayComponent>(Synth));
    private bool Out => SEntMan.HasComponent<WGSpareToolsOutComponent>(Synth);
    private IReadOnlyList<EntityUid> Stowed => SEntMan.GetComponent<ItemBorgModuleComponent>(_module).ProvidedContainer.ContainedEntities;

    /// <summary>Swaps the brick for a cradle, with a module in it.</summary>
    private void Fit(string module = Module)
    {
        var brick = Organ(Synth, "appendix");
        Assert.That(Bodies.RemoveOrgan(brick), Is.True, "the brick doesn't come out.");
        _cradle = Here("WGSynthSpareCradle");
        Assert.That(Bodies.InsertOrgan(Torso(Synth), _cradle, "appendix"), Is.True, "the cradle doesn't fit the spare slot.");
        _module = Here(module);
        var slot = SEntMan.GetComponent<WGSpareCradleComponent>(_cradle).SlotId;
        Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(_cradle, slot, _module, null), Is.True, "the module doesn't fit the cradle.");
    }

    [Test]
    public async Task ToolsComeOutOnExtraHandsTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var own = HandCount;
            Fit();
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(Bay.TryUnfold(Body), Is.True);

            var tools = SEntMan.GetComponent<WGSpareToolsOutComponent>(Synth).Hands.Values.ToList();
            Assert.That(tools, Has.Count.GreaterThan(4), "the tool module folds out its tools.");
            Assert.That(HandCount, Is.EqualTo(own + tools.Count), "each tool has a hand of its own.");
            Assert.That(hands.CountFreeableHands((Synth, SEntMan.GetComponent<Content.Shared.Hands.Components.HandsComponent>(Synth))), Is.EqualTo(own),
                "the Synth's own hands aren't free, or a tool can be put down.");
            foreach (var tool in tools)
            {
                Assert.That(SEntMan.HasComponent<UnremoveableComponent>(tool), Is.True);
                Assert.That(hands.TryDrop(Synth, tool), Is.False, "a tool can be dropped.");
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(tool), Is.Zero, "a tool can be sold.");
            }

            Bay.Fold(Synth);
            Assert.That(HandCount, Is.EqualTo(own));
            Assert.That(Stowed, Is.SupersetOf(tools), "the tools didn't go back to their module.");
            Assert.That(tools.Any(tool => SEntMan.HasComponent<UnremoveableComponent>(tool)), Is.False);

            Assert.That(Bay.TryUnfold(Body), Is.True);
            Assert.That(SEntMan.GetComponent<WGSpareToolsOutComponent>(Synth).Hands.Values, Is.EquivalentTo(tools), "it made new tools.");
        });
    }

    /// <summary>A tool that slips out of its hand, as a lubed one does, goes back in the module and leaves no hand behind.</summary>
    [Test]
    public async Task SlippedToolGoesBackTest()
    {
        await Arrive();
        EntityUid slippery = default;
        var own = 0;
        await Server.WaitAssertion(() =>
        {
            own = HandCount;
            Fit();
            Assert.That(Bay.TryUnfold(Body), Is.True);
            slippery = SEntMan.GetComponent<WGSpareToolsOutComponent>(Synth).Hands.Values.First();
            Bay.Fold(Synth);
            SEntMan.EnsureComponent<LubedComponent>(slippery).SlipsLeft = 5;

            Assert.That(Bay.TryUnfold(Body), Is.True);
            Assert.That(Stowed, Does.Not.Contain(slippery), "Precondition: it slips out of the hand.");
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stowed, Does.Contain(slippery), "the tool stayed on the floor.");
            var tools = SEntMan.GetComponent<WGSpareToolsOutComponent>(Synth);
            Assert.That(tools.Hands.Values, Does.Not.Contain(slippery));
            Assert.That(HandCount, Is.EqualTo(own + tools.Hands.Count), "its hand is still there.");
        });
    }

    /// <summary>However the tools go in, they are in the module after, and the Synth has its own hands only.</summary>
    [TestCase("bay")]
    [TestCase("emp")]
    [TestCase("cuffs")]
    [TestCase("shove")]
    [TestCase("fall")]
    [TestCase("locker")]
    [TestCase("module")]
    [TestCase("cradle")]
    [TestCase("gib")]
    [TestCase("component")]
    public async Task EveryWayInTest(string way)
    {
        await Arrive();
        List<EntityUid> tools = new();
        var own = 0;
        await Server.WaitAssertion(() =>
        {
            own = HandCount;
            Fit();
            Assert.That(Bay.TryUnfold(Body), Is.True);
            tools = SEntMan.GetComponent<WGSpareToolsOutComponent>(Synth).Hands.Values.ToList();
            Assert.That(tools, Is.Not.Empty);
            GoIn(way);
            Assert.That(Out, Is.False, $"{way} leaves the tools out.");
            Assert.That(Stowed, Is.SupersetOf(tools), $"{way} loses tools.");
            if (way != "gib")
                Assert.That(HandCount, Is.EqualTo(own), $"{way} leaves an extra hand.");
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(tools.All(tool => SEntMan.EntityExists(tool)), Is.True, $"{way} deletes tools.");
            Assert.That(SEntMan.EntityExists(_module), Is.True, $"{way} deletes the module.");
        });
    }

    private void GoIn(string way)
    {
        var bus = SEntMan.EventBus;
        switch (way)
        {
            case "bay":
                SetBay(true);
                Assert.That(Bay.TryUnfold(Body), Is.False, "the tools come out with the bay open.");
                break;
            case "emp":
                SEntMan.System<SharedEmpSystem>().DoEmpEffects(Synth, 0f, TimeSpan.FromSeconds(1));
                Assert.That(Bay.UnfoldRefusal(Body)?.Id, Is.EqualTo("wg-spare-refuse-locked"), "a pulse doesn't lock them in.");
                break;
            case "cuffs":
                var officer = Here("MobHuman");
                var cuffs = Here("Handcuffs");
                Assert.That(SEntMan.System<CuffableSystem>().TryAddNewCuffs(Synth, officer, cuffs), Is.True);
                var cuffed = SEntMan.GetComponent<CuffableComponent>(Synth);
                Assert.That(cuffed.CanStillInteract, Is.False, "one pair of cuffs doesn't hold a Synth with tools out.");
                Assert.That(Bay.TryUnfold(Body), Is.False, "the tools come out in cuffs.");
                break;
            case "shove":
                var tool = SEntMan.GetComponent<WGSpareToolsOutComponent>(Synth).Hands.Keys.First();
                Assert.That(SEntMan.System<SharedHandsSystem>().TrySetActiveHand(Synth, tool), Is.True);
                var shove = new DisarmedEvent(Synth, Synth, 0f);
                bus.RaiseLocalEvent(Synth, ref shove);
                Assert.That(shove.Handled, Is.True, "a shove does nothing to a hand with a tool in it.");
                break;
            case "fall":
                var drop = new DropHandItemsEvent();
                bus.RaiseLocalEvent(Synth, ref drop);
                break;
            case "locker":
                var locker = Beside("LockerSteel");
                var inside = SEntMan.System<SharedContainerSystem>().EnsureContainer<Container>(locker, "wg-test");
                Assert.That(SEntMan.System<SharedContainerSystem>().Insert(Synth, inside, force: true), Is.True);
                break;
            case "module":
                SetBay(true);
                Assert.That(Bay.TryPull(Body, Synth), Is.True);
                break;
            case "cradle":
                Assert.That(Bodies.RemoveOrgan(_cradle), Is.True);
                Assert.That(SEntMan.HasComponent<WGSpareBayComponent>(Synth), Is.False);
                break;
            case "gib":
                Bodies.GibBody(Synth);
                break;
            case "component":
                SEntMan.RemoveComponent<WGSpareToolsOutComponent>(Synth);
                break;
        }
    }

    /// <summary>Tools draw 1 a second on top of the chassis's 0.4, and a flat cell folds them in.</summary>
    [Test]
    public async Task ToolsDrawChargeTest()
    {
        await Arrive();
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            Fit();
            Assert.That(Bay.TryUnfold(Body), Is.True);
            before = Charge(Cell());
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(before - Charge(Cell()), Is.EqualTo(14f).Within(3f));
            Batteries.SetCharge(Cell().Owner, 1f);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Out, Is.False, "the tools stay out on a flat cell."));
    }

    /// <summary>Every module on the cradle's list fits and has tools; every other one in the game is refused.</summary>
    [Test]
    public async Task OnlyWorkModulesFitTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var cradle = Here("WGSynthSpareCradle");
            Entity<WGSpareCradleComponent> ent = (cradle, SEntMan.GetComponent<WGSpareCradleComponent>(cradle));
            var rules = SEntMan.System<WGSpareModuleSystem>();
            var fits = 0;
            var refused = 0;
            Assert.Multiple(() =>
            {
                foreach (var prototype in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (prototype.Abstract || !prototype.HasComp<BorgModuleComponent>(SEntMan.ComponentFactory))
                        continue;

                    var module = Here(prototype.ID);
                    var refusal = rules.Refusal(ent, module);
                    SEntMan.DeleteEntity(module);
                    if (ent.Comp.Modules.Contains(prototype.ID))
                    {
                        fits++;
                        Assert.That(refusal, Is.Null, $"{prototype.ID} is listed and doesn't fit.");
                    }
                    else
                    {
                        refused++;
                        Assert.That(refusal, Is.Not.Null, $"{prototype.ID} isn't listed and fits.");
                    }
                }

                Assert.That(fits, Is.EqualTo(ent.Comp.Modules.Count), "the list names a module that doesn't exist.");
                Assert.That(refused, Is.GreaterThan(10), "found no weapon, faction or xenoborg modules to refuse.");
            });

            foreach (var weapon in new[] { "BorgModuleSecurity", "BorgModuleMercenary", "BorgModuleSyndicateWeapon", "BorgModuleEsword", "BorgModuleOperative" })
            {
                // Listed by mistake, they still don't fit: their items are weapons.
                ent.Comp.Modules.Add(weapon);
                Assert.That(rules.Refusal(ent, Here(weapon)), Is.Not.Null, $"{weapon} fits once it is listed.");
            }
        });
    }

    /// <summary>A Synth's cradle works in a Synth's own torso and goes in no other body.</summary>
    [Test]
    public async Task OnlyASynthHasTheSlotTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var human = Here("MobHuman");
            var appendix = Bodies.GetBodyOrgans(human).FirstOrDefault(organ => organ.Component.SlotId == "appendix").Id;
            if (appendix.IsValid())
                Bodies.RemoveOrgan(appendix);

            Bodies.TryCreateOrganSlot(Torso(human), "appendix", out _);
            Assert.That(Bodies.InsertOrgan(Torso(human), Here("WGSynthSpareCradle"), "appendix"), Is.False, "a cradle fits someone else.");
            Assert.That(SEntMan.HasComponent<WGSpareBayComponent>(human), Is.False);
            Assert.That(Bodies.InsertOrgan(Torso(Here("MobIPC")), Here("WGSynthSpareCradle"), "appendix"), Is.False, "an IPC has a Synth's slot.");
        });
    }

    /// <summary>A module goes in and out through the open bay, 4 seconds each on yourself.</summary>
    [Test]
    public async Task SwapThroughTheBayTest()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Fit();
            Assert.That(Bay.TryStartPull(Body, Synth), Is.False, "the module comes out of a shut bay.");
            SetBay(true);
            Assert.That(Bay.TryStartPull(Body, Synth), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(Bay.GetModule(_cradle), Is.EqualTo(_module), "it came out too soon."));
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bay.GetModule(_cradle), Is.Null);
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(Synth, _module, out _), Is.True);
            Assert.That(Bay.TryStartSeat(Body, _module, Synth), Is.True);
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bay.GetModule(_cradle), Is.EqualTo(_module));
            Assert.That(Bay.TryUnfold(Body), Is.False, "the tools come out with the bay open.");
            SetBay(false);
            Assert.That(Bay.TryUnfold(Body), Is.True);
        });
    }
}
