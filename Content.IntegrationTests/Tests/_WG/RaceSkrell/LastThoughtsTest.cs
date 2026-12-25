#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceSkrell.LastThoughts;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>What the dead said and heard is kept short, without names, and heard once.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellLastThoughtsSystem))]
public sealed class LastThoughtsTest
{
    [Test]
    public async Task OnlyWhatWasSaidNearThemIsLeft()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var chat = entMan.System<ChatSystem>();
        var life = entMan.System<WolfmedLifeSystem>();
        var reader = entMan.System<WGSkrellLastThoughtsSystem>();
        var player = await server.AddDummySession("victim");

        EntityUid skrell = default, victim = default, speaker = default;
        await server.WaitAssertion(() =>
        {
            victim = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            speaker = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 7, 1);
            server.PlayerMan.SetAttachedEntity(player, victim);

            // The server may still hold a Skrell or a line of a test before this one.
            var others = new List<EntityUid>();
            var query = entMan.AllEntityQueryEnumerator<WGSkrellThoughtReaderComponent>();
            while (query.MoveNext(out var other, out _))
            {
                others.Add(other);
            }

            foreach (var old in others)
            {
                entMan.DeleteEntity(old);
            }

            var held = reader.HeldLines;
            Say(speaker, "nobody listens yet");
            Assert.That(reader.HeldLines, Is.EqualTo(held), "lines are kept with no Skrell about");

            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            for (var i = 0; i < 6; i++)
            {
                Say(speaker, $"number {i}");
            }

            // Someone next to them talks into a headset: they hear it, and it was still said on a radio.
            var caller = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 3, 1);
            var headset = SkrellTestKit.Place(entMan, map, "ClothingHeadsetGrey", 3, 1);
            Assert.That(entMan.System<InventorySystem>().TryEquip(caller, headset, "ears", force: true), Is.True);
            var before = reader.HeldLines;
            chat.TrySendInGameICMessage(caller, ";over the radio", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(reader.HeldLines, Is.EqualTo(before), "a radio line was kept");

            chat.TrySendInGameICMessage(speaker, "a secret", InGameICChatType.Whisper, ChatTransmitRange.Normal);
            Say(victim, "help me");
            Assert.That(life.Kill(victim), Is.True);

            var lines = entMan.GetComponent<WGSkrellLastThoughtsComponent>(victim).Lines;
            Assert.That(lines, Has.Count.EqualTo(5));
            Assert.That(lines.Any(line => line.Text!.Contains("secret", StringComparison.OrdinalIgnoreCase)), Is.False, "a whisper out of earshot");
            Assert.That(lines[^1].Voice, Is.EqualTo(WGVoiceKind.Own));
            Assert.That(lines.Take(4).All(line => line.Voice != WGVoiceKind.Own), Is.True);

            Assert.That(reader.TryListen((skrell, entMan.GetComponent<WGSkrellThoughtReaderComponent>(skrell)), victim), Is.True);
        });
        await pair.RunSeconds(16f);

        await server.WaitAssertion(() =>
        {
            var thoughts = entMan.GetComponent<WGSkrellLastThoughtsComponent>(victim);
            Assert.That(thoughts.Heard, Is.True, "nothing was heard");
            Assert.That(thoughts.Lines, Is.Empty, "the lines stay after they were heard");
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(498f).Within(3f));
            server.PlayerMan.SetAttachedEntity(player, null);
        });
        await pair.CleanReturnAsync();
        return;

        void Say(EntityUid who, string words)
        {
            chat.TrySendInGameICMessage(who, words, InGameICChatType.Speak, ChatTransmitRange.Normal);
        }
    }

    [Test]
    public async Task WhatTheyHadGoingDownIsWhatTheyDieWith()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var chat = entMan.System<ChatSystem>();
        var consciousness = entMan.System<WolfmedConsciousnessSystem>();
        var player = await server.AddDummySession("victim");

        await server.WaitAssertion(() =>
        {
            var victim = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            var speaker = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 3, 1);
            SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            server.PlayerMan.SetAttachedEntity(player, victim);

            Say("before");
            consciousness.SetExternalPressure(victim, "test", 1f);
            Assert.That(entMan.System<MobStateSystem>().IsCritical(victim), Is.True);
            Say("after");
            consciousness.SetExternalPressure(victim, "test", 0f);
            Assert.That(entMan.HasComponent<WGSkrellLastThoughtsComponent>(victim), Is.False, "they came round and it stayed");

            Say("again");
            consciousness.SetExternalPressure(victim, "test", 1f);
            Say("too late");
            Assert.That(entMan.System<WolfmedLifeSystem>().Kill(victim), Is.True);
            var lines = entMan.GetComponent<WGSkrellLastThoughtsComponent>(victim).Lines.Select(line => line.Text!.ToLowerInvariant()).ToArray();
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0], Does.Contain("before"));
            Assert.That(lines[1], Does.Contain("again"));
            server.PlayerMan.SetAttachedEntity(player, null);

            void Say(string words)
            {
                chat.TrySendInGameICMessage(speaker, words, InGameICChatType.Speak, ChatTransmitRange.Normal);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WhoeverPlaysDeadKeepsTheirThoughts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid skrell = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            var reader = (skrell, entMan.GetComponent<WGSkrellThoughtReaderComponent>(skrell));
            var thoughts = entMan.System<WGSkrellLastThoughtsSystem>();
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            Assert.That(thoughts.TryListen(reader, human), Is.False, "someone on their feet was listened to");

            // Down but alive: the Skrell finds out only by listening, and pays nothing.
            entMan.System<Content.Shared.Standing.StandingStateSystem>().Down(human);
            Assert.That(thoughts.TryListen(reader, human), Is.True, "it gives away that they live");
        });
        await pair.RunSeconds(16f);

        await server.WaitAssertion(() => Assert.That(SkrellTestKit.Water(entMan, skrell), Is.GreaterThan(590f)));
        await pair.CleanReturnAsync();
    }
}
