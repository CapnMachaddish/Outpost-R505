#nullable enable
using System.Linq;
using Content.Client._WG.Hailing;
using Content.Shared.Holopad;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Hailing;

/// <summary>On a hail an AI is seen as the hologram it picked, not as the brain in its core.</summary>
[TestFixture]
[TestOf(typeof(HailScreen))]
public sealed class HailScreenHologramTest
{
    [Test]
    public async Task AiIsShownAsItsHologramTest()
    {
        // The client's entity systems only run once it is in the game.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var brain = entMan.Spawn("PositronicBrain", MapCoordinates.Nullspace);
            var screen = new HailScreen();
            var view = screen.Children.OfType<SpriteView>().Single();

            entMan.AddComponent<HolographicAvatarComponent>(brain).LayerData = new[]
            {
                new PrototypeLayerData { RsiPath = "Mobs/Silicon/output.rsi", State = "horror" },
            };
            screen.ShowFeed(entMan.GetNetEntity(brain), "Ship", "Name", string.Empty);
            var shown = view.Entity?.Owner;
            Assert.That(shown, Is.Not.Null.And.Not.EqualTo(brain), "The screen shows the brain itself.");
            Assert.That(client.System<SpriteSystem>().LayerGetRsiState((shown!.Value, entMan.GetComponent<SpriteComponent>(shown.Value)), 0).Name, Is.EqualTo("horror"));

            screen.ShowStatic(string.Empty);
            Assert.That(entMan.EntityExists(shown.Value), Is.False, "The stand-in outlived the call.");
            entMan.DeleteEntity(brain);
        });

        await pair.CleanReturnAsync();
    }
}
