#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSkrell.Circle;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Chat.Systems;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.RaceSkrell.Circle;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Speech.Muting;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ClientChatManager = Content.Client.Chat.Managers.IChatManager;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell joins minds that agree, only they hear each other, and it ends with the Skrell.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellCircleSystem))]
public sealed class QuietCircleTest
{
    private const string Ask = "WGQuietCircleAsk";
    private const string Words = "The third pump is leaking";

    [Test]
    public async Task OnlyThoseWhoJoinedHearIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var circles = entMan.System<WGSkrellCircleSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var chat = entMan.System<ChatSystem>();
        var history = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var friend = await server.AddDummySession("friend");
        var stranger = await server.AddDummySession("stranger");

        EntityUid skrell = default, human = default, bystander = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            bystander = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 1, 2);
            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, skrell);
            server.PlayerMan.SetAttachedEntity(friend, human);
            server.PlayerMan.SetAttachedEntity(stranger, bystander);
            SkrellTestKit.SetWater(entMan, skrell, 600f);

            var circle = entMan.GetComponent<WGSkrellCircleComponent>(skrell);
            Assert.That(circles.TryInvite((skrell, circle), human), Is.True);
            Assert.That(circle.Members, Is.Empty, "they were joined before they agreed");
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(600f), "asking cost water");
            Assert.That(ask.TryAccept(human, Ask), Is.True);
            Assert.That(circle.Members, Is.EquivalentTo(new[] { human }));
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(570f).Within(0.1f));

            Assert.That(circles.GetListeners(human), Is.EquivalentTo(new[] { pair.Player, friend }), "the wrong people hear it");
            Assert.That(circles.GetListeners(bystander), Is.Empty);
        });
        await pair.RunTicksSync(10);

        await server.WaitPost(() => chat.TrySendInGameICMessage(human, $"+q {Words}", InGameICChatType.CollectiveMind, ChatTransmitRange.Normal));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var heard = history.History.Where(line => line.Msg.Message.Contains(Words)).ToArray();
            Assert.That(heard, Has.Length.EqualTo(1), "the Skrell heard it more or less than once");
            Assert.That(heard[0].Msg.Channel, Is.EqualTo(ChatChannel.CollectiveMind));
        });

        // A shorthand stays a word here and makes nobody laugh aloud.
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<ClientChatManager>().SendMessage("+q Get him lol", ChatSelectChannel.CollectiveMind));
        await pair.RunTicksSync(20);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(history.History.Any(line => line.Msg.Channel == ChatChannel.CollectiveMind && line.Msg.Message.Contains("Get him lol")), Is.True);
            Assert.That(history.History.Any(line => line.Msg.Channel == ChatChannel.Emotes && line.Msg.Message.Contains("laugh")), Is.False, "someone laughed aloud");
        });

        await server.WaitAssertion(() =>
        {
            // A mute holds for the mind as well, and distance is measured from the Skrell on its own ground.
            entMan.AddComponent<MutedComponent>(human);
            Assert.That(circles.CanSpeak(human), Is.False);
            entMan.RemoveComponent<MutedComponent>(human);
            Assert.That(circles.CanSpeak(human), Is.True);

            entMan.System<SharedTransformSystem>().SetCoordinates(human, new EntityCoordinates(map.MapUid, 50f, 50f));
            Assert.That(circles.GetListeners(human), Is.Empty, "it reaches someone who left the ship");
            Assert.That(circles.GetListeners(skrell), Is.EquivalentTo(new[] { pair.Player }));

            server.PlayerMan.SetAttachedEntity(friend, null);
            entMan.DeleteEntity(human);
            Assert.That(entMan.GetComponent<WGSkrellCircleComponent>(skrell).Members, Is.Empty);
            Assert.That(entMan.HasComponent<CollectiveMindComponent>(skrell), Is.False, "the channel stays after the circle");
            server.PlayerMan.SetAttachedEntity(stranger, null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The chat box takes +q from the moment a circle forms around a body already in play, and stops when it ends.</summary>
    [Test]
    public async Task TheChatBoxSpeaksIntoACircleJoinedInPlay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var circles = entMan.System<WGSkrellCircleSystem>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var chat = ui.GetUIController<ChatUIController>();
        var friend = await server.AddDummySession("friend");

        EntityUid skrell = default, human = default;
        await server.WaitPost(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            server.PlayerMan.SetAttachedEntity(pair.Player, skrell);
            server.PlayerMan.SetAttachedEntity(friend, human);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
        });
        await pair.RunTicksSync(10);
        Assert.That(chat.CanSendChannels.HasFlag(ChatSelectChannel.CollectiveMind), Is.False, "the channel is there before the circle");

        await server.WaitAssertion(() =>
        {
            Assert.That(circles.TryInvite((skrell, entMan.GetComponent<WGSkrellCircleComponent>(skrell)), human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, Ask), Is.True);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var box = new ChatBox { SetSize = new Vector2(400, 300) };
            ui.WindowRoot.AddChild(box);
            try
            {
                box.ChatInput.Input.SetText($"+q {Words}");
                chat.SendMessage(box, ChatSelectChannel.Local);
            }
            finally
            {
                box.Orphan();
                chat.UnregisterChat(box);
            }
        });
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var said = chat.History.Where(line => line.Msg.Message.Contains(Words)).Select(line => line.Msg.Channel).ToArray();
            Assert.That(said, Is.EqualTo(new[] { ChatChannel.CollectiveMind }), "the words didn't go to the circle, and only there");
            Assert.That(chat.SelectableChannels.HasFlag(ChatSelectChannel.CollectiveMind), Is.True, "the channel can't be picked");
        });

        await server.WaitPost(() => entMan.RemoveComponent<WGSkrellLinkedComponent>(human));
        await pair.RunTicksSync(10);
        Assert.That(entMan.HasComponent<CollectiveMindComponent>(skrell), Is.False);
        Assert.That(chat.CanSendChannels.HasFlag(ChatSelectChannel.CollectiveMind), Is.False, "the channel stays after the circle");

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(friend, null);
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CuffsCutSomeoneOutAndAKnockoutStaggersEveryone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var circles = entMan.System<WGSkrellCircleSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var first = await server.AddDummySession("first");
        var second = await server.AddDummySession("second");

        EntityUid skrell = default, one = default, two = default;
        WGSkrellCircleComponent circle = default!;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            one = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            two = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 1, 2);
            server.PlayerMan.SetAttachedEntity(pair.Player, skrell);
            server.PlayerMan.SetAttachedEntity(first, one);
            server.PlayerMan.SetAttachedEntity(second, two);
            SkrellTestKit.SetWater(entMan, skrell, 600f);

            circle = entMan.GetComponent<WGSkrellCircleComponent>(skrell);
            foreach (var member in new[] { one, two })
            {
                Assert.That(circles.TryInvite((skrell, circle), member), Is.True);
                Assert.That(ask.TryAccept(member, Ask), Is.True);
            }

            Assert.That(circle.Members, Has.Count.EqualTo(2));
            entMan.System<WolfmedConsciousnessSystem>().SetExternalPressure(one, "test", 1f);
            Assert.That(entMan.System<WGSkrellMindSystem>().GetCut(one), Is.EqualTo(WGMindCut.Out), "they are still awake");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(circle.Members, Is.EquivalentTo(new[] { two }), "someone out cold is still in the circle");
            Assert.That(entMan.HasComponent<WGSkrellStaggerComponent>(skrell), Is.True);
            Assert.That(entMan.HasComponent<WGSkrellStaggerComponent>(two), Is.True);
            SkrellTestKit.Cuff(entMan, map, skrell);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(circle.Members, Is.Empty, "the circle goes on without the Skrell");
            Assert.That(entMan.HasComponent<WGSkrellLinkedComponent>(two), Is.False);
            Assert.That(entMan.HasComponent<WGSkrellStaggerComponent>(two), Is.False, "they are slow for good");
            server.PlayerMan.SetAttachedEntity(first, null);
            server.PlayerMan.SetAttachedEntity(second, null);
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }
}
