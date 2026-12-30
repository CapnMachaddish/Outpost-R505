#nullable enable
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server.NPC.HTN;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Atmos;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.NPC;
using Robust.Shared.IoC;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Mobs judge air by their own lungs, a learned hazard tile is ignored by a mob protected from what hurt there, a
/// bottomless mob's revolver and laser come back full, and a magazine inside a gun isn't loose ammo.
/// </summary>
[TestFixture]
[TestOf(typeof(MobEvaSystem))]
public sealed class NumobEvaBreathTest
{
    [Test]
    public void HumanBreathTest()
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);

        var nitrogen = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        nitrogen.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);

        var foul = air.Clone();
        foul.AdjustMoles(Gas.Plasma, 1f);

        Assert.Multiple(() =>
        {
            Assert.That(MobEvaSystem.IsBreathable(air, Atmospherics.OneAtmosphere), "station air isn't breathable for a human");
            Assert.That(MobEvaSystem.IsBreathable(nitrogen, Atmospherics.OneAtmosphere), Is.False, "pure nitrogen is breathable for a human");
            Assert.That(MobEvaSystem.IsBreathable(foul, Atmospherics.OneAtmosphere), Is.False, "plasma-laced air is breathable for a human");
        });
    }

    [Test]
    public async Task VoxBreathesNitrogenTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var eva = entMan.System<MobEvaSystem>();
            var vox = entMan.SpawnAttachedTo("MobVox", map.GridCoords);
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var voxBreath = eva.Breath(vox);
            var humanBreath = eva.Breath(human);

            var nitrogen = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            nitrogen.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);

            Assert.Multiple(() =>
            {
                Assert.That(voxBreath.BreathesGas((int) Gas.Nitrogen), "a vox doesn't breathe nitrogen");
                Assert.That(voxBreath.FoulGas((int) Gas.Oxygen), "oxygen isn't foul to a vox");
                Assert.That(voxBreath.BreathesGas((int) Gas.Oxygen), Is.False, "a vox breathes oxygen");
                Assert.That(humanBreath.BreathesGas((int) Gas.Oxygen), "a human doesn't breathe oxygen");
                Assert.That(humanBreath.FoulGas((int) Gas.Nitrogen), Is.False, "nitrogen is foul to a human");
                Assert.That(eva.IsBreathable(vox, nitrogen, Atmospherics.OneAtmosphere), "a vox can't breathe pure nitrogen");
                Assert.That(eva.IsBreathable(human, nitrogen, Atmospherics.OneAtmosphere), Is.False, "a human can breathe pure nitrogen");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A mob asleep has its magboots and jetpack checked seldom, but at once when it wakes.</summary>
    [Test]
    public async Task WakingChecksGearAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var gear = em.EnsureComponent<MobEvaGearComponent>(mob);
            em.RemoveComponent<ActiveNPCComponent>(mob);
            var later = server.Timing.CurTime + TimeSpan.FromMinutes(1);
            gear.NextToggle = later;
            em.EnsureComponent<ActiveNPCComponent>(mob);
            Assert.That(gear.NextToggle, Is.LessThanOrEqualTo(server.Timing.CurTime), "A mob that woke waits for its asleep check.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TreatmentThresholdsBelongToEachMob()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var gate = new MobHurtPrecondition();
            IoCManager.InjectDependencies(gate);
            gate.Initialize(em.EntitySysManager);
            foreach (var cautious in new[] { true, false })
            {
                var mob = em.SpawnAttachedTo(cautious ? "WGTimidGoat" : "WGPatternDragon", map.GridCoords);
                var use = em.EnsureComponent<MobItemUseComponent>(mob);
                var board = em.GetComponent<HTNComponent>(mob).Blackboard;
                var wound = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
                em.System<DamageableSystem>().TryChangeDamage(mob, wound, ignoreResistances: true);
                Assert.That(em.System<NumobSystem>().Hurt(mob), Is.GreaterThan(0f).And.LessThan(1f));
                use.CombatTreatment = cautious ? 0f : 1f;
                use.SafeTreatment = 0f;
                gate.UnderFire = true;
                Assert.That(gate.IsMet(board), Is.EqualTo(cautious));
                gate.UnderFire = false;
                Assert.That(gate.IsMet(board));
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PursuitUsesTravelersLungs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitPost(() => em.EnsureComponent<GridAtmosphereComponent>(map.Grid));
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            var air = server.System<AtmosphereSystem>().GetTileMixture(map.Grid.Owner, null, map.Tile.GridIndices, true)!;
            air.Clear();
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.Temperature = Atmospherics.T20C;
            var human = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var vox = em.SpawnAttachedTo("MobVox", map.GridCoords);
            var eva = server.System<MobEvaSystem>();
            Assert.That(eva.InBreathableAir(human, 1f));
            Assert.That(eva.InBreathableAir(vox, 1f), Is.False);
            Assert.That(server.System<MobSensesSystem>().UnsafePursuit(human, vox), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProtectedFromLearnedHurtTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var hazards = entMan.System<MobHazardSystem>();
            var grid = map.Grid.Owner;
            var tile = map.Tile.GridIndices;
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(hazards.Protected(mob, MobHurtKind.Pressure, grid, tile), Is.False,
                    "a bare human counts as protected from vacuum");
                Assert.That(hazards.Protected(mob, MobHurtKind.ToxicAir, grid, tile), Is.False,
                    "a human without internals counts as protected from foul air");
            });

            entMan.EnsureComponent<PressureImmunityComponent>(mob);
            entMan.EnsureComponent<BreathingImmunityComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(hazards.Protected(mob, MobHurtKind.Pressure, grid, tile),
                    "a pressure-immune mob still fears a vacuum tile");
                Assert.That(hazards.Protected(mob, MobHurtKind.ToxicAir, grid, tile),
                    "a mob that needn't breathe still fears foul air");
                Assert.That(hazards.Protected(mob, MobHurtKind.Pressure | MobHurtKind.Other, grid, tile), Is.False,
                    "an unknown hurt was waved off");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BottomlessRefillsRevolverAndLaserTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var inventory = entMan.System<MobInventorySystem>();
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EnsureComponent<MobInventoryComponent>(mob).Bottomless = true;

            var revolver = entMan.SpawnAttachedTo("WeaponRevolverInspector", map.GridCoords);
            var cylinder = entMan.GetComponent<RevolverAmmoProviderComponent>(revolver);
            for (var i = 0; i < cylinder.Chambers.Length; i++)
                cylinder.Chambers[i] = null;

            var laser = entMan.SpawnAttachedTo("WeaponLaserGun", map.GridCoords);
            Assert.That(entMan.TryGetComponent<BatteryComponent>(laser, out var battery), "the laser has no battery of its own");
            entMan.System<BatterySystem>().SetCharge(laser, 0f, battery);

            Assert.Multiple(() =>
            {
                Assert.That(inventory.IsBottomless(mob, revolver), "an empty revolver isn't bottomless");
                Assert.That(inventory.RefillBottomless(mob, revolver), "the revolver wasn't refilled");
                Assert.That(cylinder.Chambers, Is.All.EqualTo(true), "the revolver's cylinder isn't full");
                Assert.That(inventory.IsBottomless(mob, laser), "a laser isn't bottomless");
                Assert.That(inventory.RefillBottomless(mob, laser), "the laser wasn't recharged");
                Assert.That(battery!.CurrentCharge, Is.EqualTo(battery.MaxCharge), "the laser isn't full");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MagazineInGunIsNotLooseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var items = entMan.System<MobItemUseSystem>();
            var pistol = entMan.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);
            var loaded = entMan.System<ItemSlotsSystem>().GetItemOrNull(pistol, "gun_magazine");
            var loose = entMan.SpawnAttachedTo("Magazine45_ACPPistolFMJ", map.GridCoords);

            Assert.That(loaded, Is.Not.Null, "the pistol spawned without a magazine");
            Assert.Multiple(() =>
            {
                Assert.That(items.InGun(loaded!.Value), "a loaded magazine isn't seen as in a gun");
                Assert.That(items.InGun(loose), Is.False, "a loose magazine is seen as in a gun");
            });
        });

        await pair.CleanReturnAsync();
    }
}
