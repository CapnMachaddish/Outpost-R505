#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Bench;
using Content.Server._WG.Bench;
using Content.Server.CartridgeLoader;
using Content.Shared._WG.Bench;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Bench;

/// <summary>
/// The judge's and the Overseer's PDAs come with the Bench app, so any copy of one, a reprint included, carries it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBenchSystem))]
public sealed class BenchPdaTest
{
    [Test]
    public async Task PrivateDispatchFollowsTheOfficer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid loader = default, officer = default, civilian = default;
        NetEntity net = default;
        await server.WaitPost(() =>
        {
            officer = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            civilian = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, officer);
            loader = em.SpawnAttachedTo("SecurityGuardPDA", new EntityCoordinates(officer, 0, 0));
            net = em.GetNetEntity(loader);
        });
        await pair.RunTicksSync(10);

        var state = new WGBenchUiState { Judge = true };
        state.Dispatch.Add(new WGBenchDispatch { Id = 37, Title = "Test case", Signal = new Vector2(300, -400), Taken = true });
        await server.WaitPost(() => em.EntityNetManager!.SendSystemNetworkMessage(
            new WGBenchPrivateState(17, net, em.GetNetEntity(officer), state), pair.Player!.Channel));
        await pair.RunTicksSync(4);

        static IEnumerable<string> Labels(Control parent)
        {
            if (parent is Label { Text: { } text })
                yield return text;
            foreach (var child in parent.Children)
            {
                foreach (var label in Labels(child))
                {
                    yield return label;
                }
            }
        }

        var ui = client.ResolveDependency<IUserInterfaceManager>();
        WGBenchPanel panel = default!;
        await client.WaitPost(() =>
        {
            panel = new WGBenchPanel(client.EntMan.GetEntity(net));
            ui.StateRoot.AddChild(panel);
        });
        try
        {
            await client.WaitAssertion(() =>
            {
                panel.Expect(16);
                Assert.That(Labels(panel), Has.None.Contains("Test case"));
                panel.Expect(17);
                Assert.That(Labels(panel), Has.Some.Contains("Test case"));
                Assert.That(Labels(panel), Has.Some.Contains("300, -400"));
            });
            await server.WaitPost(() => em.System<SharedTransformSystem>().SetCoordinates(loader, new EntityCoordinates(civilian, 0, 0)));
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() =>
            {
                ui.GetType().GetMethod("FrameUpdate")!.Invoke(ui, new object[] { new FrameEventArgs(0) });
                Assert.That(Labels(panel), Has.None.Contains("Test case"));
                panel.Expect(17);
                Assert.That(Labels(panel), Has.None.Contains("300, -400"));
            });
        }
        finally
        {
            await client.WaitPost(() => panel.Orphan());
        }
        await pair.CleanReturnAsync();
    }

    [TestCase("SecurityGuardPDA")]
    [TestCase("SrPDA")]
    public async Task JudgePdaHasBench(string pdaProto)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        // On a map, so map init installs the preinstalled programs.
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var pda = entMan.SpawnAttachedTo(pdaProto, map.GridCoords);
            var installed = entMan.System<CartridgeLoaderSystem>().GetInstalled(pda)
                .Select(program => entMan.GetComponent<MetaDataComponent>(program).EntityPrototype?.ID);

            Assert.That(installed, Does.Contain(WGBenchSystem.Cartridge.Id), $"{pdaProto} has no Bench app.");
            entMan.DeleteEntity(pda);
        });

        await pair.CleanReturnAsync();
    }
}
