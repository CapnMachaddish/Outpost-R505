using System.Collections.Generic;
using System.Linq;
using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>Wings picked with Mismatched Parts are drawn on every playable species (report 2956).</summary>
[TestFixture]
public sealed class MismatchedWingsTest
{
    private static readonly string[] Wings = { "WingsRobotic", "WingsRoboticMerciful" };

    private static List<SpeciesPrototype> Playable(IPrototypeManager proto)
    {
        return proto.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart).OrderBy(s => s.ID).ToList();
    }

    private static HumanoidCharacterProfile Profile(string species, string wings, MarkingManager markings)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);
        var worn = new List<Marking>(profile.Appearance.Markings) { markings.Markings[wings].AsMarking() };
        return profile
            .WithCharacterAppearance(profile.Appearance.WithMarkings(worn))
            .WithMismatchedParts(true);
    }

    /// <summary>The wings are visible, over the head top and under headgear.</summary>
    private static void AssertWings(IEntityManager entMan, EntityUid uid, string species, string wings, MarkingManager markings)
    {
        var sprites = entMan.System<SpriteSystem>();
        var sprite = new Entity<SpriteComponent>(uid, entMan.GetComponent<SpriteComponent>(uid));
        foreach (var rsi in markings.Markings[wings].Sprites.OfType<Robust.Shared.Utility.SpriteSpecifier.Rsi>())
        {
            var where = $"{species}, {wings}, {rsi.RsiState}";
            var found = sprites.LayerMapTryGet(sprite.AsNullable(), $"{wings}-{rsi.RsiState}", out var index, false);
            Assert.That(found && sprite.Comp[index].Visible, Is.True, $"{where}: not drawn.");
            if (!found)
                continue;

            Assert.That(sprites.LayerMapTryGet(sprite.AsNullable(), HumanoidVisualLayers.HeadTop, out var headTop, false), Is.True, $"{where}: no head top.");
            Assert.That(index, Is.GreaterThan(headTop), $"{where}: under the head top.");
            Assert.That(sprites.LayerMapTryGet(sprite.AsNullable(), "head", out var headgear, false), Is.True, $"{where}: no headgear layer.");
            Assert.That(index, Is.LessThan(headgear), $"{where}: over headgear.");
        }
    }

    [Test]
    public async Task DollsDrawWingsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var markings = client.ResolveDependency<MarkingManager>();

        await client.WaitAssertion(() =>
        {
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            Assert.Multiple(() =>
            {
                foreach (var species in Playable(client.ProtoMan))
                {
                    // One doll through both, as the creator reloads its doll on each pick.
                    var doll = entMan.Spawn(species.DollPrototype, MapCoordinates.Nullspace);
                    foreach (var wings in Wings)
                    {
                        humanoids.LoadProfile(doll, Profile(species.ID, wings, markings));
                        AssertWings(entMan, doll, $"{species.ID} doll", wings, markings);
                    }

                    entMan.DeleteEntity(doll);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BodiesDrawWingsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var markings = server.ResolveDependency<MarkingManager>();
        var map = await pair.CreateTestMap();
        var bodies = new List<(string Species, EntityUid Uid)>();

        await server.WaitPost(() =>
        {
            foreach (var species in Playable(server.ProtoMan))
            {
                var body = entMan.SpawnAttachedTo(species.Prototype, map.GridCoords);
                entMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, Profile(species.ID, Wings[0], markings));
                bodies.Add((species.ID, body));
            }

            server.PlayerMan.SetAttachedEntity(pair.Player!, bodies[0].Uid);
        });
        await pair.RunTicksSync(30);

        await client.WaitAssertion(() =>
        {
            var clientMarkings = client.ResolveDependency<MarkingManager>();
            Assert.Multiple(() =>
            {
                foreach (var (species, uid) in bodies)
                    AssertWings(client.EntMan, client.EntMan.GetEntity(entMan.GetNetEntity(uid)), $"{species} body", Wings[0], clientMarkings);
            });
        });

        await pair.CleanReturnAsync();
    }
}

