#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Fishing;
using Content.Server._WG.RaceFeroxi.ShedTooth;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Tools;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceFeroxi;

/// <summary>A shed tooth weakens the bite for a while, names only a giver who wants it, sells for nothing and makes a lure.</summary>
[TestFixture]
[TestOf(typeof(WGShedToothSystem))]
public sealed class ShedToothTest
{
    [Test]
    public async Task AToothNamesItsGiverOnlyIfTheyMarkIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var shed = entMan.System<WGShedToothSystem>();
        var teeth = entMan.System<WGFeroxiToothSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var melee = entMan.System<SharedMeleeWeaponSystem>();
        EntityUid shark = default, friend = default, cloth = default;
        WGShedToothComponent mouth = default!;
        Entity<WGFeroxiToothComponent> tooth = default;
        var bite = 0f;

        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            shark = entMan.SpawnAttachedTo("MobFeroxi", map.GridCoords);
            friend = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            mouth = entMan.GetComponent<WGShedToothComponent>(shark);
            mouth.WorkTime = TimeSpan.FromSeconds(0.5);
            bite = melee.GetDamage(shark, shark).GetTotal().Float();
            Assert.That(shed.TryShed((shark, mouth)), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var held = hands.EnumerateHeld(shark).Single();
            tooth = (held, entMan.GetComponent<WGFeroxiToothComponent>(held));
            Assert.That(tooth.Comp!.Giver, Is.Null, "the tooth names its giver by itself");
            Assert.That(entMan.System<PricingSystem>().GetPrice(tooth), Is.Zero);
            Assert.That(melee.GetDamage(shark, shark).GetTotal().Float(), Is.EqualTo(bite * 4f / 7f).Within(0.05f), "the bite isn't sore");
            Assert.That(shed.TryShed((shark, mouth)), Is.False, "a second tooth came loose at once");

            Assert.That(hands.TryDrop(shark, tooth), Is.True);
            Assert.That(hands.TryPickupAnyHand(friend, tooth), Is.True);
            Assert.That(teeth.TryMark(tooth, friend), Is.False, "someone else signed it");
            Assert.That(teeth.TryMark(tooth, shark), Is.False, "it was signed out of someone else's hand");

            Assert.That(hands.TryDrop(friend, tooth), Is.True);
            Assert.That(hands.TryPickupAnyHand(shark, tooth), Is.True);
            Assert.That(teeth.TryMark(tooth, shark), Is.True);
            Assert.That(tooth.Comp!.Giver, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(shark).EntityName));
            Assert.That(teeth.TryMark(tooth, shark), Is.False, "it was signed twice");

