#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Avali.Feathers;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceAvali.PackBraid;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Forensics;
using Content.Shared._WG.RaceAvali.PackBraid;
using Content.Shared.Forensics.Components;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceAvali;

/// <summary>A braid takes the feathers of two people or more who are there and agree, and names everyone in it.</summary>
[TestFixture]
[TestOf(typeof(WGPackBraidSystem))]
public sealed class PackBraidTest
{
    [Test]
    public void ReadsThePackOutOfNames()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGPackNames.PackOf("Ko Aviator Pack"), Is.EqualTo("Aviator Pack"));
            Assert.That(WGPackNames.PackOf("Ko"), Is.Null);
            Assert.That(WGPackNames.PackOf("Wolf Pack"), Is.Null, "a first name was taken for a pack");
            Assert.That(WGPackNames.PackOf(new[] { "Nomi Hullguard Pack", "Ko Aviator Pack", "Runo Aviator Pack", "Zed Smith" }), Is.EqualTo("Aviator Pack"));
            Assert.That(WGPackNames.PackOf(new[] { "Zed Smith" }), Is.Null);
        });
    }

    [Test]
    public async Task WeavesGivenFeathersAndAFriend()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ask = entMan.System<WGPlayerAskSystem>();
        var braids = entMan.System<WGPackBraidSystem>();
        var transform = entMan.System<SharedTransformSystem>();

        EntityUid ko = default, nomi = default, human = default, feather = default, cloth = default;
        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            var meta = entMan.System<MetaDataSystem>();
            ko = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            nomi = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            meta.SetEntityName(ko, "Ko Aviator Pack");
            meta.SetEntityName(nomi, "Nomi Aviator Pack");
            cloth = entMan.SpawnAttachedTo("MaterialCloth", map.GridCoords);
        });
        // What people are called by follows their name a tick later.
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            feather = Preen(ko);
            Preen(ko);
            Assert.That(braids.TryPlan(feather, ko, cloth), Is.False, "one person made a pack");

            Preen(nomi);
            transform.SetCoordinates(nomi, map.GridCoords.Offset(new Vector2(5f, 0f)));
            Assert.That(braids.TryPlan(feather, ko, cloth), Is.False, "wove the feather of someone who isn't there");
            transform.SetCoordinates(nomi, map.GridCoords);
        });
        await pair.RunTicksSync(5);

        var pieces = 0;
        await server.WaitAssertion(() =>
        {
            pieces = entMan.GetComponent<StackComponent>(cloth).Count;
            Assert.That(braids.TryPlan(feather, ko, cloth), Is.True);
            Assert.That(entMan.GetComponent<WGBraidPlanComponent>(ko).Weaving, Is.False, "started before the owner agreed");
            Assert.That(ask.TryAccept(nomi, "WGPackBraidFeather"), Is.True);
            Assert.That(entMan.GetComponent<WGBraidPlanComponent>(ko).Weaving, Is.True, "a yes did not start the weaving");
        });
        await pair.RunSeconds(11);

        await server.WaitAssertion(() =>
        {
            var query = entMan.EntityQueryEnumerator<WGPackBraidComponent>();
            Assert.That(query.MoveNext(out var uid, out var comp), Is.True, "nothing was woven");
            Entity<WGPackBraidComponent> braid = (uid, comp!);
            Assert.Multiple(() =>
            {
                Assert.That(braid.Comp.Strands, Has.Count.EqualTo(2));
                Assert.That(entMan.GetComponent<MetaDataComponent>(braid).EntityName, Does.Contain("Aviator Pack"));
                Assert.That(entMan.GetComponent<StackComponent>(cloth).Count, Is.EqualTo(pieces - 1), "the cloth was not used");
                Assert.That(entMan.EntityExists(feather), Is.False, "the feather is still there");
            });

            Assert.That(braids.TryOfferPlace(braid, ko, nomi), Is.False, "offered to someone with feathers");
            Assert.That(braids.TryOfferPlace(braid, ko, human), Is.True);
            Assert.That(braid.Comp.Strands, Has.Count.EqualTo(2), "woven in without a yes");
            Assert.That(ask.TryAccept(human, "WGPackBraidPlace"), Is.True);
            Assert.That(braid.Comp.Strands, Has.Count.EqualTo(3));
            Assert.That(braids.TryOfferPlace(braid, ko, human), Is.False, "woven in twice");

            var evidence = entMan.GetComponent<ForensicsComponent>(braid).DNAs;
            foreach (var member in new[] { ko, nomi, human })
            {
                Assert.That(evidence, Does.Contain(entMan.GetComponent<DnaComponent>(member).DNA), "someone's DNA is missing");
            }
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Preen(EntityUid owner)
        {
            var spawned = entMan.SpawnAttachedTo("AvaliFeather", map.GridCoords);
            entMan.System<ForensicsSystem>().TransferDna(spawned, owner, false);
            var ev = new WGFeatherPreenedEvent(spawned, owner);
            entMan.EventBus.RaiseLocalEvent(owner, ref ev);
            return spawned;
        }
    }

    [Test]
    public async Task WithoutAYesNothingIsWoven()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid weaver = default;
        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            weaver = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var cloth = entMan.SpawnAttachedTo("MaterialCloth", map.GridCoords);
            EntityUid feather = default;
            for (var i = 0; i < 2; i++)
            {
                var owner = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
                feather = entMan.SpawnAttachedTo("AvaliFeather", map.GridCoords);
                var ev = new WGFeatherPreenedEvent(feather, owner);
                entMan.EventBus.RaiseLocalEvent(owner, ref ev);
            }

            Assert.That(entMan.System<WGPackBraidSystem>().TryPlan(feather, weaver, cloth), Is.True);
        });
        await pair.RunSeconds(21);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGBraidPlanComponent>(weaver), Is.False, "still waiting after the time to answer");
            Assert.That(entMan.EntityQueryEnumerator<WGPackBraidComponent>().MoveNext(out _, out _), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
