#nullable enable
using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Speech;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>Every Skrell speaks Skrellian beside what they spoke before, and only they have the head-tail gestures.</summary>
[TestFixture]
public sealed class SkrellianTongueTest
{
    private static readonly ProtoId<LanguagePrototype> Skrellian = "WGSkrellian";

    private static readonly (string Emote, string Typed)[] Gestures =
    {
        ("WGSkrellCurl", "curls head-tails"),
        ("WGSkrellDroop", "droops head-tails"),
        ("WGSkrellLift", "lifts head-tails"),
        ("WGSkrellWrap", "wraps head-tails"),
        ("WGSkrellFlick", "flicks head-tails"),
    };

    [Test]
    public async Task SkrellAreBornToIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var languages = entMan.System<LanguageSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);

            Assert.That(languages.CanSpeak(skrell, Skrellian), Is.True);
            Assert.That(languages.CanUnderstand(skrell, Skrellian), Is.True);
            Assert.That(languages.CanSpeak(skrell, "Bubblish"), Is.True, "they lost Bubblish");
            Assert.That(languages.GetLanguage(skrell).ID, Is.EqualTo("TauCetiBasic"), "they no longer begin in the common tongue");
            Assert.That(languages.CanUnderstand(human, Skrellian), Is.False);

            var garbled = languages.ObfuscateSpeech("meet me by the airlock", server.ProtoMan.Index(Skrellian));
            Assert.That(garbled, Does.Not.Contain("airlock"));
            Assert.That(garbled.Split(' '), Has.Length.EqualTo(5));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlySkrellHaveTheGestures()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var chat = server.System<ChatSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);

            Assert.Multiple(() =>
            {
                foreach (var (emote, typed) in Gestures)
                {
                    Assert.That(entMan.GetComponent<SpeechComponent>(skrell).AllowedEmotes.Any(allowed => allowed.Id == emote), Is.True, $"{emote} isn't on the wheel");
                    Assert.That(chat.GetEligibleEmotesForTypedTrigger(skrell, typed).Select(found => found.ID), Is.EqualTo(new[] { emote }));
                    Assert.That(chat.GetEligibleEmotesForTypedTrigger(human, typed), Is.Empty, $"a human can use {emote}");
                }
            });
        });
        await pair.CleanReturnAsync();
    }
}
