#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceResomi.Canary;
using Content.Server.Speech.Components;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceResomi;

/// <summary>A Resomi names what is really in the air it breathes, once for each place, and not through a sealed helmet.</summary>
[TestFixture]
[TestOf(typeof(WGCanarySystem))]
public sealed class CanaryTest
{
    /// <summary>Moles in a tile of ordinary air with this much of one gas added.</summary>
    [TestCase(Gas.Nitrogen, 5f, new Gas[0])]
    [TestCase(Gas.Plasma, 0.5f, new[] { Gas.Plasma })]
    [TestCase(Gas.Plasma, 0.01f, new Gas[0])]
    [TestCase(Gas.Tritium, 0.5f, new[] { Gas.Tritium })]
    [TestCase(Gas.CarbonDioxide, 0.3f, new Gas[0])]
    [TestCase(Gas.CarbonDioxide, 3f, new[] { Gas.CarbonDioxide })]
    [TestCase(Gas.NitrousOxide, 5f, new Gas[0])]
    [TestCase(Gas.Oxygen, -10f, new[] { Gas.Oxygen })]
    public async Task NamesWhatIsThere(Gas gas, float moles, Gas[] expected)
    {
        await using var pair = await PoolManager.GetServerClient();

        await pair.Server.WaitAssertion(() =>
            Assert.That(WGCanarySystem.Taste(new WGCanaryComponent(), Breath(gas, moles)), Is.EquivalentTo(expected)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnceForEachPlaceAndNotThroughAHelmet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ResomiTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var bird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            var canary = entMan.GetComponent<WGCanaryComponent>(bird);

            Breathe(entMan, bird, Breath(Gas.Nitrogen, 0f));
            Assert.That(canary.Warnings, Is.Empty, "warned of ordinary air");

            Breathe(entMan, bird, Breath(Gas.Plasma, 1f));
            Assert.That(canary.Warnings.Select(warning => warning.Gas), Is.EqualTo(new List<Gas> { Gas.Plasma }));
            Assert.That(entMan.HasComponent<StutteringAccentComponent>(bird), Is.True, "bad air costs it nothing");

            Breathe(entMan, bird, Breath(Gas.Plasma, 1f));
            Assert.That(canary.Warnings, Has.Count.EqualTo(1), "warned twice in one place");
            Breathe(entMan, bird, Breath(Gas.Tritium, 1f));
            Assert.That(canary.Warnings, Has.Count.EqualTo(2), "one gas hid another");

            entMan.System<SharedTransformSystem>().SetCoordinates(bird, new EntityCoordinates(map.MapUid, 40.5f, 40.5f));
            Breathe(entMan, bird, Breath(Gas.Plasma, 1f));
            Assert.That(canary.Warnings, Has.Count.EqualTo(3), "said nothing in a new place");

            var sealedBird = ResomiTestKit.PlaceBody(entMan, map, ResomiTestKit.Resomi, 1, 2);
            var helmet = ResomiTestKit.Place(entMan, map, "ClothingHeadHelmetHardsuitBasic", 1, 2);
            Assert.That(server.System<InventorySystem>().TryEquip(sealedBird, helmet, "head", silent: true, force: true), Is.True);
            Breathe(entMan, sealedBird, Breath(Gas.Plasma, 1f));
            Assert.That(entMan.GetComponent<WGCanaryComponent>(sealedBird).Warnings, Is.Empty, "tasted air through a sealed helmet");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>One breath of a tile of ordinary air with some of one gas added or taken out.</summary>
    private static GasMixture Breath(Gas gas, float moles)
    {
        var tile = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        tile.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        tile.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        tile.AdjustMoles(gas, moles);
        return tile.RemoveVolume(Atmospherics.BreathVolume);
    }

    private static void Breathe(IEntityManager entMan, EntityUid bird, GasMixture air)
    {
        var ev = new WGBreathDrawnEvent(air);
        entMan.EventBus.RaiseLocalEvent(bird, ref ev);
    }
}