            tooth.Comp!.StringTime = TimeSpan.FromSeconds(0.5);
            cloth = entMan.SpawnAttachedTo("MaterialCloth1", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(shark, cloth), Is.True);
            entMan.EventBus.RaiseLocalEvent(tooth, new InteractUsingEvent(shark, cloth, tooth, entMan.GetComponent<TransformComponent>(shark).Coordinates));
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(tooth), Is.False, "the tooth is still there next to the necklace");
            var necklace = entMan.EntityQuery<WGFeroxiToothComponent>().Single();
            Assert.That(necklace.Necklace, Is.Null);
            Assert.That(necklace.Giver, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(shark).EntityName), "the name was lost");

            mouth.SoreUntil = server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(melee.GetDamage(shark, shark).GetTotal().Float(), Is.EqualTo(bite).Within(0.01f), "the bite never got better");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loose tooth goes in the knife slot of a boot, without counting as a knife anywhere else.</summary>
    [Test]
    public async Task AToothFitsInABoot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var slots = entMan.System<ItemSlotsSystem>();
            var boots = entMan.SpawnAttachedTo("ClothingShoesBootsJack", map.GridCoords);
            var tooth = entMan.SpawnAttachedTo("WGFeroxiTooth", map.GridCoords);
            var crowbar = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);

            Assert.That(slots.TryInsert(boots, "item", crowbar, null), Is.False, "Precondition: the slot takes anything.");
            Assert.That(slots.TryInsert(boots, "item", tooth, null), Is.True, "the tooth doesn't fit in the boot");
            Assert.That(entMan.System<TagSystem>().HasTag(tooth, "Knife"), Is.False, "the tooth became a knife");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ALureQuickensTenCasts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var (shark, _) = await SnapFishingTest.SpawnInLake(pair);

        await server.WaitAssertion(() =>
        {
            var here = entMan.GetComponent<TransformComponent>(shark).Coordinates;
            var rod = entMan.SpawnAttachedTo("WGFishingRod", here);
            var tooth = entMan.SpawnAttachedTo("WGFeroxiTooth", here);
            Assert.That(hands.TryPickupAnyHand(shark, rod), Is.True);
            entMan.EventBus.RaiseLocalEvent(rod, new InteractUsingEvent(shark, tooth, rod, here));

            var line = entMan.GetComponent<WGFishingRodComponent>(rod);
            Assert.That(line.LureCasts, Is.EqualTo(10));

            entMan.EventBus.RaiseLocalEvent(rod, new AfterInteractEvent(shark, rod, null, here.Offset(new Vector2(1f, 0f)), true));
            Assert.That(line.Angler, Is.EqualTo(shark), "the line wasn't cast");
            Assert.That(line.LureCasts, Is.EqualTo(9));
            var wait = (line.BiteAt - server.ResolveDependency<IGameTiming>().CurTime).TotalSeconds;
            Assert.That(wait, Is.InRange(8 * 0.8 - 0.01, 22 * 0.8 + 0.01));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loose tooth stabs, for as much as a bare fist does.</summary>
    [Test]
    public async Task AToothStabsLikeAFist()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var melee = entMan.System<SharedMeleeWeaponSystem>();
        EntityUid attacker = default, victim = default, tooth = default;

        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            attacker = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            victim = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            tooth = entMan.SpawnAttachedTo("WGFeroxiTooth", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(attacker, tooth), Is.True);
            entMan.System<SharedCombatModeSystem>().SetInCombatMode(attacker, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<MeleeWeaponComponent>(tooth, out var weapon), Is.True, "the tooth is no weapon");
            weapon!.NextAttack = server.ResolveDependency<IGameTiming>().CurTime;
            var before = entMan.GetComponent<DamageableComponent>(victim).TotalDamage;
            Assert.That(melee.AttemptLightAttack(attacker, tooth, weapon, victim), Is.True, "no stab was made");
            Assert.That(entMan.GetComponent<DamageableComponent>(victim).TotalDamage, Is.GreaterThan(before), "the stab did nothing");
            Assert.That(weapon.Damage.DamageDict.Single(), Is.EqualTo(new KeyValuePair<string, FixedPoint2>("Piercing", 5)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loose tooth is a slicing tool, and butchers what a knife does.</summary>
    [Test]
    public async Task AToothSlicesAndButchers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid carcass = default;

        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var tooth = entMan.SpawnAttachedTo("WGFeroxiTooth", map.GridCoords);
            carcass = entMan.SpawnAttachedTo("MobCow", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            Assert.That(entMan.System<SharedToolSystem>().HasQuality(tooth, "Slicing"), Is.True, "the tooth is no slicing tool");

            entMan.System<MobStateSystem>().ChangeMobState(carcass, MobState.Dead);
            var butcher = entMan.GetComponent<ButcherableComponent>(carcass);
            Assert.That(butcher.Type, Is.EqualTo(ButcheringType.Knife), "Precondition: a knife doesn't butcher it.");
            butcher.ButcherDelay = 0.5f;
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, tooth), Is.True);
            entMan.System<SharedInteractionSystem>().InteractUsing(user, tooth, carcass, entMan.GetComponent<TransformComponent>(carcass).Coordinates);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() => Assert.That(entMan.EntityExists(carcass), Is.False, "the tooth didn't butcher the carcass"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A loose tooth cuts food into the slices a kitchen knife does, and is no surgery tool.</summary>
    [TestCase("KitchenKnife")]
    [TestCase("WGFeroxiTooth")]
    public async Task AToothSlicesFoodLikeAKitchenKnife(string blade)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid bread = default;

        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var held = entMan.SpawnAttachedTo(blade, map.GridCoords);
            bread = entMan.SpawnAttachedTo("FoodBreadBanana", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, held), Is.True);
            entMan.System<SharedInteractionSystem>().InteractUsing(user, held, bread, entMan.GetComponent<TransformComponent>(bread).Coordinates);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(bread), Is.False, $"{blade} didn't slice the bread");
            var slices = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "FoodBreadBananaSlice" && xform.MapID == map.MapId)
                    slices++;
            }

            Assert.That(slices, Is.EqualTo(5), $"{blade} cut the wrong number of slices");

            var tooth = entMan.SpawnAttachedTo("WGFeroxiTooth", map.GridCoords);
            Assert.That(entMan.HasComponent<SurgeryToolComponent>(tooth), Is.False, "the tooth became a surgery tool");
            Assert.That(entMan.HasComponent<ScalpelComponent>(tooth), Is.False, "the tooth became a scalpel");
        });

        await pair.CleanReturnAsync();
    }
}
