#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Fishing;
using Content.Server._WG.RaceFeroxi.ShedTooth;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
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
}
