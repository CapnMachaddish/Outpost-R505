using Content.Server._Impstation.Speech.Components;
using Content.Server.Speech;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Speech;

/// <summary>The stilted speech accent capitalises every word and the no contractions accent spells them out.</summary>
[TestFixture]
public sealed class WGPortedAccentTest
{
    [Test]
    public async Task AccentsRewriteSpeech()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            string Say(EntityUid mob, string message)
            {
                var ev = new AccentGetEvent(mob, message);
                entMan.EventBus.RaiseLocalEvent(mob, ev);
                return ev.Message;
            }

            var stilted = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.AddComponent<StiltedSpeechComponent>(stilted);
            Assert.That(Say(stilted, "hold the door"), Is.EqualTo("Hold The Door"));

            var formal = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.AddComponent<NoContractionsAccentComponent>(formal);
            Assert.That(Say(formal, "we can't go"), Is.EqualTo("we can not go"));
        });

        await pair.CleanReturnAsync();
    }
}
