#nullable enable
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Damage.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RaceVulpkanin;

/// <summary>The Sniff verb: one line without a name, spice that hides poison, harsh smells, masks and bodies.</summary>
[TestFixture]
[TestOf(typeof(WGSniffSystem))]
public sealed class VulpkaninSniffTest
{
    private const string Vulpkanin = "MobVulpkanin";
    private const string Beaker = "Beaker";

    /// <summary>What a mix smells of: sweet, wrong under it, too faint to notice, and wrong but hidden by garlic.</summary>
    [TestCase(20, 0, 0, "wg-sniff-line")]
    [TestCase(20, 5, 0, "wg-sniff-wrong-under")]
    [TestCase(40, 1, 0, "wg-sniff-line")]
    [TestCase(20, 5, 5, "wg-sniff-line")]
    public async Task MixReads(int sugar, int toxin, int garlic, string expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var beaker = server.EntMan.SpawnAttachedTo(Beaker, map.GridCoords);
            Fill(server.EntMan, beaker, ("Sugar", sugar), ("Toxin", toxin), ("Allicin", garlic));

            var line = server.System<WGSniffSystem>().Read(beaker, out var harsh);
            Assert.Multiple(() =>
            {
                Assert.That(harsh, Is.False);
                Assert.That(line, Is.EqualTo(Loc.GetString(expected, ("smell", Loc.GetString("wg-smell-sweet")))));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A sniff of fuel burns, and the nose does nothing more until it is over it.</summary>
    [Test]
    public async Task HarshSmellNumbsTheNose()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid vulp = default, beaker = default;

        await server.WaitAssertion(() =>
        {
            vulp = entMan.SpawnAttachedTo(Vulpkanin, map.GridCoords);
            beaker = entMan.SpawnAttachedTo(Beaker, map.GridCoords);
            Fill(entMan, beaker, ("WeldingFuel", 20));

            // The test map is a vacuum, and being hurt ends a sniff.
            server.System<GodmodeSystem>().EnableGodmode(vulp);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGNoseSystem>().CanSmell(vulp), Is.True);
            Assert.That(server.System<WGSniffSystem>().StartSniff((vulp, entMan.GetComponent<WGNoseComponent>(vulp)), beaker), Is.True);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGNoseSystem>().CanSmell(vulp), Is.False, "The fuel didn't take the nose away.");
            Assert.That(server.System<WGSniffSystem>().StartSniff((vulp, entMan.GetComponent<WGNoseComponent>(vulp)), beaker), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A mask over the nose stops it, and taking the mask off brings it back.</summary>
    [Test]
    public async Task MaskCoversTheNose()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            var nose = server.System<WGNoseSystem>();
            var vulp = server.EntMan.SpawnAttachedTo(Vulpkanin, map.GridCoords);
            var mask = server.EntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);

            Assert.That(nose.CanSmell(vulp), Is.True);
            Assert.That(inventory.TryEquip(vulp, mask, "mask", silent: true, force: true), Is.True);
            Assert.That(nose.CanSmell(vulp), Is.False);
            Assert.That(inventory.TryUnequip(vulp, "mask", silent: true, force: true), Is.True);
            Assert.That(nose.CanSmell(vulp), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only a dead body can be read, and a new one reads as minutes old.</summary>
    [Test]
    public async Task BodyTellsHowLongAgo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var sniff = server.System<WGSniffSystem>();
            var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.That(sniff.Read(body, out _), Is.Null);
            server.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(sniff.Read(body, out _), Is.EqualTo(Loc.GetString("wg-sniff-body-minutes")));
        });

        await pair.CleanReturnAsync();
    }

    private static void Fill(IEntityManager entMan, EntityUid beaker, params (string Reagent, int Amount)[] contents)
    {
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetDrainableSolution(beaker, out var held, out _), Is.True);
        foreach (var (reagent, amount) in contents)
        {
            if (amount > 0)
                Assert.That(solutions.TryAddSolution(held!.Value, new Solution(reagent, amount)), Is.True);
        }
    }
}
