#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.BioAugments;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.BioAugments;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Check the visible anatomy on another player's client as installed DNA changes.</summary>
[TestFixture]
public sealed class ChimeraAppearanceTest
{
    /// <summary>Only Chimera stages count, even when serum is depleted or powers are suppressed.</summary>
    [Test]
    public async Task ObservedTraits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var previous = pair.Player!.AttachedEntity;
        var bio = server.System<WGBioAugmentSystem>();
        var sprites = client.System<SpriteSystem>();
        EntityUid host = default;
        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 10, 10, gravity: true);
            var viewer = server.EntMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 4, 4));
            server.PlayerMan.SetAttachedEntity(pair.Player, viewer);
            host = server.EntMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 5, 4));
            bio.Restore(host, "Bio:DNA:WGHyperplasticMusculature=3");
        });
        await pair.RunSeconds(1);
        var body = pair.ToClientUid(host);

        void Check(int tier)
        {
            Assert.That(client.EntMan.HasComponent<WGBioStatusComponent>(body), Is.False);
            Assert.That(client.EntMan.TryGetComponent<WGChimeraAppearanceComponent>(body, out var appearance),
                Is.EqualTo(tier > 0));
            Assert.That(appearance?.Tier ?? 0, Is.EqualTo(tier));
            var sprite = client.EntMan.GetComponent<SpriteComponent>(body);
            int Layer(string key, int minimum)
            {
                Assert.That(sprites.LayerMapTryGet((body, sprite), key, out var index, false),
                    Is.EqualTo(tier >= minimum), key);
                if (tier >= minimum)
                    Assert.That(sprite[index].Visible, Is.True, key);
                return index;
            }

            Layer("wg-chimera-face", 1);
            var veins = Layer("wg-chimera-veins", 1);
            Layer("wg-chimera-left", 2);
            Layer("wg-chimera-right", 2);
            var front = Layer("wg-chimera-flesh", 3);
            var back = Layer("wg-chimera-flesh-behind", 3);
            Layer("wg-chimera-spines", 3);
            Layer("wg-chimera-spines-behind", 3);
            Layer("wg-chimera-tips", 3);
            Layer("wg-chimera-tips-behind", 3);
            Assert.That(sprites.LayerMapTryGet((body, sprite), "jumpsuit", out var suit, false));
            if (tier > 0)
                Assert.That(veins, Is.LessThan(suit));
            if (tier == 3)
                Assert.That(back, Is.LessThan(veins).And.LessThan(front));
        }

        async Task Restore(string dna, int tier)
        {
            await server.WaitPost(() => bio.Restore(host, dna));
            await pair.RunSeconds(0.5f);
            await client.WaitAssertion(() => Check(tier));
        }

        await client.WaitAssertion(() => Check(0));
        await Restore("Bio:DNA:WGHyperplasticMusculature=3,WGChimeraMantle=1", 1);
        await Restore("Bio:DNA:WGChimeraMantle=2", 1);
        await Restore("Bio:DNA:WGChimeraMantle=3", 2);
        var bodies = server.System<SharedBodySystem>();
        EntityUid arm = default;
        (EntityUid Parent, string Slot)? socket = null;
        await server.WaitAssertion(() =>
        {
            arm = bodies.GetBodyChildrenOfType(host, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            socket = bodies.GetParentPartAndSlotOrNull(arm);
            Assert.That(server.System<WolfmedBodySystem>().TryDetachPart(arm));
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            var sprite = client.EntMan.GetComponent<SpriteComponent>(body);
            Assert.That(sprites.LayerMapTryGet((body, sprite), "wg-chimera-left", out _, false), Is.False);
            Assert.That(sprites.LayerMapTryGet((body, sprite), "wg-chimera-right", out _, false));
        });
        var (parent, slot) = socket ?? throw new AssertionException("The left arm had no attachment slot before removal.");
        await server.WaitAssertion(() => Assert.That(bodies.AttachPart(parent, slot, arm)));
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() => Check(2));
        await Restore("Bio:DNA:WGChimeraMantle=3,WGChimeraMarrow=2", 2);
        await Restore("Bio:0:10:2:0:WGChimeraMantle=3,WGChimeraMarrow=3", 3);
        var colors = new HashSet<Color>();
        for (var i = 0; i < 8; i++)
        {
            await pair.RunSeconds(0.125f);
            await client.WaitAssertion(() =>
            {
                client.System<WGChimeraAppearanceSystem>().FrameUpdate(0.125f);
                var sprite = client.EntMan.GetComponent<SpriteComponent>(body);
                var front = sprites.LayerMapGet((body, sprite), "wg-chimera-flesh");
                var back = sprites.LayerMapGet((body, sprite), "wg-chimera-flesh-behind");
                Assert.That(sprite[front].Color, Is.EqualTo(sprite[back].Color));
                colors.Add(sprite[front].Color);
            });
        }
        Assert.That(colors.Count, Is.GreaterThan(1));

        foreach (var id in new[] { "WGChimeraMarrow", "WGChimeraMantle" })
        {
            await server.WaitAssertion(() =>
                Assert.That(bio.AdminEdit(host, new WGBioEdit(WGBioCommand.Remove, id, 0), false), Is.Null));
            await pair.RunSeconds(0.5f);
            await client.WaitAssertion(() => Check(id == "WGChimeraMarrow" ? 2 : 0));
        }

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, previous));
        await pair.CleanReturnAsync();
    }
}
