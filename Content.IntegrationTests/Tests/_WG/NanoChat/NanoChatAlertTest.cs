#nullable enable
using Content.Client._WG.NanoChat;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client.Options.UI;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.NanoChat;
using Content.Server.CartridgeLoader;
using Content.Server.Power.Components;
using Content.Shared._WG.NanoChat;
using Content.Shared.CartridgeLoader;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.PDA;
using Content.Shared.Power.EntitySystems;
using Robust.Client.Timing;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
using ServerNanoChat = Content.Server._WG.NanoChat.NanoChatSystem;

namespace Content.IntegrationTests.Tests._WG.NanoChat;

/// <summary>A ColoTalk message sounds an alert to whoever carries the PDA, as loud as they set it, unless it is muted.</summary>
[TestFixture]
[TestOf(typeof(NanoChatAlertSystem))]
public sealed class NanoChatAlertTest
{
    /// <summary>The longest any of the waits below may take, in ticks.</summary>
    private const int MaxWaitTicks = 300;

    /// <summary>The gap the server makes one sender leave between two messages.</summary>
    private static readonly TimeSpan SendCooldown = TimeSpan.FromSeconds(1);

    [Test]
    public async Task MessageAlertsWhoCarriesThePda()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var alerts = client.System<NanoChatAlertSystem>();
        var timing = client.ResolveDependency<IClientGameTiming>();

        // Counts every alert that reaches the client, played or not.
        var delivered = 0;
        await client.WaitPost(() => client.EntMan.EntityNetManager!.ReceivedSystemMessage += CountAlert);

        EntityUid telecom = default;
        EntityUid sender = default;
        EntityUid receiver = default;
        var nextSend = TimeSpan.Zero;
        var sentAt = GameTick.Zero;
        await server.WaitAssertion(() =>
        {
            telecom = entMan.SpawnAttachedTo("TelecomServerFilledCommon", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(telecom, false);
            sender = entMan.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            receiver = entMan.SpawnAttachedTo("PassengerPDA", map.GridCoords);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, receiver), Is.True);
        });
        await SetVolume(1f);

        await WaitFor(() => entMan.GetComponent<ApcPowerReceiverComponent>(telecom).Powered, "The telecom server never powered up.");
        Assert.That(alerts.LastVolume, Is.Null);

        await SendMessage("loud");
        await WaitForAlerts(1);
        var full = alerts.LastVolume;
        Assert.That(full, Is.Not.Null, "The message sounded no alert.");

        await SetVolume(0.25f);
        await SendMessage("quiet");
        await WaitForAlerts(2);
        var quiet = alerts.LastVolume;
        Assert.That(quiet, Is.LessThan(full), "The alert ignores its volume setting.");

        await SetVolume(0f);
        await SendMessage("silent");
        await WaitForAlerts(3);
        Assert.That(alerts.LastVolume, Is.EqualTo(quiet), "An alert played at volume 0.");

        // Neither of these may send one.
        await SetVolume(1f);
        await server.WaitPost(() => entMan.System<ServerNanoChat>().SetNotificationsMuted(Card(receiver), true));
        await SendMessage("muted");
        await server.WaitPost(() =>
        {
            entMan.System<ServerNanoChat>().SetNotificationsMuted(Card(receiver), false);
            entMan.GetComponent<CartridgeLoaderComponent>(receiver).NotificationsEnabled = false;
        });
        await SendMessage("notifications off");

        // Once the client is past the tick of the last message, an alert sent with it has been handled.
        await WaitFor(() => timing.LastRealTick > sentAt, "The client never caught up with the last message.");
        Assert.That(delivered, Is.EqualTo(3), "An alert was sent while muted.");
        Assert.That(alerts.LastVolume, Is.EqualTo(quiet), "An alert played while muted.");

        await client.WaitAssertion(() =>
        {
            client.CfgMan.SetCVar(NanoChatCVars.AlertVolume, 0.25f);
            var tab = new WGAudioTab();
            Assert.That(tab.FindControl<OptionSlider>("ColoTalkAlertVolumeSlider").Slider.Value, Is.EqualTo(0.25f).Within(0.01f));
        });

        await SetVolume(NanoChatCVars.AlertVolume.DefaultValue);
        await client.WaitPost(() => client.EntMan.EntityNetManager!.ReceivedSystemMessage -= CountAlert);
        await pair.CleanReturnAsync();
        return;

        Entity<NanoChatCardComponent> Card(EntityUid pda)
        {
            var id = entMan.GetComponent<PdaComponent>(pda).ContainedId!.Value;
            return (id, entMan.GetComponent<NanoChatCardComponent>(id));
        }

        void CountAlert(object? _, object message)
        {
            if (message is NanoChatAlertEvent)
                delivered++;
        }

        async Task WaitFor(Func<bool> condition, string failure)
        {
            for (var tick = 0; tick < MaxWaitTicks && !condition(); tick++)
                await pair.RunTicksSync(1);
            Assert.That(condition(), Is.True, $"{failure} Alerts delivered: {delivered}, last volume: {alerts.LastVolume}.");
        }

        Task WaitForAlerts(int count) => WaitFor(() => delivered >= count, $"Alert {count} never reached the client.");

        async Task SetVolume(float volume)
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(NanoChatCVars.AlertVolume, volume));
        }

        async Task SendMessage(string text)
        {
            await WaitFor(() => server.Timing.CurTime >= nextSend, "The sender's cooldown never ran out.");
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.System<CartridgeLoaderSystem>().TryGetProgram<NanoChatCartridgeComponent>(sender, out var program, out _), Is.True);
                var msg = new NanoChatUiMessageEvent(NanoChatUiMessageType.SendMessage, Card(receiver).Comp.Number!.Value, text)
                {
                    LoaderUid = entMan.GetNetEntity(sender),
                    Actor = sender,
                    User = sender,
                };
                entMan.EventBus.RaiseLocalEvent<CartridgeMessageEvent>(program!.Value, msg);
                Assert.That(Card(receiver).Comp.Messages[Card(sender).Comp.Number!.Value][^1].Content, Is.EqualTo(text), "The message didn't arrive.");
                sentAt = server.Timing.CurTick;
                nextSend = server.Timing.CurTime + SendCooldown;
            });
        }
    }
}
