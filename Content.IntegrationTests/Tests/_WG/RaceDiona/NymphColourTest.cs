#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server.Body.Systems;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A nymph is drawn in the colour of the Diona it comes from, whichever way it left the body.</summary>
[TestFixture]
[TestOf(typeof(WGNymphColourComponent))]
public sealed class NymphColourTest
{
    private static readonly Color Bark = Color.FromHex("#4a7fd0");

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaColour
  components:
  - type: WGNymphThrower
    pluckTime: 0.2
    trickWait: 0
";

    /// <summary>One that is sent out, with a wild one beside it that stays as it was.</summary>
    [Test]
    public async Task SentOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var diona = await Spawn(pair);
        EntityUid nymph = default;
        EntityUid wild = default;
        await pair.Server.WaitPost(() =>
        {
            nymph = entMan.System<WGSentNymphSystem>().LetOut((diona, entMan.GetComponent<WGNymphSenderComponent>(diona)), WGNymphPart.Stomach);
            wild = entMan.SpawnAttachedTo("MobDionaNymph", entMan.GetComponent<TransformComponent>(diona).Coordinates);
        });
        await pair.RunTicksSync(10);
        await AssertDrawn(pair, nymph, Tint());
        await AssertDrawn(pair, wild, Color.White);
        await pair.CleanReturnAsync();
    }

    /// <summary>The three that are left when the body comes apart.</summary>
    [Test]
    public async Task ComesApart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var diona = await Spawn(pair);
        await pair.Server.WaitPost(() => entMan.System<BodySystem>().GibBody(diona, gibOrgans: true));
        await pair.RunTicksSync(10);

        var nymphs = new List<EntityUid>();
        await pair.Server.WaitPost(() =>
        {
            var query = entMan.EntityQueryEnumerator<WGGestaltNymphComponent>();
            while (query.MoveNext(out var uid, out var nymph))
            {
                if (nymph.Body == diona)
                    nymphs.Add(uid);
            }
        });
        Assert.That(nymphs, Has.Count.EqualTo(3));
        foreach (var nymph in nymphs)
        {
            await AssertDrawn(pair, nymph, Tint());
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>One in a hand, both as the item and as the picture on its holder.</summary>
    [Test]
    public async Task HeldInHand()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entMan = pair.Server.EntMan;
        var diona = await Spawn(pair);
        await pair.Server.WaitAssertion(() =>
            Assert.That(entMan.System<WGThrownNymphSystem>().TryPluck((diona, entMan.GetComponent<WGNymphThrowerComponent>(diona)), WGNymphPart.Stomach), Is.True));
        await pair.RunSeconds(1);

        EntityUid held = default;
        await pair.Server.WaitPost(() =>
            held = entMan.System<HandsSystem>().EnumerateHeld(diona).Single(item => entMan.HasComponent<WGHeldNymphComponent>(item)));
        await AssertDrawn(pair, held, Tint());

        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var sprite = client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(diona));
            var pictures = sprite.AllLayers.Where(layer => layer.ActualRsi?.Path.ToString().EndsWith("nymph.rsi") == true).ToList();
            Assert.That(pictures, Is.Not.Empty, "nothing is drawn in its hand");
            foreach (var picture in pictures)
            {
                AssertSame(picture.Color, Tint());
            }
        });
        await pair.CleanReturnAsync();
    }

    private static async Task<EntityUid> Spawn(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid diona = default;
        await server.WaitPost(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            DionaTestKit.AddGravity(entMan, map.Grid);
            diona = entMan.SpawnAttachedTo("WGTestDionaColour", DionaTestKit.At(map.Grid, 0, 0));
            DionaTestKit.Protect(entMan, diona);
            entMan.System<SharedHumanoidAppearanceSystem>().SetSkinColor(diona, Bark, verify: false);
        });
        await pair.RunTicksSync(5);
        return diona;
    }

    /// <summary>The nymph's picture is brown already, so blue bark takes more than blue.</summary>
    private static Color Tint()
    {
        var drawn = Color.FromHex("#cdb369");
        return new Color(Bark.R / drawn.R, Bark.G / drawn.G, Bark.B / drawn.B);
    }

    private static async Task AssertDrawn(TestPair pair, EntityUid nymph, Color tint)
    {
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var sprite = client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(nymph));
            AssertSame(sprite.AllLayers.First().Color, tint);
        });
    }

    private static void AssertSame(Color drawn, Color wanted)
    {
        Assert.Multiple(() =>
        {
            Assert.That(drawn.R, Is.EqualTo(wanted.R).Within(0.01f), "red");
            Assert.That(drawn.G, Is.EqualTo(wanted.G).Within(0.01f), "green");
            Assert.That(drawn.B, Is.EqualTo(wanted.B).Within(0.01f), "blue");
        });
    }
}
