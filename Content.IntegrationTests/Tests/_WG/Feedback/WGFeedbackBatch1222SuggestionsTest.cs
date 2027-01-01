#nullable enable
using Content.Shared.Storage;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Prototype fixes from the player suggestions triaged on 2026-12-22.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1222SuggestionsTest
{
    /// <summary>2506: every webbing and drop pouch worn on the neck holds things, as its description says.</summary>
    [Test]
    public async Task CivilianWebbingHasStorage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var found = 0;
            foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.ID.StartsWith("WGMeridianClothingAccessoryWebbing"))
                    continue;

                found++;
                Assert.That(proto.HasComp<StorageComponent>(server.EntMan.ComponentFactory), Is.True, $"{proto.ID} holds nothing.");
            }

            Assert.That(found, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>1306: the bounty hunter HUD is a security HUD, so it fits the medsec HUD recipe.</summary>
    [Test]
    public async Task BountyHunterHudCountsAsASecurityHud()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hud = server.EntMan.SpawnAttachedTo("ClothingEyesHudBountyHunter", map.GridCoords);
            Assert.That(server.EntMan.System<TagSystem>().HasTag(hud, "HudSecurity"), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
