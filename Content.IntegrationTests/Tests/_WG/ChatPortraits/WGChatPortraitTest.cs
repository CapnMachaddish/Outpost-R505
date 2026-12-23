#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatPortraits;
using Content.Client._WG.Headshot;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Headshot;
using Content.Server._WG.Subtle;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.ChatPortraits;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Polymorph.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using HeadshotSystem = Content.Server._WG.Headshot.HeadshotSystem;

namespace Content.IntegrationTests.Tests._WG.ChatPortraits;

/// <summary>
/// A line carries the speaker's headshot only to a listener who asked for headshots and has the speaker's bare face
/// in view, players can't type one into a line, and staff can take one back.
/// </summary>
[TestFixture]
[TestOf(typeof(HeadshotSystem))]
public sealed class WGChatPortraitTest
{
    private const string Hash = "0123456789ABCDEF";
    private const int MaxWaitTicks = 60;

    [Test]
    public async Task OnlyAPlainlyVisibleSpeakerHasAHeadshot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));

        var off = await Say(pair, speaker, "Copper kettle", InGameICChatType.Speak);
        Assert.That(off.WgPortrait, Is.Null, "The option is off until a player turns it on.");

        await SetEnabled(pair, true);
        foreach (var (text, type) in new[]
                 {
                     ("Marble staircase", InGameICChatType.Speak),
                     ("Velvet curtain", InGameICChatType.Whisper),
                     ("waves a lantern", InGameICChatType.Emote),
                     ("points and says \"Granite\"", InGameICChatType.Emote),
                 })
        {
            var line = await Say(pair, speaker, text, type);
            Assert.That(line.WgPortrait, Is.EqualTo(Hash), $"A bare face up close, by {type}: {line.WrappedMessage}");
        }

        var subtle = await Line(pair, "Crimson", () => entMan.System<SubtleSystem>().TrySendSubtle(speaker, "Crimson thread"));
        Assert.That(subtle.WgPortrait, Is.EqualTo(Hash), "A bare face up close, by Subtle.");

        await server.WaitPost(() =>
        {
            var voice = entMan.AddComponent<VoiceOverrideComponent>(speaker);
            voice.NameOverride = "Somebody Else";
        });
        foreach (var (text, type) in new[]
                 {
                     ("Silver compass", InGameICChatType.Speak),
                     ("Paper lantern", InGameICChatType.Whisper),
                     ("folds a letter", InGameICChatType.Emote),
                     ("nods and says \"Basalt\"", InGameICChatType.Emote),
                 })
        {
            var line = await Say(pair, speaker, text, type);
            Assert.That(line.WgPortrait, Is.Null, $"A hidden voice must not come with the speaker's face, by {type}: {line.WrappedMessage}");
        }

        subtle = await Line(pair, "Indigo", () => entMan.System<SubtleSystem>().TrySendSubtle(speaker, "Indigo thread"));
        Assert.That(subtle.WgPortrait, Is.Null, "A hidden voice must not come with the speaker's face, by Subtle.");

        await server.WaitPost(() =>
        {
            entMan.RemoveComponent<VoiceOverrideComponent>(speaker);
            var mask = entMan.SpawnAttachedTo("ClothingMaskGas", player.Map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(speaker, mask, "mask", silent: true, force: true));
        });
        await pair.RunTicksSync(5);
        foreach (var (text, type) in new[]
                 {
                     ("Wooden bridge", InGameICChatType.Speak),
                     ("Frozen harbour", InGameICChatType.Whisper),
                     ("shrugs slowly", InGameICChatType.Emote),
                 })
        {
            var line = await Say(pair, speaker, text, type);
            Assert.That(line.WgPortrait, Is.Null, $"A masked speaker, by {type}: {line.WrappedMessage}");
        }

        await SetEnabled(pair, false);
        await pair.CleanReturnAsync();
    }

    /// <summary>The speaker has to be in view, out in the open, and under the name the headshot belongs to.</summary>
    [Test]
    public async Task ChatShowsOnlyAFaceInView()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));

        await server.WaitAssertion(() =>
        {
            var headshots = entMan.System<HeadshotSystem>();
            var transform = entMan.System<SharedTransformSystem>();
            var meta = entMan.System<MetaDataSystem>();
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            transform.SetCoordinates(speaker, player.Map.GridCoords.Offset(new Vector2(6f, 0f)));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash), "across the room and in plain view");

            transform.SetCoordinates(speaker, player.Map.GridCoords.Offset(new Vector2(20f, 0f)));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "too far away to see");

            transform.SetCoordinates(speaker, player.Map.GridCoords.Offset(new Vector2(1f, 0f)));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            // Shut in a locker right beside the listener.
            var locker = entMan.SpawnAttachedTo("LockerSteel", player.Map.GridCoords.Offset(new Vector2(1f, 0f)));
            var storage = entMan.System<SharedEntityStorageSystem>();
            Assert.That(storage.Insert(speaker, locker), Is.True);
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "shut in a locker");
            Assert.That(storage.Remove(speaker, locker), Is.True);
            entMan.DeleteEntity(locker);
            transform.SetCoordinates(speaker, player.Map.GridCoords.Offset(new Vector2(1f, 0f)));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            // Shown under another name while the face and the character's own name are as they were.
            var identity = Identity.Entity(speaker, entMan);
            var shown = entMan.GetComponent<MetaDataComponent>(identity).EntityName;
            Assert.That(identity, Is.Not.EqualTo(speaker));
            meta.SetEntityName(identity, "Somebody Else");
            Assert.That(headshots.IsFaceVisible(speaker), Is.True);
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "shown under a name that isn't their own");
            meta.SetEntityName(identity, shown);

            entMan.AddComponent<ChameleonDisguisedComponent>(speaker);
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "disguised by a chameleon projector");
            entMan.RemoveComponent<ChameleonDisguisedComponent>(speaker);
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            // The name others see changes a tick after the mask goes on, so here only the covered face can refuse.
            var inventory = entMan.System<InventorySystem>();
            var mask = entMan.SpawnAttachedTo("ClothingMaskGas", player.Map.GridCoords);
            Assert.That(inventory.TryEquip(speaker, mask, "mask", silent: true, force: true));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "a covered face");
            Assert.That(inventory.TryUnequip(speaker, "mask", silent: true, force: true));
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.EqualTo(Hash));

            meta.SetEntityName(speaker, "Scrambled Name");
            Assert.That(headshots.ShowInChat(speaker, player.Body, player.Session), Is.Null, "a new name isn't tied to the old face");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Speech carries through a wall; the speaker's face doesn't, however near.</summary>
    [Test]
    public async Task AWallHidesTheSpeaker()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));
        await SetEnabled(pair, true);

        EntityUid wall = default;
        await server.WaitPost(() =>
        {
            var grid = player.Map.Grid;
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 3; x++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), player.Map.Tile.Tile);
            }

            var transform = entMan.System<SharedTransformSystem>();
            transform.SetCoordinates(player.Body, new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
            transform.SetCoordinates(speaker, new EntityCoordinates(grid.Owner, 2.5f, 0.5f));
            wall = entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        var line = await Say(pair, speaker, "Hollow barrel", InGameICChatType.Speak);
        Assert.That(line.WgPortrait, Is.Null, "A speaker behind a wall is heard and not seen.");

        // Without the wall the same line has it, so the wall was what refused.
        await server.WaitPost(() => entMan.DeleteEntity(wall));
        await pair.RunTicksSync(5);
        line = await Say(pair, speaker, "Rusted anchor", InGameICChatType.Speak);
        Assert.That(line.WgPortrait, Is.EqualTo(Hash));

        await SetEnabled(pair, false);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHeadshotStaffRemoveLeavesTheChat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var speaker = await SpawnSpeaker(pair, player, new Vector2(1f, 0f));
        await SetEnabled(pair, true);

        var line = await Say(pair, speaker, "Amber window", InGameICChatType.Speak);
        Assert.That(line.WgPortrait, Is.EqualTo(Hash));

        await server.WaitPost(() =>
            entMan.System<HeadshotSystem>().RemoveHeadshots((speaker, entMan.GetComponent<HeadshotComponent>(speaker))));
        for (var i = 0; i < MaxWaitTicks && line.WgPortrait != null; i++)
            await pair.RunTicksSync(1);

        Assert.That(line.WgPortrait, Is.Null, "The line still has the headshot staff removed.");

        await SetEnabled(pair, false);
        await pair.CleanReturnAsync();
    }

    /// <summary>A headshot tag a player types is not a tag in the line a listener's chat draws.</summary>
    [Test]
    [TestCase(InGameICChatType.Speak)]
    [TestCase(InGameICChatType.Whisper)]
    [TestCase(InGameICChatType.Emote)]
    public async Task ATypedTagIsNoTag(InGameICChatType type)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);

        var line = await Line(pair, "marigold", () => pair.Server.System<ChatSystem>().TrySendInGameICMessage(player.Body,
            $"[{WGChatPortraitTag.TagName}=\"{Hash}\"/] marigold", type, ChatTransmitRange.Normal));
        var parsed = FormattedMessage.FromMarkupOrThrow(line.WrappedMessage);

        Assert.Multiple(() =>
        {
            Assert.That(parsed.Nodes.Any(node => node.Name == WGChatPortraitTag.TagName), Is.False,
                $"A typed headshot tag reached the listener as a tag: {line.WrappedMessage}");
            Assert.That(line.WgPortrait, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The picture's square is in the line before the picture is, and no taller than a line of text.</summary>
    [Test]
    public async Task TheHeadshotFitsALineOfText()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            var log = new OutputPanel();
            ui.StateRoot.AddChild(log);
            log.ForceRunStyleUpdate();
            try
            {
                var line = new FormattedMessage();
                WGChatPortraitTag.Add(line, Hash);
                line.AddText("hello");
                log.AddMessage(line, tagsAllowed: null);

                var portrait = log.Children.OfType<WGChatPortrait>().Single();
                portrait.Measure(new Vector2(500, 500));
                var font = log.TryGetStyleProperty<Font>("font", out var styled) ? styled : ui.ThemeDefaults.DefaultFont;
                Assert.Multiple(() =>
                {
                    Assert.That(portrait.DesiredSize.X, Is.GreaterThan(0));
                    Assert.That(portrait.DesiredPixelSize.Y, Is.GreaterThan(0).And.LessThanOrEqualTo(font.GetLineHeight(log.UIScale)));
                    Assert.That(portrait.MouseFilter, Is.EqualTo(Control.MouseFilterMode.Pass), "It has to notice the mouse and let clicks through to the log.");
                });

                // Hovered it opens the full picture, and closes it when the mouse leaves or the picture is taken away.
                var zoom = new HeadshotZoom(portrait);
                zoom.Update(1f, true, Texture.White);
                Assert.That(zoom.IsOpen, Is.True);
                zoom.Update(1f, false, Texture.White);
                Assert.That(zoom.IsOpen, Is.False, "The mouse left and the picture stayed.");
                zoom.Update(1f, true, Texture.White);
                zoom.Update(1f, true, null);
                Assert.That(zoom.IsOpen, Is.False, "A picture that was removed stayed open.");

                // It never covers the line it opens from, wherever the chat is.
                var size = new Vector2(262f);
                var screen = new Vector2(1280f, 720f);
                foreach (var corner in new[] { new Vector2(800f, 60f), new Vector2(10f, 60f), new Vector2(10f, 650f) })
                {
                    var small = UIBox2.FromDimensions(corner, new Vector2(22f));
                    var at = HeadshotZoom.Beside(small, size, screen);
                    Assert.That(at.X + size.X <= small.Left || at.Y >= small.Bottom || at.Y + size.Y <= small.Top, Is.True, $"It covers the line at {corner}.");
                }
            }
            finally
            {
                log.Orphan();
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A second person beside the player, with a loaded headshot.</summary>
    private static async Task<EntityUid> SpawnSpeaker(TestPair pair, ConsentTestPlayer player, Vector2 offset)
    {
        var entMan = pair.Server.EntMan;
        EntityUid speaker = default;
        await pair.Server.WaitPost(() =>
        {
            speaker = GenitalConsentTestHelpers.SpawnPresentAdult(entMan, player.Map.GridCoords.Offset(offset));
            var headshot = entMan.AddComponent<HeadshotComponent>(speaker);
#pragma warning disable RA0002
            headshot.SpawnName = entMan.GetComponent<MetaDataComponent>(speaker).EntityName;
            headshot.Hash = Hash;
#pragma warning restore RA0002
        });

        // The name others see is worked out on the next tick.
        await pair.RunTicksSync(5);
        return speaker;
    }

    private static async Task SetEnabled(TestPair pair, bool enabled)
    {
        await pair.Client.WaitPost(() =>
            pair.Client.ResolveDependency<IConfigurationManager>().SetCVar(WGChatPortraitCVars.Enabled, enabled));
        await pair.RunTicksSync(10);
    }

    /// <summary>Has the speaker say something, and returns the line the client got.</summary>
    private static Task<ChatMessage> Say(TestPair pair, EntityUid speaker, string text, InGameICChatType type)
    {
        return Line(pair, text.Split(' ')[0],
            () => pair.Server.System<ChatSystem>().TrySendInGameICMessage(speaker, text, type, ChatTransmitRange.Normal));
    }

    /// <summary>Sends something from the server, and returns the first new line on the client with this word in it.</summary>
    private static async Task<ChatMessage> Line(TestPair pair, string word, Action send)
    {
        var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var before = chat.History.Count;
        await pair.Server.WaitPost(send);

        for (var i = 0; i < MaxWaitTicks; i++)
        {
            await pair.RunTicksSync(1);
            if (chat.History.Skip(before).Select(entry => entry.Msg).FirstOrDefault(msg => msg.WrappedMessage.Contains(word)) is { } line)
                return line;
        }

        Assert.Fail($"The client never got a line with \"{word}\" in it.");
        return default!;
    }
}
