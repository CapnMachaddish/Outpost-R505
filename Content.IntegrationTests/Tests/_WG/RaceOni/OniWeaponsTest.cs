#nullable enable
using System.Collections.Generic;
using Content.Server._WG.RaceOni.Weapons;
using Content.Server.Construction;
using Content.Shared._WG.RaceOni.Weapons;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Storage;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>The club gets heavier step by step and only an Oni swings it in full. The war bow drives an arrow harder for one shot.</summary>
[TestFixture]
[TestOf(typeof(WGOniWeaponSystem))]
public sealed class OniWeaponsTest
{
    [Test]
    public async Task TheClubGrowsInAnOnisHands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var hands = server.System<SharedHandsSystem>();
        var wield = server.System<SharedWieldableSystem>();
        var melee = server.System<SharedMeleeWeaponSystem>();
        var construction = server.System<ConstructionSystem>();

        await server.WaitAssertion(() =>
        {
            var oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            var human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            foreach (var (id, damage) in new[] { ("WGOniClub", 14f), ("WGOniClubBanded", 20f), ("WGOniClubStudded", 27f) })
            {
                var club = entMan.SpawnAttachedTo(id, OniTestFloor.At(map, 0));
                Assert.That(hands.TryPickupAnyHand(human, club, checkActionBlocker: false, animate: false), Is.True);
                var grip = entMan.GetComponent<WieldableComponent>(club);
                Assert.That(wield.TryWield(club, grip, human), Is.False, $"a Human took {id} in both hands");
                Assert.That(melee.GetDamage(club, human).GetTotal().Float(), Is.EqualTo(12f).Within(0.05f), id);
                Assert.That(hands.TryDrop(human, club, checkActionBlocker: false), Is.True);

                Assert.That(hands.TryPickupAnyHand(oni, club, checkActionBlocker: false, animate: false), Is.True);
                Assert.That(wield.TryWield(club, grip, oni), Is.True);
                // An Oni hits a tenth harder with anything.
                Assert.That(melee.GetDamage(club, oni).GetTotal().Float(), Is.EqualTo(damage * 1.1f).Within(0.05f), id);
                entMan.DeleteEntity(club);
            }

            var start = entMan.SpawnAttachedTo("WGOniClub", OniTestFloor.At(map, 0));
            Assert.That(construction.ChangeNode(start, null, "banded"), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheClubStaysOutOfBags()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var containers = server.System<SharedContainerSystem>();

        await server.WaitAssertion(() =>
        {
            var club = entMan.SpawnAttachedTo("WGOniClub", OniTestFloor.At(map, 0));
            var bag = entMan.SpawnAttachedTo("ClothingBackpackDuffel", OniTestFloor.At(map, 0));
            var box = entMan.SpawnAttachedTo("SafetyDepositBoxLarge", OniTestFloor.At(map, 0));
            Assert.That(containers.CanInsert(club, containers.GetContainer(bag, StorageComponent.ContainerId)), Is.False);
            Assert.That(containers.CanInsert(club, containers.GetContainer(box, StorageComponent.ContainerId)), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBowDrivesAnArrowOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var hands = server.System<SharedHandsSystem>();
        var wield = server.System<SharedWieldableSystem>();
        EntityUid oni = default, human = default, bow = default, arrow = default;
        var usual = 0f;
        float Damage() => entMan.GetComponent<ProjectileComponent>(arrow).Damage.GetTotal().Float();

        await server.WaitAssertion(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            bow = entMan.SpawnAttachedTo("WGOniWarBow", OniTestFloor.At(map, 0));
            var grip = entMan.GetComponent<WieldableComponent>(bow);
            Assert.That(hands.TryPickupAnyHand(human, bow, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(wield.TryWield(bow, grip, human), Is.False, "a Human drew it");
            Assert.That(hands.TryDrop(human, bow, checkActionBlocker: false), Is.True);
            Assert.That(hands.TryPickupAnyHand(oni, bow, checkActionBlocker: false, animate: false), Is.True);
        });
        // A try starts the bow's delay of 1.7 seconds, a refused one too.
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(wield.TryWield(bow, entMan.GetComponent<WieldableComponent>(bow), oni), Is.True);

            arrow = entMan.SpawnAttachedTo("ArrowRegular", OniTestFloor.At(map, 0));
            usual = Damage();
            entMan.EventBus.RaiseLocalEvent(bow, new AmmoShotEvent { FiredProjectiles = new List<EntityUid> { arrow } });
            Assert.That(Damage(), Is.EqualTo(usual * 1.6f).Within(0.1f));

            // Saved in between, it still knows what it was.
            var saved = server.ResolveDependency<ISerializationManager>().WriteValueAs<MappingDataNode>(typeof(WGWarArrowComponent), entMan.GetComponent<WGWarArrowComponent>(arrow), alwaysWrite: true);
            Assert.That(saved.Has("usual"), Is.True, "a saved arrow would come back with no damage");

            Assert.That(hands.TryPickupAnyHand(human, arrow, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(Damage(), Is.EqualTo(usual).Within(0.01f), "the arrow kept the bow's strength");
        });

        await pair.CleanReturnAsync();
    }
}
