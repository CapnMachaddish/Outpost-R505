#nullable enable
using Content.Server._Mono.CorticalBorer;
using Content.Shared._Mono.CorticalBorer;
using Content.Shared.ActionBlocker;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.CorticalBorer;

/// <summary>A cortical borer that takes control of an animal nobody played before can emote with it.</summary>
[TestFixture]
[TestOf(typeof(CorticalBorerSystem))]
public sealed class ControlledHostEmoteTest
{
    private const string BorerProto = "MobCorticalBorer";

    [TestCase("MobKobold")]
    [TestCase("MobMonkey")]
    public async Task ControlledAnimalCanEmote(string hostProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var borerSys = entMan.System<CorticalBorerSystem>();
            var mindSys = entMan.System<SharedMindSystem>();

            var host = entMan.SpawnAttachedTo(hostProto, map.GridCoords);
            var borer = entMan.SpawnAttachedTo(BorerProto, map.GridCoords);
            var borerMind = mindSys.CreateMind(null).Owner;
            mindSys.TransferTo(borerMind, borer);

            var borerComp = entMan.GetComponent<CorticalBorerComponent>(borer);
            borerSys.InfestTarget((borer, borerComp), host);
            Assert.That(borerComp.Host, Is.EqualTo(host), $"{BorerProto} couldn't infest {hostProto}.");

            borerSys.TakeControlHost((borer, borerComp), entMan.GetComponent<CorticalBorerInfestedComponent>(host));
            Assert.That(entMan.GetComponent<MindComponent>(borerMind).OwnedEntity, Is.EqualTo(host),
                $"The borer didn't take control of {hostProto}.");

            Assert.That(entMan.System<ActionBlockerSystem>().CanEmote(host), Is.True,
                $"A borer controlling {hostProto} can't emote.");

            borerSys.EndControl((borer, borerComp));
            borerSys.TryEjectBorer((borer, borerComp));
        });

        await pair.CleanReturnAsync();
    }
}
