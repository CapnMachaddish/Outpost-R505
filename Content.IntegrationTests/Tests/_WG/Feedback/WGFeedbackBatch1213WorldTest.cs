#nullable enable
using System.Collections.Generic;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.Trinary.Components;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Reports from the 2026-12-13 feedback export (world, atmos and economy group).</summary>
[TestFixture]
public sealed class WGFeedbackBatch1213WorldTest
{
    private const string Client = "WGTestSiloClient1213";

    /// <summary>A material no silo takes, since it has no sheets to eject.</summary>
    private const string Refused = "WGMunitions";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Client}
  components:
  - type: Physics
    bodyType: Static
  - type: MaterialStorage
  - type: OreSiloClient
";

    /// <summary>#2093: a filter preset to a gas passes that gas to its filter side and nothing else.</summary>
    [TestCase("GasFilterOxygenOn", Gas.Oxygen, Gas.Nitrogen)]
    [TestCase("GasFilterNitrogenOnFlipped", Gas.Nitrogen, Gas.Oxygen)]
    public async Task PresetFilterFilters(string proto, Gas wanted, Gas other)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var nodes = server.System<NodeContainerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid filter = default, blank = default;

        await server.WaitPost(() =>
        {
            filter = em.SpawnAttachedTo(proto, map.GridCoords);
            blank = em.SpawnAttachedTo("GasFilterOn", map.GridCoords.Offset(new System.Numerics.Vector2(0f, 5f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<GasFilterComponent>(filter);
            Assert.That(comp.FilterGases, Is.EquivalentTo(new[] { wanted }));
            Assert.That(em.GetComponent<GasFilterComponent>(blank).FilterGases, Is.Empty, "A filter with no preset gas got one.");

            Assert.That(nodes.TryGetNodes(filter, comp.InletName, comp.FilterName, comp.OutletName,
                out PipeNode? inlet, out PipeNode? side, out PipeNode? outlet), "The filter has no pipes.");
            inlet!.Air.AdjustMoles(wanted, 10f);
            inlet.Air.AdjustMoles(other, 10f);

            comp.Enabled = true;
            var update = new AtmosDeviceUpdateEvent(1f, null, null);
            em.EventBus.RaiseLocalEvent(filter, ref update);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(side!.Air.GetMoles(wanted), Is.GreaterThan(0f), "The preset gas wasn't filtered out.");
                Assert.That(side.Air.GetMoles(other), Is.Zero);
                Assert.That(outlet!.Air.GetMoles(wanted), Is.Zero, "The preset gas went on down the line.");
                Assert.That(outlet.Air.GetMoles(other), Is.GreaterThan(0f));
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Found through #2084: linking to a silo moves the stock it takes and leaves the rest where it was.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task LinkingToASiloLosesNoStock(bool window)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var storage = server.System<SharedMaterialStorageSystem>();
        var silos = server.System<SharedOreSiloSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var silo = em.SpawnAttachedTo("MachineMaterialSilo", map.GridCoords);
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(silo, false);
            em.GetComponent<ApcPowerReceiverComponent>(silo).Powered = true;
            var client = em.SpawnAttachedTo(Client, map.GridCoords);

            Assert.That(storage.TryChangeMaterialAmount(silo, "Steel", 100));
            Assert.That(storage.IsMaterialWhitelisted(silo, Refused), Is.False, "The silo takes the material, so the test proves nothing.");
            foreach (var (material, amount) in new Dictionary<string, int> { ["Steel"] = 500, [Refused] = 300 })
            {
                Assert.That(storage.TryChangeMaterialAmount(client, material, amount));
            }

            if (window)
                em.EventBus.RaiseLocalEvent(silo, new ToggleOreSiloClientMessage(em.GetNetEntity(client)));
            else
                Assert.That(silos.TryLinkClient(silo, client));

            Assert.That(em.GetComponent<OreSiloClientComponent>(client).Silo, Is.EqualTo(silo), "The client didn't link.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(storage.GetMaterialAmount(silo, "Steel"), Is.EqualTo(600), "The silo should hold the client's steel and its own.");
                Assert.That(storage.GetMaterialAmount(client, "Steel", localOnly: true), Is.Zero);
                Assert.That(storage.GetMaterialAmount(silo, Refused), Is.Zero);
                Assert.That(storage.GetMaterialAmount(client, Refused, localOnly: true), Is.EqualTo(300),
                    "The stock the silo refused was lost.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
