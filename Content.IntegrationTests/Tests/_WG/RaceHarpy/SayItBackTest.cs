#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._WG.RaceHarpy.SayItBack;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.CCVar;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A Harpy says back what it heard under its own name only, and keeps no whisper, no long line and nothing said behind a wall.</summary>
[TestFixture]
[TestOf(typeof(WGSayItBackSystem))]
public sealed class SayItBackTest
{
    private const string Speaker = "Secretive Sam";
    private const string Singer = "Robin Redbreast";

    private static readonly ProtoId<LanguagePrototype> Common = "TauCetiBasic";
    private static readonly ProtoId<LanguagePrototype> Strange = "Draconic";

    [Test]
    public async Task RepeatsUnderItsOwnName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var system = entMan.System<WGSayItBackSystem>();

        EntityUid harpy = default, other = default, human = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(SpeechCVars.VacuumWhisper, false);
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.IndoorTile);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, "MobHarpy", 1, 1);
            other = HarpyTestKit.PlaceBody(entMan, grid, "MobHarpy", 1, 3);
            human = HarpyTestKit.PlaceBody(entMan, grid, "MobHuman", 3, 1);
            var names = entMan.System<MetaDataSystem>();
            names.SetEntityName(harpy, Singer);
            names.SetEntityName(human, Speaker);
            server.PlayerMan.SetAttachedEntity(pair.Player!, HarpyTestKit.PlaceBody(entMan, grid, "MobHuman", 3, 3));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TrySayBack(Harpy(harpy)), Is.False, "it repeated something nobody said");
            Say(entMan, human, "The vault is empty.", InGameICChatType.Speak, server.ProtoMan.Index(Common));
        });
        await pair.RunTicksSync(10);

        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var before = chat.History.Count;
        await server.WaitAssertion(() =>
        {
            var words = Harpy(harpy).Comp.Heard?.Words;
            Assert.That(words, Is.Not.Null, "it kept nothing");
            Assert.That(system.TrySayBack(Harpy(harpy)), Is.True);
            Assert.That(Harpy(harpy).Comp.Heard, Is.Null, "one line can be repeated for ever");
            Assert.That(system.TrySayBack(Harpy(harpy)), Is.False);

            // The other one still has what the human said: a repeated line is no speech, so nothing hears it as such.
            Assert.That(Harpy(other).Comp.Heard?.Speaker, Does.Contain(Speaker));
            Say(entMan, human, "Say that again.", InGameICChatType.Speak, server.ProtoMan.Index(Common));
            Assert.That(system.TrySayBack(Harpy(harpy)), Is.False, "there is no wait between two lines");
        });
        await pair.RunTicksSync(10);

        List<ChatMessage> heard = chat.History.Skip(before).Select(line => line.Msg)
            .Where(msg => msg.Channel == ChatChannel.Local && msg.WrappedMessage.Contains(Singer)).ToList();
        Assert.That(heard, Has.Count.EqualTo(1), "nobody heard it under the Harpy's name");
        Assert.That(heard[0].Message, Does.Contain("The vault is empty"));
        Assert.That(heard[0].WrappedMessage, Does.Not.Contain(Speaker), "it gave away who said it");
        Assert.That(Header(heard[0]), Does.Contain("repeats"), "it passes for the Harpy's own words");

        // In a voice that copies the first speaker the name is theirs, but the line still says that it is repeated.
        before = chat.History.Count;
        await server.WaitAssertion(() =>
        {
            entMan.AddComponent(other, new VoiceOverrideComponent { NameOverride = Speaker });
            Assert.That(system.TrySayBack(Harpy(other)), Is.True);
        });
        await pair.RunTicksSync(10);

        var masked = chat.History.Skip(before).Select(line => line.Msg).Single(msg => msg.Channel == ChatChannel.Local);
        Assert.That(Header(masked), Does.Contain(Speaker).And.Contain("repeats"), "a copied voice puts words in someone's mouth");

        await pair.CleanReturnAsync();

        Entity<WGSayItBackComponent> Harpy(EntityUid uid) => (uid, entMan.GetComponent<WGSayItBackComponent>(uid));

        // What a speech bubble shows over the words, and chat before them.
        static string Header(ChatMessage message) => SharedChatSystem.GetStringInsideTag(message, "BubbleHeader");
    }

    [Test]
    public async Task KeepsOnlyWhatWasSaidAloudNearIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var system = entMan.System<WGSayItBackSystem>();

        EntityUid harpy = default, human = default, wall = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(SpeechCVars.VacuumWhisper, false);
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.IndoorTile);
            harpy = HarpyTestKit.PlaceBody(entMan, grid, "MobHarpy", 1, 1);
            human = HarpyTestKit.PlaceBody(entMan, grid, "MobHuman", 3, 1);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGSayItBackComponent>(harpy);
            var common = server.ProtoMan.Index(Common);

            Say(entMan, human, "Nobody may know.", InGameICChatType.Whisper, common);
            Assert.That(comp.Heard, Is.Null, "it kept a whisper");
            Say(entMan, human, "Nobody may know.", InGameICChatType.Speak, server.ProtoMan.Index(Strange));
            Assert.That(comp.Heard, Is.Null, "it kept a language it doesn't understand");

            wall = HarpyTestKit.Place(entMan, grid, "WallSolid", 2, 1);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Say(entMan, human, "Nobody may know.", InGameICChatType.Speak, server.ProtoMan.Index(Common));
            Assert.That(entMan.GetComponent<WGSayItBackComponent>(harpy).Heard, Is.Null, "it heard through a wall");
            entMan.DeleteEntity(wall);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGSayItBackComponent>(harpy);
            var common = server.ProtoMan.Index(Common);

            Say(entMan, harpy, "La la la.", InGameICChatType.Speak, common);
            Assert.That(comp.Heard, Is.Null, "it listens to itself");

            Say(entMan, human, new string('a', 90), InGameICChatType.Speak, common);
            Assert.That(comp.Heard, Is.Not.Null);
            Assert.That(comp.Heard!.Words, Is.Null, "it kept a speech");
            Assert.That(system.TrySayBack((harpy, comp)), Is.False);

            Say(entMan, human, "Everybody may know.", InGameICChatType.Speak, common);
            Assert.That(comp.Heard?.Words, Is.Not.Null);
        });

        await pair.CleanReturnAsync();
    }

    private static void Say(IEntityManager entMan, EntityUid speaker, string words, InGameICChatType type, LanguagePrototype language)
    {
        entMan.System<ChatSystem>().TrySendInGameICMessage(speaker, words, type, ChatTransmitRange.Normal, languageOverride: language);
    }
}