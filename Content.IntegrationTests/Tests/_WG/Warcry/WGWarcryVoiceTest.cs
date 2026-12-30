#nullable enable
using Content.Server._WG.Warcry;
using Content.Shared.Humanoid;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Warcry;

/// <summary>A body with no sex, such as an IPC, cries in the voice its pronouns give it.</summary>
[TestFixture]
[TestOf(typeof(WGWarcrySystem))]
public sealed class WGWarcryVoiceTest
{
    [Test]
    public async Task UnsexedFollowsPronouns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var warcry = server.System<WGWarcrySystem>();

        await server.WaitAssertion(() =>
        {
            var crier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var humanoid = entities.GetComponent<HumanoidAppearanceComponent>(crier);

            humanoid.Sex = Sex.Unsexed;
            humanoid.Gender = Gender.Female;
            Assert.That(warcry.FemaleVoice(crier), "She/her with no sex cried in the male voice.");

            humanoid.Gender = Gender.Male;
            Assert.That(warcry.FemaleVoice(crier), Is.False);

            humanoid.Sex = Sex.Female;
            Assert.That(warcry.FemaleVoice(crier), "A female body cried in the male voice.");

            entities.DeleteEntity(crier);
        });

        await pair.CleanReturnAsync();
    }
}
