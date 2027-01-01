#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceVox.StackMemory;
using Content.Server.Chat.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

#pragma warning disable RA0002 // reads what a stack keeps

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A cortical stack keeps the last five spoken lines, forgets them when the Vox lives again, and stays silent without a yes.</summary>
[TestFixture]
[TestOf(typeof(WGStackMemorySystem))]
public sealed class StackMemoryTest
{
    private static readonly PoolSettings Settings = new() { Connected = true, Dirty = true };

    [Test]
    public async Task ItKeepsTheLastFiveSpokenLinesUntilTheVoxLivesAgain()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var entMan = pair.Server.EntMan;
        var map = await VoxTestKit.VoxDeck(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var vox = SpawnPlayer(pair, map);
            var human = VoxTestKit.Place(entMan, map, "MobHuman", 3, 1);
            var memory = Stack(entMan, vox).Comp;
            var states = entMan.System<MobStateSystem>();

            for (var i = 1; i <= 7; i++)
            {
                Say(entMan, human, $"Line {i}");
            }

            Say(entMan, human, "Secret", InGameICChatType.Whisper);
            Assert.That(memory.Lines.Select(line => line.Message), Is.EqualTo(new[] { "Line 3", "Line 4", "Line 5", "Line 6", "Line 7" }));

            states.ChangeMobState(vox, MobState.Dead);
            Assert.That(memory.EndedAt, Is.Not.Null);
            Say(entMan, human, "Take his boots");
            Assert.That(memory.Lines, Has.Count.EqualTo(5), "a dead Vox still listens");

            states.ChangeMobState(vox, MobState.Alive);
            Assert.That(memory.Lines, Is.Empty, "a living Vox's stack still tells of its death");
            Assert.That(memory.EndedAt, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ANewBodyWipesIt()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var entMan = pair.Server.EntMan;
        var map = await VoxTestKit.VoxDeck(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var bodies = entMan.System<SharedBodySystem>();
            var vox = SpawnPlayer(pair, map);
            var stack = Stack(entMan, vox);
            Say(entMan, VoxTestKit.Place(entMan, map, "MobHuman", 3, 1), "Hold still");
            Assert.That(bodies.RemoveOrgan(stack), Is.True);
            Assert.That(stack.Comp!.Lines, Has.Count.EqualTo(1), "surgery wiped it");
            Assert.That(stack.Comp!.EndedAt, Is.Not.Null);

            var other = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 5, 1);
            Assert.That(bodies.RemoveOrgan(Stack(entMan, other)), Is.True);
            var head = bodies.GetBodyChildrenOfType(other, BodyPartType.Head).First().Id;
            Assert.That(bodies.InsertOrgan(head, stack, "brain"), Is.True);
            Assert.That(stack.Comp!.Lines, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A stack nobody can answer for ends in the same silence as a refusal, and can't be pressed again at once.</summary>
    [Test]
    public async Task WithoutAYesItStaysSilent()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var entMan = pair.Server.EntMan;
        var map = await VoxTestKit.VoxDeck(pair);
        var press = entMan.System<WGStackMemorySystem>();
        Entity<WGStackMemoryComponent> stack = default;

        await pair.Server.WaitAssertion(() =>
        {
            var finder = SpawnPlayer(pair, map);
            var spawned = VoxTestKit.Place(entMan, map, "OrganVoxBrain", 1, 1);
            stack = (spawned, entMan.GetComponent<WGStackMemoryComponent>(spawned));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(finder, spawned), Is.True);
            Assert.That(press.TryPress(stack, finder, pair.Player!), Is.True, "an empty stack gives itself away");
            Assert.That(press.TryPress(stack, finder, pair.Player!), Is.False, "it can be asked over and over");
        });
        await pair.RunSeconds(32);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(stack.Comp!.PlayedTo, Is.Empty, "silence counted as listening");
            Assert.That(entMan.EntityExists(stack.Owner), Is.True, "pressing it ate it");
        });
        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnPlayer(TestPair pair, TestMapData map)
    {
        var entMan = pair.Server.EntMan;
        var vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
        var minds = entMan.System<SharedMindSystem>();
        minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, vox);
        return vox;
    }

    private static Entity<WGStackMemoryComponent> Stack(IEntityManager entMan, EntityUid body)
    {
        var found = entMan.System<SharedBodySystem>().GetBodyOrganEntityComps<WGStackMemoryComponent>((body, entMan.GetComponent<BodyComponent>(body))).Single();
        return (found.Owner, found.Comp1);
    }

    private static void Say(IEntityManager entMan, EntityUid speaker, string words, InGameICChatType type = InGameICChatType.Speak)
    {
        // Numbers at the end get no full stop, so the words stay as they are.
        entMan.System<ChatSystem>().TrySendInGameICMessage(speaker, words, type, ChatTransmitRange.Normal);
    }
}
