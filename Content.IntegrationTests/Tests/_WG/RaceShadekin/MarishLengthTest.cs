#nullable enable
using System;
using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>Marish takes about as much room in the chat of somebody who doesn't speak it as the words that were said.</summary>
[TestFixture]
public sealed class MarishLengthTest
{
    private static readonly ProtoId<LanguagePrototype> Marish = "Marish";

    private const string Speech =
        "The dark side of this ship is quiet tonight, and I would like to keep it that way. Has anybody seen my lamp? " +
        "Somebody left the cargo bay open again, so please check your pockets before we undock from the station.";

    [Test]
    public async Task UnknownMarishStaysShort()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var marish = server.ProtoMan.Index(Marish);
            var languages = server.EntMan.System<LanguageSystem>();
            var longest = ((ReplacementObfuscation) marish.Obfuscation).Replacement.Max(sound => sound.Length);

            // Which sounds a word gets changes with the round, so "Hi" is held to the longest it could be.
            Assert.That(languages.ObfuscateSpeech("Hi", marish), Has.Length.InRange(1, longest * 2));
            Assert.That(((SyllableObfuscation) marish.Obfuscation).MaxSyllables, Is.LessThanOrEqualTo(2));

            var heard = languages.ObfuscateSpeech(Speech, marish);
            Assert.That(heard.Split(' '), Has.Length.EqualTo(Speech.Split(' ').Length), "every word still gets one of its own");
            Assert.That(heard, Has.Length.LessThan(Speech.Length * 2.5), heard);
        });

        await pair.CleanReturnAsync();
    }
}
