#nullable enable
using System.Collections.Generic;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>
/// The first aid kits' whitelist reads the same on the client as on the server, so the client neither refuses medical
/// gear the server takes nor blocks it in the storage window.
/// </summary>
[TestFixture]
public sealed class WolfmedKitWhitelistTest
{
    private static readonly string[] Kits = { "Medkit", "MedkitCombat" };

    private static readonly string[] Fits =
    {
        "MedicatedSuture", "Bloodpack", "Gauze", "Ointment", "WGWolfmedSuture", "HandheldHealthAnalyzer",
        "MedicalPatchMakeshift", "CableApcStack1",
    };

    /// <summary>Every component a kit whitelist names exists on the client.</summary>
    [Test]
    public async Task WhitelistComponentsAreSharedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var client = pair.Client;

        var names = new HashSet<string>();
        await server.WaitAssertion(() =>
        {
            foreach (var kit in Kits)
            {
                var proto = server.ProtoMan.Index<Robust.Shared.Prototypes.EntityPrototype>(kit);
                Assert.That(proto.TryComp<StorageComponent>(out var storage, server.EntMan.ComponentFactory));
                Assert.That(storage!.Whitelist?.Components, Is.Not.Null, $"{kit} has no component whitelist.");
                names.UnionWith(storage.Whitelist!.Components!);
            }
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var name in names)
                {
                    Assert.That(client.EntMan.ComponentFactory.GetComponentAvailability(name),
                        Is.EqualTo(ComponentAvailability.Available),
                        $"{name} is in a kit whitelist and is not a client component.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The client and the server agree on what goes in a kit.</summary>
    [Test]
    public async Task ClientAgreesWithServerTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        var kits = new List<EntityUid>();
        var fits = new List<EntityUid>();
        EntityUid pen = default;
        await server.WaitAssertion(() =>
        {
            var storage = server.System<SharedStorageSystem>();
            foreach (var kit in Kits)
                kits.Add(server.EntMan.SpawnAttachedTo(kit, map.GridCoords));
            foreach (var item in Fits)
                fits.Add(server.EntMan.SpawnAttachedTo(item, map.GridCoords));
            pen = server.EntMan.SpawnAttachedTo("Pen", map.GridCoords);

            Assert.Multiple(() =>
            {
                foreach (var kit in kits)
                {
                    foreach (var item in fits)
                    {
                        Assert.That(storage.CanInsert(kit, item, out var reason), Is.True,
                            $"Server: {server.EntMan.ToPrettyString(item)} does not go in {server.EntMan.ToPrettyString(kit)}: {reason}");
                    }

                    Assert.That(storage.CanInsert(kit, pen, out var penReason), Is.False);
                    Assert.That(penReason, Is.EqualTo("comp-storage-invalid-container"));
                }
            });
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var storage = client.System<SharedStorageSystem>();
            Assert.Multiple(() =>
            {
                foreach (var kit in kits)
                {
                    var clientKit = pair.ToClientUid(kit);
                    foreach (var item in fits)
                    {
                        var clientItem = pair.ToClientUid(item);
                        Assert.That(storage.CanInsert(clientKit, clientItem, out var reason), Is.True,
                            $"Client: {client.EntMan.ToPrettyString(clientItem)} does not go in {client.EntMan.ToPrettyString(clientKit)}: {reason}");
                    }

                    Assert.That(storage.CanInsert(clientKit, pair.ToClientUid(pen), out var penReason), Is.False);
                    Assert.That(penReason, Is.EqualTo("comp-storage-invalid-container"));
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
