#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceSlime;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Forensics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSlime;

/// <summary>A Slime Person drinks a puddle through the hand: as much as fits, traces included, and no more.</summary>
[TestFixture]
[TestOf(typeof(WGSoakUpSystem))]
public sealed class SoakUpTest : WolfmedGameTest
{
    private const string Dna = "WGSLIMETESTDNA";

    public override PoolSettings PoolSettings => PsDisconnected;

    private TestMapData _map = default!;
    private EntityUid _slime;

    private Entity<WGSoakUpComponent> Body => (_slime, SEntMan.GetComponent<WGSoakUpComponent>(_slime));

    private EntityUid Stomach()
    {
        Assert.That(SEntMan.System<BodySystem>().TryGetBodyOrganEntityComps<StomachComponent>(_slime, out var stomachs), Is.True);
        return stomachs!.Single().Owner;
    }

    private Solution Swallowed() => SlimeTestKit.Contents(SEntMan, Stomach(), StomachSystem.DefaultSolutionName);

    /// <summary>Spills on the next tile, as feet in a puddle take some of it.</summary>
    private EntityUid Spill(Solution solution)
    {
        Assert.That(SEntMan.System<PuddleSystem>().TrySpillAt(_map.GridCoords.Offset(new Vector2(1.5f, 0.5f)), solution, out var puddle, sound: false), Is.True);
        return puddle;
    }

    private async Task Arrive()
    {
        _map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, _map);
            _slime = SlimeTestKit.PlaceBody(SEntMan, _map, "MobSlimePerson");
        });
        await RunSeconds(1);
    }

    [Test]
    public async Task DrinksThePuddleAndItsTraces()
    {
        await Arrive();
        EntityUid puddle = default;
        await Server.WaitAssertion(() =>
        {
            var spill = new Solution();
            spill.AddReagent(new ReagentId("Blood", new List<ReagentData> { new DnaData { DNA = Dna } }), 10);
            spill.AddReagent("JuiceGrape", 5);
            puddle = Spill(spill);
            Assert.That(SEntMan.System<WGSoakUpSystem>().TrySoak(Body, puddle), Is.True);
            Assert.That(Swallowed().Volume.Float(), Is.EqualTo(0f), "it drank before the wait.");
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.EntityExists(puddle), Is.False, "the floor is still wet.");
                Assert.That(Swallowed().GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(10f).Within(0.1f));
                Assert.That(Swallowed().GetTotalPrototypeQuantity("JuiceGrape").Float(), Is.EqualTo(5f).Within(0.1f));
                Assert.That(SEntMan.GetComponent<ForensicsComponent>(_slime).DNAs, Does.Contain(Dna), "the evidence is gone.");
            });
        });
    }

    [Test]
    public async Task TakesOnlyWhatFits()
    {
        await Arrive();
        EntityUid puddle = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Body.Comp.Amount.Float(), Is.EqualTo(20f));
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(Stomach(), StomachSystem.DefaultSolutionName, out var stomach, out var held), Is.True);
            solutions.TryAddSolution(stomach!.Value, new Solution("Nutriment", held!.MaxVolume - 5));

            puddle = Spill(new Solution("JuiceGrape", 15));
            Assert.That(SEntMan.System<WGSoakUpSystem>().TrySoak(Body, puddle), Is.True);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SlimeTestKit.Contents(SEntMan, puddle, "puddle").Volume.Float(), Is.EqualTo(10f).Within(0.1f));
            Assert.That(SEntMan.System<WGSoakUpSystem>().TrySoak(Body, puddle), Is.False, "a full stomach takes more.");
        });
    }

    [Test]
    public async Task NeedsABareHand()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var puddle = Spill(new Solution("JuiceGrape", 15));
            var gloves = SEntMan.SpawnAttachedTo("ClothingHandsGlovesColorYellow", _map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(_slime, gloves, "gloves", silent: true, force: true), Is.True);
            Assert.That(SEntMan.System<WGSoakUpSystem>().TrySoak(Body, puddle), Is.False);
        });
    }

    [Test]
    public async Task WaterStings()
    {
        await Arrive();
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            // Its own slow healing would hide so little.
            SEntMan.RemoveComponent<PassiveDamageComponent>(_slime);
            before = Heat();
            Assert.That(SEntMan.System<WGSoakUpSystem>().TrySoak(Body, Spill(new Solution("Water", 15))), Is.True);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(Heat(), Is.GreaterThan(before), "water doesn't sting."));
    }

    private float Heat() => SEntMan.GetComponent<DamageableComponent>(_slime).Damage.DamageDict.GetValueOrDefault("Heat").Float();
}
