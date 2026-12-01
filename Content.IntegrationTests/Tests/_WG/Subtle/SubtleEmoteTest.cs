#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Chat.Managers;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Subtle;
using Content.Shared._WG.Subtle;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Subtle;

/// <summary>
/// A subtle emote reaches the sender and the players next to it, and nobody further away; a Subtler reaches the
/// tiles around, the sender's own tile, or one named player in view.
/// </summary>
[TestFixture]
[TestOf(typeof(SubtleSystem))]
public sealed class SubtleEmoteTest
{
    private const string MobProto = "MobHuman";
    private const int MaxWaitTicks = 120;

    [Test]
    public async Task SubtleEmotesStayAdjacent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var mindSys = entMan.System<SharedMindSystem>();
        var xformSys = entMan.System<SharedTransformSystem>();
        var subtle = entMan.System<SubtleSystem>();
        var verbs = entMan.System<SharedVerbSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var clientConsole = pair.Client.ResolveDependency<IConsoleHost>();
        var clientChat = pair.Client.ResolveDependency<IChatManager>();
        var listener = EntityUid.Invalid;
        var other = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            mindSys.WipeMind(session.ContentData()?.Mind);
            listener = entMan.SpawnEntity(MobProto, map.GridCoords);
            other = entMan.SpawnEntity(MobProto, map.GridCoords.Offset(new Vector2(1f, 1f)));
            mindSys.TransferTo(mindSys.CreateMind(session.UserId).Owner, listener);
        });
        await pair.RunTicksSync(5);

        // The verb is on the player's own body only.
        var verbText = server.ResolveDependency<ILocalizationManager>().GetString("wg-subtle-verb");
        await server.WaitAssertion(() =>
        {
            Assert.That(verbs.GetLocalVerbs(listener, listener, typeof(Verb)).Any(v => v.Text == verbText), Is.True);
            Assert.That(verbs.GetLocalVerbs(other, listener, typeof(Verb)).Any(v => v.Text == verbText), Is.False);
        });

        // Diagonally adjacent.
        await server.WaitAssertion(() =>
        {
            Assert.That(subtle.InSubtleRange(other, listener), Is.True);
            Assert.That(subtle.GetRecipients(other), Is.EquivalentTo(new[] { session }));
            Assert.That(subtle.TrySendSubtle(other, "leans in close"), Is.True);
        });
        await WaitForEmote(pair, chat, "leans in close", "an adjacent player to see a subtle emote");

        // A Subtler for the tiles around reaches the same player; one for the sender's own tile doesn't, from the next
        // tile over.
        await server.WaitAssertion(() =>
        {
            Assert.That(subtle.OnSameTile(other, listener), Is.False);
            Assert.That(subtle.GetRecipients(other, sameTile: true, livingOnly: true), Is.Empty);
            Assert.That(subtle.TrySendSubtler(other, "shifts closer", WGSubtlerReach.Near), Is.True);
            Assert.That(subtle.TrySendSubtler(other, "whispers on the spot", WGSubtlerReach.SameTile), Is.True);
        });
        await WaitForEmote(pair, chat, "shifts closer", "an adjacent player to see a Subtler for the tiles around");

        // Only a living, player-controlled body in view can be named, under a name of its own.
        await server.WaitAssertion(() =>
        {
            Assert.That(subtle.CanTarget(other, listener), Is.True);
            Assert.That(subtle.CanTarget(listener, other), Is.False, "A body with no player can't be a target.");
            Assert.That(subtle.CanTarget(listener, listener), Is.False, "Nobody targets themselves.");

            var targets = subtle.GetTargets(other);
            Assert.That(targets, Has.Count.EqualTo(1));
            Assert.That(targets[0].Entity, Is.EqualTo(entMan.GetNetEntity(listener)));
            Assert.That(targets[0].Name, Is.Not.Empty);
            Assert.That(subtle.GetTargets(listener), Is.Empty);

            Assert.That(subtle.TrySendSubtler(other, "catches your eye", WGSubtlerReach.Person, listener), Is.True);
            Assert.That(subtle.TrySendSubtler(other, "names nobody", WGSubtlerReach.Person), Is.False);
        });
        await WaitForEmote(pair, chat, "catches your eye", "the named player to see a Subtler");

        // On the same tile.
        await server.WaitAssertion(() =>
        {
            xformSys.SetCoordinates(other, map.GridCoords);
            Assert.That(subtle.OnSameTile(other, listener), Is.True);
            Assert.That(subtle.GetRecipients(other, sameTile: true, livingOnly: true), Is.EquivalentTo(new[] { session }));
            Assert.That(subtle.TrySendSubtler(other, "murmurs up close", WGSubtlerReach.SameTile), Is.True);
        });
        await WaitForEmote(pair, chat, "murmurs up close", "a player on the same tile to see a Subtler for that tile");

        // Two tiles away: out of a Subtle's reach, still in view for a named Subtler.
        await server.WaitAssertion(() =>
        {
            xformSys.SetCoordinates(other, map.GridCoords.Offset(new Vector2(2f, 0f)));
            Assert.That(subtle.InSubtleRange(other, listener), Is.False);
            Assert.That(subtle.GetRecipients(other), Is.Empty);
            Assert.That(subtle.TrySendSubtle(other, "mutters from afar"), Is.True);
            Assert.That(subtle.TrySendSubtler(other, "mouths from afar", WGSubtlerReach.Near), Is.True);
            Assert.That(subtle.TrySendSubtler(other, "signals across the room", WGSubtlerReach.Person, listener), Is.True);
        });
        await WaitForEmote(pair, chat, "signals across the room", "a named player in view to see a Subtler from two tiles away");

        // Out of view, a named target fails and nothing is sent.
        await server.WaitAssertion(() =>
        {
            xformSys.SetCoordinates(other, map.GridCoords.Offset(new Vector2(SubtleSystem.ViewRange + 5f, 0f)));
            Assert.That(subtle.CanTarget(other, listener), Is.False);
            Assert.That(subtle.GetTargets(other), Is.Empty);
            Assert.That(subtle.TrySendSubtler(other, "waves from nowhere", WGSubtlerReach.Person, listener), Is.False);
            xformSys.SetCoordinates(other, map.GridCoords.Offset(new Vector2(2f, 0f)));
        });

        // A player's Subtler at a target that isn't there is refused, and the client is told so it keeps the text.
        var refusals = chat.WgRefusals;
        await pair.Client.WaitPost(() => clientConsole.ExecuteCommand("subtler 987654 reaches for nobody"));
        for (var i = 0; i < MaxWaitTicks && chat.WgRefusals == refusals; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(chat.WgRefusals, Is.GreaterThan(refusals), "The client wasn't told its Subtler was refused.");

        // The player's own Subtler comes back to them, through the command.
        await pair.Client.WaitPost(() => clientConsole.ExecuteCommand("subtler near drums their fingers"));
        await WaitForEmote(pair, chat, "drums their fingers", "the sender to see their own Subtler");

        // The player's own emote comes back to them, through the command and the chat limits.
        await pair.Client.WaitPost(() => clientConsole.ExecuteCommand("subtle taps the table"));
        await WaitForEmote(pair, chat, "taps the table", "the sender to see their own subtle emote");

        // The Subtle chat channel sends the same way.
        await pair.Client.WaitPost(() => clientChat.SendMessage("nods slowly", ChatSelectChannel.Subtle));
        await WaitForEmote(pair, chat, "nods slowly", "a subtle emote sent from the chat channel");

        Assert.That(chat.History.Any(h => h.Msg.Message.Contains("mutters from afar")),
            Is.False,
            "A subtle emote reached a player who was not adjacent.");

        foreach (var unseen in new[] { "whispers on the spot", "mouths from afar", "names nobody", "waves from nowhere", "reaches for nobody" })
        {
            Assert.That(chat.History.Any(h => h.Msg.Message.Contains(unseen)), Is.False, $"\"{unseen}\" reached a player it shouldn't have.");
        }

        await pair.CleanReturnAsync();
    }

    private static async Task WaitForEmote(TestPair pair, ChatUIController chat, string text, string what)
    {
        bool Arrived() => chat.History.Any(h => h.Msg.Channel == ChatChannel.Subtle && h.Msg.Message == text);

        for (var i = 0; i < MaxWaitTicks; i++)
        {
            if (Arrived())
                return;

            await pair.RunTicksSync(1);
        }

        Assert.That(Arrived(), Is.True, $"Timed out waiting for {what}.");
    }
}
