using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.CustomMarkings;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>A body with a walking animation shows it while it walks, with its clothing, its items and its markings.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigMotionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    // Art stays cached by hash on a pooled client, so no other fixture may use it.
    private const string Marking = "3a1b0d933a1b0d933a1b0d933a1b0d933a1b0d933a1b0d933a1b0d933a1b0d93";

    private BodyRigData _rig = default!;
    private ClientBodyRigSystem _bodies = default!;
    private SpriteSystem _sprites = default!;
    private int _head;
    private int _leg;

    public override async Task Setup()
    {
        await base.Setup();
        _bodies = CEntMan.System<ClientBodyRigSystem>();
        _sprites = CEntMan.System<SpriteSystem>();
        await Client.WaitPost(() => _rig = _bodies.Template("Human", Sex.Male)!);
        Assert.That(_rig, Is.Not.Null, "The client couldn't read the human art.");
        _rig = _rig.Clone();
        _head = _rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head);
        _leg = _rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == BodyRigSide.Left);

        // The head bobs down in the first frame, and a leg is lifted in the second.
        var walk = new BodyRigAnimation();
        walk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = _head, X = new[] { 1, 1, 1, 1 }, Y = new[] { 2, 2, 2, 2 } } } });
        walk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = _leg, Y = new[] { -3, -3, -3, -3 } } } });
        _rig.Animations.Add(walk);

        // The head nods while it talks.
        var talk = new BodyRigAnimation { Trigger = BodyRigTrigger.Talk };
        talk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = _head, Y = new[] { 1, 1, 1, 1 } } } });
        _rig.Animations.Add(talk);
        Assert.That(BodyRigRules.Validate(_rig, BodyRigRules.Limits.Default), Is.Null);

        var hash = ServerBodyRigSystem.Hash(_rig);
        await Client.WaitPost(() =>
        {
            CustomMarkingResources.For(Client.ResolveDependency<IResourceCache>()).Store(Marking, CustomMarkingBodyRigTest.Covering().ToPng());
            _bodies.Remember(hash, _rig);
        });
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            foreach (var (item, slot) in new[] { ("ClothingUniformJumpsuitColorGrey", "jumpsuit"), ("ClothingHeadHatWelding", "head") })
            {
                var worn = SEntMan.SpawnAttachedTo(item, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
                Assert.That(inventory.TryEquip(SPlayer, worn, slot, true, true), Is.True, item);
            }

            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            humanoid.CustomMarkings = new List<CustomMarking> { new(Marking, CustomMarkingPlacement.Skin) };
            SEntMan.Dirty(SPlayer, humanoid);
        });
        await AddGravity();
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(_bodies.IsWorn(CPlayer), Is.True));
    }

    private SpriteComponent Sprite => CEntMan.GetComponent<SpriteComponent>(CPlayer);

    private SpriteComponent.Layer Layer(string key)
    {
        Assert.That(_sprites.LayerMapTryGet((CPlayer, Sprite), key, out var index, false), Is.True, key);
        return (SpriteComponent.Layer) Sprite[index];
    }

    /// <summary>The layers of what is worn in a slot, or the displacement maps on them.</summary>
    private List<string> Worn(string slot, bool displacement)
    {
        return CEntMan.GetComponent<Content.Client.Inventory.InventorySlotsComponent>(CPlayer)
            .VisualLayerKeys[slot].Where(key => key.EndsWith("-displacement") == displacement).ToList();
    }

    [Test]
    public async Task FramesSwapTheArt()
    {
        RSI standing = default!;
        RSI marking = default!;
        Vector2 hat = default;
        await Client.WaitPost(() =>
        {
            standing = Layer(ClientBodyRigSystem.BodyKey).ActualRsi!;
            marking = Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!;
            hat = Layer(Worn("head", false)[0]).Offset;
            Assert.That(Worn("jumpsuit", true), Is.Not.Empty, "The uniform is refitted.");
            _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk, 0);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var posed = _bodies.PoseOf(CPlayer);
            Assert.That(posed?.Index, Is.Zero);
            Assert.Multiple(() =>
            {
                Assert.That(posed!.Body, Is.Not.Null.And.Not.SameAs(standing));
                foreach (var key in new[] { ClientBodyRigSystem.BehindKey, ClientBodyRigSystem.BodyKey, ClientBodyRigSystem.FrontKey })
                {
                    Assert.That(Layer(key).ActualRsi, Is.SameAs(posed.Body), key);
                }

                foreach (var key in Worn("jumpsuit", true))
                {
                    Assert.That(Layer(key).ActualRsi, Is.SameAs(posed.Maps), key);
                }

                foreach (var key in Worn("head", false))
                {
                    Assert.That((Layer(key).Offset - hat - new Vector2(1, -2) / 32).Length(), Is.LessThan(0.001f), "The hat goes with the head.");
                }

                Assert.That(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi, Is.Not.SameAs(marking), "The marking goes with the head.");
            });

            _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk, 1);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.PoseOf(CPlayer)?.Index, Is.EqualTo(1));
            Assert.That((Layer(Worn("head", false)[0]).Offset - hat).Length(), Is.LessThan(0.001f), "The head doesn't move here.");
        });

        // Put on while a frame shows, a garment is fitted to that frame.
        await Server.WaitAssertion(() =>
        {
            var coat = SEntMan.SpawnAttachedTo("ClothingOuterCoatLab", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, coat, "outerClothing", true, true), Is.True);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Worn("outerClothing", true), Is.Not.Empty);
            foreach (var key in Worn("outerClothing", true))
            {
                Assert.That(Layer(key).ActualRsi, Is.SameAs(_bodies.PoseOf(CPlayer)!.Maps));
            }

            _bodies.Stand(CPlayer);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.PoseOf(CPlayer), Is.Null);
                Assert.That(Layer(ClientBodyRigSystem.BodyKey).ActualRsi, Is.SameAs(standing));
                Assert.That(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi, Is.SameAs(marking));
                foreach (var key in Worn("jumpsuit", true).Concat(Worn("outerClothing", true)))
                {
                    Assert.That(Layer(key).ActualRsi, Is.SameAs(variant!.Maps), key);
                }
            });
        });
    }

    [Test]
    public async Task PlaysWhileMoving()
    {
        var seen = new HashSet<int>();

        async Task Watch(int ticks)
        {
            seen.Clear();
            for (var i = 0; i < ticks; i++)
            {
                await RunTicks(1);
                await Client.WaitPost(() => seen.Add(_bodies.PoseOf(CPlayer)?.Index ?? -1));
            }
        }

        await Watch(20);
        Assert.That(seen, Is.EquivalentTo(new[] { -1 }), "It stands still.");

        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await Watch(60);
        Assert.That(seen, Does.Contain(0).And.Contain(1), "It walks through all of its frames.");

        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(5);
        await Watch(20);
        Assert.That(seen, Is.EquivalentTo(new[] { -1 }), "It stands again.");
    }

    /// <summary>A body plays its talk while it is heard saying something out loud, and stands again once it is said.</summary>
    [Test]
    public async Task TalksWhileHeard([Values(ChatChannel.Local, ChatChannel.Whisper, ChatChannel.Radio)] ChatChannel channel)
    {
        var seen = new HashSet<BodyRigTrigger?>();

        async Task Watch(int ticks)
        {
            seen.Clear();
            for (var i = 0; i < ticks; i++)
            {
                await RunTicks(1);
                await Client.WaitPost(() => seen.Add(_bodies.PoseOf(CPlayer)?.Trigger));
            }
        }

        await Watch(10);
        Assert.That(seen, Is.EquivalentTo(new BodyRigTrigger?[] { null }), "It stands still.");

        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>()
            .ProcessChatMessage(new ChatMessage(channel, "Hi.", "Hi.", CEntMan.GetNetEntity(CPlayer), null), false));
        await Watch(10);
        if (channel == ChatChannel.Radio)
        {
            Assert.That(seen, Is.EquivalentTo(new BodyRigTrigger?[] { null }), "Nobody sees a radio talk.");
            return;
        }

        Assert.That(seen, Does.Contain(BodyRigTrigger.Talk), "It talks.");

        // The shortest line is said in under a second and a half.
        await RunSeconds(1.5f);
        await Watch(10);
        Assert.That(seen, Is.EquivalentTo(new BodyRigTrigger?[] { null }), "It stands again.");
    }

    /// <summary>The body with three poses: one held still, one kept while moving and one that ends by itself.</summary>
    private BodyRigData Poser()
    {
        var rig = _rig.Clone();
        foreach (var (name, play, stays) in new[]
                 {
                     ("[bold]Kneel", BodyRigPlay.Loop, false), ("Crawl", BodyRigPlay.Hold, true), ("Wave", BodyRigPlay.Once, false),
                 })
        {
            var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = name, Play = play, Stays = stays };
            pose.Frames.Add(new BodyRigFrame { Time = 800, Parts = { new BodyRigFramePart { Part = _head, Y = new[] { 3, 3, 3, 3 } } } });
            rig.Animations.Add(pose);
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        return rig;
    }

    [Test]
    public async Task PosesAreActions()
    {
        var limbs = SEntMan.System<ServerBodyRigSystem>();
        var actions = SEntMan.System<SharedActionsSystem>();
        var rig = Poser();
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => _bodies.Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.HasComponent<BodyRigPosesComponent>(SPlayer), Is.False, "A body without poses has no actions.");
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            limbs.FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);

        // The client has them too, named after the poses and without markup.
        var poses = SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer);
        var known = poses.Actions.ToList();
        Assert.That(known, Has.Count.EqualTo(3));
        await Client.WaitAssertion(() =>
        {
            var names = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions.Select(a => CEntMan.GetComponent<MetaDataComponent>(a).EntityName);
            Assert.That(names, Is.EqualTo(new[] { "boldKneel", "Crawl", "Wave" }));
            Assert.That(CEntMan.GetComponent<ActionsComponent>(CPlayer).Actions, Is.SupersetOf(CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions));
        });

        async Task Strike(int pose)
        {
            await Client.WaitPost(() =>
            {
                var action = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[pose];
                CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(action)));
            });
            await RunTicks(20);
        }

        void Holds(int pose, string why = "")
        {
            Assert.That(poses.Pose, Is.EqualTo(pose), why);
            Assert.That(CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Pose, Is.EqualTo(pose), why);
            for (var i = 0; i < known.Count; i++)
            {
                Assert.That(SEntMan.GetComponent<InstantActionComponent>(known[i]).Toggled, Is.EqualTo(i == pose));
            }
        }

        Assert.That(_bodies.PoseOf(CPlayer), Is.Null);
        await Strike(0);
        Holds(0);
        Assert.That(_bodies.PoseOf(CPlayer)?.Number, Is.Zero);
        Assert.That(_bodies.PoseOf(CPlayer)?.Trigger, Is.EqualTo(BodyRigTrigger.Pose));
        await Strike(0);
        Holds(-1, "Used again, it ends.");
        Assert.That(_bodies.PoseOf(CPlayer), Is.Null);

        // One goes over into another, and moving ends it.
        await Strike(1);
        await Strike(0);
        Holds(0);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(20);
        Holds(-1, "It moved.");
        Assert.That(_bodies.PoseOf(CPlayer)?.Trigger, Is.EqualTo(BodyRigTrigger.Walk));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(20);

        // Unless the player wants it kept.
        await Strike(1);
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Down);
        await RunTicks(20);
        Holds(1, "It is kept.");
        Assert.That(_bodies.PoseOf(CPlayer)?.Number, Is.EqualTo(1));
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Up);
        await RunTicks(5);

        // A pose that ends by itself.
        await Strike(2);
        Holds(2);
        Assert.That(_bodies.PoseOf(CPlayer)?.Number, Is.EqualTo(2));
        await RunTicks(60);
        Holds(-1, "It is over.");
        Assert.That(_bodies.PoseOf(CPlayer), Is.Null);

        // Falling ends what isn't kept.
        await Strike(0);
        await Server.WaitPost(() => SEntMan.System<Content.Shared.Standing.StandingStateSystem>().Down(SPlayer));
        await RunTicks(5);
        Holds(-1, "It fell.");
        await Server.WaitPost(() => SEntMan.System<Content.Shared.Standing.StandingStateSystem>().Stand(SPlayer, force: true));
        await RunTicks(5);

        // Fitted again, the body keeps its actions; without poses it loses them.
        await Server.WaitPost(() => limbs.FitLimbs(SPlayer, hash, rig));
        await RunTicks(5);
        Assert.That(SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer).Actions, Is.EqualTo(known));
        await Server.WaitPost(() => limbs.FitLimbs(SPlayer, ServerBodyRigSystem.Hash(_rig), _rig));
        await RunTicks(10);
        Assert.That(SEntMan.HasComponent<BodyRigPosesComponent>(SPlayer), Is.False);
        Assert.That(known.All(action => SEntMan.Deleted(action)), Is.True);
        await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<BodyRigPosesComponent>(CPlayer), Is.False));
    }

    /// <summary>There is an action for every pose a body may have.</summary>
    [Test]
    public async Task EveryPoseHasAnAction()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _rig.Clone();
            for (var i = 0; i < BodyRigRules.MaxPosesCap; i++)
            {
                var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"Pose {i}" };
                pose.Frames.Add(new BodyRigFrame());
                rig.Animations.Add(pose);
            }

            SEntMan.System<BodyRigPoseSystem>().SetPoses(SPlayer, rig);
            var poses = SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer);
            Assert.That(poses.Actions, Has.Count.EqualTo(BodyRigRules.MaxPosesCap));
            for (var i = 0; i < poses.Actions.Count; i++)
            {
                var action = SEntMan.GetComponent<InstantActionComponent>(poses.Actions[i]);
                Assert.That((action.Event as BodyRigPoseActionEvent)?.Pose, Is.EqualTo(i));
                Assert.That(action.Icon, Is.Not.Null);
            }

            SEntMan.System<BodyRigPoseSystem>().SetPoses(SPlayer, null);
            Assert.That(SEntMan.HasComponent<BodyRigPosesComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task MarkingsMoveWithTheirParts()
    {
        await Client.WaitAssertion(() =>
        {
            var art = new CustomMarkingArt();
            art.SetPixel(0, 0, 3, 4, Red);
            art.SetGlow(0, 0, 3, 4, true);
            art.SetPixel(0, 0, 3, 6, Blue);
            art.SetPixel(0, 1, 0, 0, Red);

            // Two pixels that end in one place: the one of the higher rank stays, whichever is moved first.
            var moved = art.Moved((facing, _, y) => facing == 1 ? (new Vector2i(-1, 0), 0) : y == 4 ? (new Vector2i(0, 2), 5) : (Vector2i.Zero, 1));
            Assert.Multiple(() =>
            {
                Assert.That(moved.GetPixel(0, 0, 3, 6), Is.EqualTo(Red));
                Assert.That(moved.IsGlowing(0, 0, 3, 6), Is.True);
                Assert.That(moved.GetPixel(0, 0, 3, 4).A, Is.Zero);
                Assert.That(moved.GetPixel(0, 1, 0, 0).A, Is.Zero, "It left the canvas.");
                Assert.That(art.GetPixel(0, 0, 3, 4), Is.EqualTo(Red), "What it was made from stays.");
            });
        });
    }

    /// <summary>Of the sprites made from a worn marking, the ones its body shows and goes back to stay when the others go.</summary>
    [Test]
    public async Task WornMarkingsStay([Values] bool whole)
    {
        // A lost part has the marking cut as the body stands; without one it is shown whole then.
        if (!whole)
        {
            await Server.WaitPost(() =>
            {
                var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
                humanoid.BodyRigPresent &= ~(1UL << _rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Arm));
                SEntMan.Dirty(SPlayer, humanoid);
            });
            await RunTicks(10);
        }

        var markings = CEntMan.System<CustomMarkingSystem>();
        RSI standing = default!;
        await Client.WaitPost(() => standing = Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!);
        var frames = new RSI[2];
        for (var i = 0; i < 2; i++)
        {
            await Show(i);
            await Client.WaitPost(() => frames[i] = Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!);
        }

        Assert.That(new[] { standing, frames[0], frames[1] }, Is.Unique);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi, Is.SameAs(frames[1]));
            Assert.That(new[] { standing, frames[0], frames[1] }.Select(Known), Is.EqualTo(new[] { true, true, true }));
            typeof(CustomMarkingSystem).GetMethod("EvictMade", Private)!.Invoke(markings, new object[] { 0 });
            Assert.Multiple(() =>
            {
                Assert.That(Known(standing), Is.True, "The body goes back to it.");
                Assert.That(Known(frames[1]), Is.True, "The body shows it.");
                Assert.That(Known(frames[0]), Is.False);
            });
        });

        // What went is made again when the body comes to it.
        await Show(0);
        await Client.WaitAssertion(() =>
        {
            var again = Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!;
            Assert.That(again, Is.Not.SameAs(frames[0]).And.Not.SameAs(standing));
            Assert.That(Known(again), Is.True);
            _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk);
        });

        async Task Show(int frame)
        {
            await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk, frame));
            await RunTicks(10);
            Assert.That(_bodies.PoseOf(CPlayer)?.Index, Is.EqualTo(frame));
        }

        bool Known(RSI rsi)
        {
            var clicks = Client.ResolveDependency<Content.Client.Clickable.IClickMapManager>();
            return ((System.Collections.IDictionary) clicks.GetType().GetField("_rsiMaps", Private)!.GetValue(clicks)!).Contains(rsi);
        }
    }

    /// <summary>What a body was baked to is in its sprites, so the files they were loaded from are not kept too.</summary>
    [Test]
    public async Task BakedFilesAreNotKept()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True);
            var resources = Client.ResolveDependency<IResourceCache>();
            foreach (var rsi in new[] { variant!.Body, variant.Maps })
            {
                Assert.That(resources.ContentFileExists(rsi.Path / "meta.json"), Is.False, rsi.Path.ToString());
            }
        });
    }

    private const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

    private static readonly Rgba32 Red = new(255, 0, 0, 255);
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);
}
