#nullable enable
using Content.Client.Lobby;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>
/// What a custom body draws over clothing is over the suit, the neck slots and the species' tail whatever the species,
/// though some put the restraints under their clothing, and under the restraints where a human has them.
/// </summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigFrontLayerTest
{
    private static readonly string[] Covered = { "outerClothing", "neck", "head" };

    [Test]
    [TestCase("Human")]
    [TestCase("Feroxi")]
    [TestCase("Vulpkanin")]
    public async Task FrontIsOverClothing(string species)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var bodies = client.System<ClientBodyRigSystem>();
        var sprites = client.System<SpriteSystem>();
        var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);

        EntityUid doll = default;
        string key = default!;
        await client.WaitPost(() =>
        {
            doll = lobby.LoadProfileEntity(profile, null, false);
            key = bodies.RegisterLocal(bodies.Template(species, profile.Sex)!);
            var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(doll);
            humanoid.BodyRig = key;
            humanoid.BodyRigPresent = ulong.MaxValue;
            bodies.Refresh(doll);
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var sprite = new Entity<SpriteComponent?>(doll, entMan.GetComponent<SpriteComponent>(doll));
            Assert.That(sprites.LayerMapTryGet(sprite, ClientBodyRigSystem.FrontKey, out var front, false), Is.True, "The doll wears the body.");
            Assert.Multiple(() =>
            {
                foreach (var covered in Covered)
                {
                    if (sprites.LayerMapTryGet(sprite, covered, out var index, false))
                        Assert.That(front, Is.GreaterThan(index), $"{species}: {covered} is drawn over the front.");
                }

                if (sprites.LayerMapTryGet(sprite, HumanoidVisualLayers.Tail, out var tail, false))
                    Assert.That(front, Is.GreaterThan(tail), $"{species}: its own tail layer is over the front.");

                // Where the restraints are over the clothing, the front stays under them.
                if (sprites.LayerMapTryGet(sprite, HumanoidVisualLayers.Handcuffs, out var cuffs, false)
                    && sprites.LayerMapTryGet(sprite, "neck", out var neck, false) && cuffs > neck)
                {
                    Assert.That(front, Is.LessThan(cuffs), $"{species}: the restraints are under the front.");
                }
            });
        });

        await client.WaitPost(() =>
        {
            entMan.DeleteEntity(doll);
            bodies.ForgetLocal(key);
        });
        await pair.CleanReturnAsync();
    }
}
