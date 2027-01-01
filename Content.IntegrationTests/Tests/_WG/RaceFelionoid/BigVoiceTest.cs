#nullable enable
using System.Linq;
using Content.Server.Chat.Systems;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RaceFelionoid;

/// <summary>A Felionoid speaks like a big cat, can chuff, and keeps every house cat sound for those who like them.</summary>
[TestFixture]
public sealed class BigVoiceTest
{
    [Test]
    public async Task RumblesAndKeepsItsMews()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var loc = server.ResolveDependency<ILocalizationManager>();
            var cat = entMan.SpawnAttachedTo(FelionoidTestKit.Felionoid, map.GridCoords);
            var speech = entMan.GetComponent<SpeechComponent>(cat);

            var words = server.ProtoMan.Index(speech.SpeechVerb).SpeechVerbStrings.Select(id => loc.GetString(id)).ToList();
            Assert.That(words, Does.Contain("rumbles").And.Contain("growls").And.Contain("chuffs"));
            Assert.That(words, Has.None.EqualTo("mews").And.None.EqualTo("meows").And.None.EqualTo("chirps"));

            var emotes = speech.AllowedEmotes.Select(id => id.Id).ToList();
            foreach (var emote in new[] { "Mew", "Meow", "Trill", "Purr", "Growl", "Hiss", "WGChuff" })
            {
                Assert.That(emotes, Does.Contain(emote));
            }

            foreach (var set in new[] { "MaleFelionoid", "FemaleFelionoid" })
            {
                var sounds = server.ProtoMan.Index<EmoteSoundsPrototype>(set);
                foreach (var emote in new[] { "Mew", "Meow", "Trill", "WGChuff" })
                {
                    Assert.That(sounds.Sounds, Does.ContainKey(emote), $"{set} has no sound for {emote}");
                }
            }

            var vocal = entMan.GetComponent<VocalComponent>(cat);
            Assert.That(server.System<ChatSystem>().TryPlayEmoteSound(cat, vocal.EmoteSounds, "WGChuff"), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
