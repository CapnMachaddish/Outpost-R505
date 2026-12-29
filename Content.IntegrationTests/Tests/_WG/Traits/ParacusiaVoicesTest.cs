using System.Linq;
using Content.Client.Traits;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared.Traits;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Traits;

/// <summary>The Paracusia trait plays one of four voices now and then, and its usual sounds the rest of the time.</summary>
[TestFixture]
public sealed class ParacusiaVoicesTest
{
    private static readonly ProtoId<TraitPrototype> Paracusia = "Paracusia";

    private static readonly string[] Voices =
    {
        "/Audio/_WG/Remade/dread/voice_behind_you_1.ogg", "/Audio/_WG/Remade/dread/voice_behind_you_2.ogg",
        "/Audio/_WG/Remade/dread/voice_look_up_1.ogg", "/Audio/_WG/Remade/dread/voice_turn_around_1.ogg",
    };

    [Test]
    public async Task TraitHearsRareVoices()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        EntityUid listener = default;

        await server.WaitPost(() =>
        {
            listener = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.EntMan.AddComponents(listener, server.ProtoMan.Index(Paracusia).Components, false);
            server.PlayerMan.SetAttachedEntity(pair.Player!, listener);
        });

        for (var tick = 0; tick < 300 && !Arrived(); tick++)
            await pair.RunTicksSync(1);
        Assert.That(Arrived(), Is.True, "The listener and its Paracusia never reached the client.");

        await client.WaitAssertion(() =>
        {
            // The client plays these, so the rare set has to reach it.
            var uid = client.EntMan.GetEntity(server.EntMan.GetNetEntity(listener));
            var component = client.EntMan.GetComponent<ParacusiaComponent>(uid);
            Assert.That(component.RareChance, Is.InRange(0.01f, 0.2f), "the voices are not rare.");

            var rare = Files(client.ProtoMan, ParacusiaSystem.PickSound(component, 0f));
            var usual = Files(client.ProtoMan, ParacusiaSystem.PickSound(component, component.RareChance));
            Assert.Multiple(() =>
            {
                Assert.That(rare, Is.EquivalentTo(Voices));
                Assert.That(usual, Is.Not.Empty);
                Assert.That(usual.Intersect(Voices), Is.Empty);
            });
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(listener));
        await pair.CleanReturnAsync();
        return;

        bool Arrived()
        {
            return client.EntMan.TryGetEntity(server.EntMan.GetNetEntity(listener), out var uid)
                && client.EntMan.HasComponent<ParacusiaComponent>(uid);
        }
    }

    private static string[] Files(IPrototypeManager prototypes, SoundSpecifier sound)
    {
        var collection = ((SoundCollectionSpecifier) sound).Collection!;
        return prototypes.Index<SoundCollectionPrototype>(collection).PickFiles.Select(path => path.ToString()).ToArray();
    }
}
