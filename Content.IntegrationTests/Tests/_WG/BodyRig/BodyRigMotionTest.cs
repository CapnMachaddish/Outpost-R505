using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Client.Clickable;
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
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Input;
using Robust.Shared.Map;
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

        // Maps are made for what is worn alone.
        var outer = Array.IndexOf(BodyRigRules.WarpedSlots, "outerClothing");
        await Client.WaitAssertion(() =>
        {
            var posed = _bodies.PoseOf(CPlayer)!;
            Assert.That(posed.Drawn, Is.EqualTo(BodyRigDrawn.Body | BodyRigBaker.SlotOf(Array.IndexOf(BodyRigRules.WarpedSlots, "jumpsuit"))));
            Assert.That(posed.Maps!.TryGetState("outerClothing", out _), Is.False);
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
            Assert.That(_bodies.PoseOf(CPlayer)!.Drawn.HasSlot(outer), Is.True);
            Assert.That(_bodies.PoseOf(CPlayer)!.Maps!.TryGetState("outerClothing", out _), Is.True);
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

    /// <summary>A kept pose with a walk of its own plays it while its wearer moves, and is held again when they stop.</summary>
    [Test]
    public async Task KeptPosesWalk()
    {
        var rig = _rig.Clone();
        foreach (var name in new[] { "Rear Up", "Sit" })
        {
            var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = name, Play = BodyRigPlay.Hold, Stays = true };
            for (var y = 1; y <= 2; y++)
            {
                pose.Frames.Add(new BodyRigFrame { Time = 600, Parts = { new BodyRigFramePart { Part = _head, Y = new[] { y, y, y, y } } } });
            }

            rig.Animations.Add(pose);
        }

        var walk = new BodyRigAnimation { Pose = 0 };
        foreach (var x in new[] { -1, 1 })
        {
            walk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = _leg, X = new[] { x, x, x, x } } } });
        }

        rig.Animations.Add(walk);
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "The body is good.");
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => _bodies.Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);

        var seen = new List<(BodyRigTrigger, int, int)?>();
        (BodyRigTrigger, int, int)? Rearing(int frame) => (BodyRigTrigger.Pose, 0, frame);
        (BodyRigTrigger, int, int)? Walking(int number, int frame) => (BodyRigTrigger.Walk, number, frame);

        async Task Watch(int ticks)
        {
            seen.Clear();
            for (var i = 0; i < ticks; i++)
            {
                await RunTicks(1);
                await Client.WaitPost(() => seen.Add(_bodies.PoseOf(CPlayer) is { } posed ? (posed.Trigger, posed.Number, posed.Index) : null));
            }
        }

        async Task Strike(int pose)
        {
            await Client.WaitPost(() =>
            {
                var action = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[pose];
                CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(action)));
            });
        }

        // Off the only tile there is it would float, and that isn't walking.
        for (var x = 1; x <= 16; x++)
        {
            await SetTile(Plating, new NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + new Vector2(x, 0)), MapData.Grid);
        }

        // Moving on the way in, it gets to the last frame before it walks, and never stands in between.
        await Strike(0);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await Watch(60);
        var begun = seen.IndexOf(Rearing(0));
        Assert.That(begun, Is.GreaterThanOrEqualTo(0), "It begins the pose while it moves.");
        var shown = seen.Skip(begun).ToList();
        Assert.That(shown, Has.None.Null, "It doesn't stand while the frames of the walk are made.");
        Assert.That(shown, Does.Contain(Walking(1, 0)).And.Contain(Walking(1, 1)), $"It walks through the pose's walk: {string.Join(", ", shown.Distinct())}.");
        Assert.That(shown.FindIndex(posed => posed!.Value.Item1 == BodyRigTrigger.Walk), Is.GreaterThan(shown.LastIndexOf(Rearing(0))), "Not before the pose is struck.");
        Assert.That(shown, Has.None.EqualTo(Walking(0, 0)).And.None.EqualTo(Walking(0, 1)), "Not the standing body's.");

        // It stops at the last frame, without the way in.
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await Watch(30);
        Assert.That(seen[^1], Is.EqualTo(Rearing(1)), "It holds the pose again.");
        Assert.That(seen, Has.None.Null.And.None.EqualTo(Rearing(0)), "It neither stands nor strikes it again.");

        // A pose without a walk is only held.
        await Strike(1);
        await RunTicks(50);
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Down);
        await Watch(20);
        Assert.That(seen.Distinct(), Is.EqualTo(new (BodyRigTrigger, int, int)?[] { (BodyRigTrigger.Pose, 1, 1) }), "It has no walk.");

        // Out of the poses, the standing body walks as it did.
        await Strike(1);
        await Watch(30);
        Assert.That(seen, Does.Contain(Walking(0, 0)).And.Contain(Walking(0, 1)), "The standing body's walk.");
        Assert.That(seen, Has.None.EqualTo(Walking(1, 0)), "Not the pose's.");
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Up);
    }

    /// <summary>A doll that is told to go as far as somebody went shows the same frames as they did.</summary>
    [Test]
    public async Task DollsWalkAsTheirWearersDo([Values(0, 26)] int stride)
    {
        var rig = _rig.Clone();
        rig.Animations.Clear();
        var walk = new BodyRigAnimation { Stride = stride };
        for (var y = 0; y < 4; y++)
        {
            walk.Frames.Add(new BodyRigFrame { Time = 100 + y * 40, Parts = { new BodyRigFramePart { Part = _head, Y = new[] { y, y, y, y } } } });
        }

        rig.Animations.Add(walk);
        var hash = ServerBodyRigSystem.Hash(rig);
        EntityUid doll = default;
        await Client.WaitPost(() =>
        {
            _bodies.Remember(hash, rig);
            doll = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<Content.Client.Lobby.LobbyUIController>()
                .LoadProfileEntity(Content.Shared.Preferences.HumanoidCharacterProfile.DefaultWithSpecies("Human"), null, false);
            var humanoid = CEntMan.GetComponent<HumanoidAppearanceComponent>(doll);
            humanoid.BodyRig = hash;
            humanoid.BodyRigPresent = ulong.MaxValue;
            _bodies.Refresh(doll);
        });
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
        });
        for (var x = 1; x <= 24; x++)
        {
            await SetTile(Plating, new NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + new Vector2(x, 0)), MapData.Grid);
        }

        await RunTicks(20);
        var transforms = CEntMan.System<SharedTransformSystem>();
        var frame = (float) Client.ResolveDependency<Robust.Shared.Timing.IGameTiming>().TickPeriod.TotalSeconds;
        var last = Vector2.Zero;
        var real = new List<int?>();
        var shown = new List<int?>();
        await Client.WaitPost(() => last = transforms.GetWorldPosition(CPlayer));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        for (var i = 0; i < 90; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                real.Add(_bodies.PoseOf(CPlayer)?.Index);
                shown.Add(_bodies.PoseOf(doll)?.Index);
                var at = transforms.GetWorldPosition(CPlayer);
                var speeds = CEntMan.GetComponent<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(CPlayer);
                var speed = CEntMan.GetComponent<Content.Shared.Movement.Components.InputMoverComponent>(CPlayer).Sprinting ? speeds.CurrentSprintSpeed : speeds.CurrentWalkSpeed;
                if (real.Exists(index => index != null))
                    _bodies.WalkDoll(doll, -1, (at - last).Length(), speed, frame);

                last = at;
            });
        }

        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await Client.WaitPost(() => CEntMan.DeleteEntity(doll));

        // The doll hears of it a tick or two later, and both take a moment until all frames are made.
        var walked = real.Skip(40).Take(47).ToList();
        Assert.That(walked.Distinct().Count(), Is.EqualTo(4), "It goes through its walk.");
        var alike = Enumerable.Range(0, 4).Max(late => walked.Zip(shown.Skip(40 + late), (one, other) => one == other).Count(same => same));
        Assert.That(alike, Is.GreaterThanOrEqualTo(walked.Count - 4), $"{string.Join(" ", real)}\n{string.Join(" ", shown)}");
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
            return ((System.Collections.IDictionary) clicks.GetType().GetField("_madeStates", Private)!.GetValue(clicks)!).Contains(rsi);
        }
    }

    /// <summary>What the system keeps of the frames it made.</summary>
    private T Kept<T>(string field)
    {
        return (T) typeof(ClientBodyRigSystem).GetField(field, Private)!.GetValue(_bodies)!;
    }

    private object Call(string method, params object[] arguments)
    {
        return typeof(ClientBodyRigSystem).GetMethod(method, Private)!.Invoke(_bodies, arguments);
    }

    /// <summary>Runs ticks until something is so, for what another thread does in its own time.</summary>
    private async Task Until(Func<bool> done, string what)
    {
        for (var i = 0; i < 1000; i++)
        {
            var so = false;
            await RunTicks(1);
            await Client.WaitPost(() => so = done());
            if (so)
                return;

            await Task.Delay(5);
        }

        Assert.Fail(what);
    }

    /// <summary>Has the player wear a body whose frames are made as they are in play: on another thread, ahead of their time.</summary>
    private async Task WearAhead(BodyRigData rig)
    {
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() =>
        {
            Client.CfgMan.SetCVar(BodyRigCVars.FramesAhead, true);
            _bodies.Remember(hash, rig);
        });
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
        });
        await Until(() => _bodies.TryGetWorn(CPlayer, out var worn) && worn.Key == hash, "It wears the body.");
    }

    private BodyRigVariant Variant => _bodies.TryGetWorn(CPlayer, out var variant) ? variant : throw new InvalidOperationException("No body is worn.");

    [TearDown]
    public async Task MakeFramesInTime()
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(BodyRigCVars.FramesAhead, false));
    }

    /// <summary>All frames of the player's own body are made before they are asked for, those of the walk first, and nothing of it shows.</summary>
    [Test]
    public async Task OwnFramesAreMadeAhead()
    {
        await WearAhead(Poser());
        await Until(() =>
        {
            var poses = Variant.Poses;
            Assert.That(_bodies.PoseOf(CPlayer), Is.Null, "It stands.");
            if (poses.Exists(posed => posed.Trigger != BodyRigTrigger.Walk && posed.Body != null))
                Assert.That(poses.FindAll(posed => posed.Trigger == BodyRigTrigger.Walk), Has.All.Matches<BodyRigPosed>(posed => posed.Body != null), "The walk is first.");

            return poses.TrueForAll(posed => posed.Body != null);
        }, "All are made.");

        await Client.WaitAssertion(() =>
        {
            Assert.That(Variant.Poses, Has.Count.EqualTo(6));
            Assert.That(Variant.PoseBytes, Is.EqualTo(Variant.Poses.Sum(posed => posed.Bytes)));
            // The body worn before may have some too.
            Assert.That(Kept<long>("_poseBytes"), Is.EqualTo(Kept<HashSet<BodyRigPosed>>("_baked").Sum(posed => posed.Bytes)));
            _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk, 1);
        });
        await RunTicks(1);
        Assert.That(_bodies.PoseOf(CPlayer)?.Index, Is.EqualTo(1), "It is there at once.");
    }

    /// <summary>
    /// A frame has the standing body's art where it is the same, and both are drawn and clicked where they are.
    /// </summary>
    [Test]
    public async Task FramesShareWhatIsTheSame()
    {
        var rig = _rig.Clone();
        var tail = new BodyRigPart { Name = "Tail", Kind = BodyRigKind.Tail, Parent = 0, Pixels = new byte[BodyRigRules.SheetBytes(rig.Canvas)] };
        Array.Fill(tail.Depth, BodyRigDepth.Behind);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var x = 0; x < 6; x++)
            {
                Array.Fill(tail.Pixels, (byte) 255, BodyRigRules.PixelIndex(rig.Canvas, f, 2 + x + f, 3), 4);
            }
        }

        rig.Parts.Add(tail);
        await WearAhead(rig);
        await Until(() => Variant.Poses.TrueForAll(posed => posed.Body != null), "All are made.");
        await Client.WaitAssertion(() =>
        {
            var clicks = Client.ResolveDependency<IClickMapManager>();
            var variant = Variant;
            var showing = variant.Showing;
            foreach (var posed in variant.Poses.Prepend(null))
            {
                var art = posed?.Body ?? variant.Body;
                var body = posed == null ? rig : BodyRigPose.Apply(rig, posed.Frame);
                foreach (var (state, depth) in new[] { (BodyRigVariant.BehindState, BodyRigDepth.Behind), (BodyRigVariant.BodyState, BodyRigDepth.Body), (BodyRigVariant.FrontState, BodyRigDepth.Front) })
                {
                    var sheet = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
                    for (var f = 0; f < BodyRigRules.Facings; f++)
                    {
                        BodyRigBaker.Composite(body, BodyRigBaker.Ordered(body, showing, f, depth), f, sheet);
                        var picture = (AtlasTexture) art[state].Icons[f][0];
                        Assert.That(new Box2i(Vector2i.Zero, picture.SourceTexture.Size).Contains(new Vector2i((int) picture.SubRegion.Right - 1, (int) picture.SubRegion.Bottom - 1)), Is.True, "It is on its sheet.");
                        for (var i = 0; i < rig.Canvas * rig.Canvas; i++)
                        {
                            var at = new Vector2i(i % rig.Canvas, i / rig.Canvas);
                            var shows = sheet[BodyRigRules.PixelIndex(rig.Canvas, f, at.X, at.Y) + 3] >= 25;
                            if (clicks.IsOpaque(art, state, (RsiDirection) f, 0, at) != shows)
                                Assert.Fail($"{state} of frame {posed?.Index} facing {f} at {at} {(shows ? "shows" : "is empty")}.");
                        }
                    }
                }

                if (posed != null)
                    Assert.That(art[BodyRigVariant.BehindState], Is.SameAs(variant.Body[BodyRigVariant.BehindState]), "The tail is where it was.");
            }

            Assert.That(variant.Poses[0].Body![BodyRigVariant.BodyState], Is.Not.SameAs(variant.Body[BodyRigVariant.BodyState]), "The head moved.");
        });
    }

    /// <summary>A body that is let go of while its frames are made leaves none behind, and the one that takes its place gets its own.</summary>
    [Test]
    public async Task FramesGoWithTheirBody()
    {
        await WearAhead(Poser());
        await RunTicks(2);
        BodyRigVariant old = default!;
        await Client.WaitAssertion(() =>
        {
            // Put on anew and let go of before the screen is drawn again, so that none of its frames can be loaded in between.
            Call("EvictAll", new object[] { null });
            _bodies.Refresh(CPlayer);
            Call("SeeWhatIsWorn");
            Call("OrderFrames");
            old = Variant;
            Assert.That(old.Poses, Has.Some.Matches<BodyRigPosed>(posed => posed.Job != null), "Frames are being made.");
            Call("EvictAll", new object[] { null });
        });
        await Until(() => Variant != old && Variant.Poses.TrueForAll(posed => posed.Body != null) && Kept<System.Collections.ICollection>("_ordered").Count == 0,
            "The frames are made anew.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(old.Poses, Has.All.Matches<BodyRigPosed>(posed => posed.Body == null && posed.Job == null));
            Assert.That(Kept<HashSet<BodyRigPosed>>("_baked"), Has.All.Matches<BodyRigPosed>(posed => posed.Variant == Variant));
            Assert.That(Kept<long>("_poseBytes"), Is.EqualTo(Variant.PoseBytes));
        });
    }

    /// <summary>
    /// With room for some frames only, those made ahead stay as they are rather than push each other out, and give way to
    /// one that is shown.
    /// </summary>
    [Test]
    public async Task FramesMadeAheadGiveWay()
    {
        await WearAhead(Poser());
        await Until(() => Variant.Poses.TrueForAll(posed => posed.Body != null), "All are made.");
        var room = typeof(ClientBodyRigSystem).GetField("_mostPoseBytes", Private)!;
        var before = room.GetValue(_bodies);
        try
        {
            var made = new List<RSI>();
            BodyRigVariant old = default!;
            var most = 0L;
            await Client.WaitPost(() =>
            {
                old = Variant;
                most = old.Poses.Max(posed => posed.Bytes);
                room.SetValue(_bodies, 0L);
                Call("EvictAll", new object[] { null });
            });
            await Until(() => Variant != old, "The body is made anew.");
            await Client.WaitPost(() =>
            {
                // How large a frame is taken to be before there is one is more than all of these.
                Variant.FrameBytes = most;
                room.SetValue(_bodies, most * 7 / 2);
            });
            // Long enough for all to be made several times over.
            await Until(() => Variant.Poses[0].Body != null && Variant.Poses[1].Body != null, "The walk is made.");
            for (var i = 0; i < 40; i++)
            {
                await RunTicks(1);
                await Task.Delay(5);
            }

            await Client.WaitPost(() => made = Variant.Poses.ConvertAll(posed => posed.Body));
            Assert.That(made.Count(art => art != null), Is.InRange(3, 5));
            Assert.That(made[^1], Is.Null, "There is no room for the last pose.");
            for (var i = 0; i < 40; i++)
            {
                await RunTicks(1);
                await Task.Delay(5);
            }

            await Client.WaitAssertion(() =>
            {
                Assert.That(Variant.Poses.ConvertAll(posed => posed.Body), Is.EqualTo(made), "None is let go of for another.");
                Assert.That(Kept<long>("_poseBytes"), Is.LessThanOrEqualTo((long) room.GetValue(_bodies)!));
                _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0, 2);
            });
            await Until(() => _bodies.PoseOf(CPlayer)?.Number == 2, "What is shown finds room.");
            await Client.WaitAssertion(() =>
            {
                Assert.That(Variant.Poses[0].Body, Is.SameAs(made[0]), "The walk stays.");
                Assert.That(Variant.Poses[1].Body, Is.SameAs(made[1]), "The walk stays.");
                Assert.That(Variant.Poses.FindAll(posed => posed.Body == null), Is.Not.Empty, "Another went.");
            });
        }
        finally
        {
            await Client.WaitPost(() => room.SetValue(_bodies, before));
        }
    }

    /// <summary>With many bodies in sight, one after another gets a whole animation, beginning with what the player's own shows.</summary>
    [Test]
    public async Task OneBodyAfterAnotherWalks()
    {
        var bodies = new[] { 12, 4, 1 }.Select(frames =>
        {
            var rig = _rig.Clone();
            rig.Animations.Clear();
            var walk = new BodyRigAnimation();
            for (var i = 0; i < frames; i++)
            {
                walk.Frames.Add(new BodyRigFrame { Parts = { new BodyRigFramePart { Part = _leg, Y = new[] { -i % 5, 0, i / 5, 0 } } } });
            }

            rig.Animations.Add(walk);
            return rig;
        }).ToArray();

        await Client.WaitAssertion(() =>
        {
            var variants = bodies.Select((rig, i) =>
            {
                var hash = ServerBodyRigSystem.Hash(rig);
                _bodies.Remember(hash, rig);
                Assert.That(_bodies.TryGetVariant(hash, BodyRigRules.AllPresent(rig), Color.White, Color.White, out var variant), Is.True, $"{i}");
                return variant!;
            }).ToArray();

            var asker = typeof(ClientBodyRigSystem).GetField("_asker", Private)!;
            void Ask(BodyRigVariant variant, int rank)
            {
                asker.SetValue(_bodies, (rank, 0f));
                foreach (var posed in variant.Poses)
                {
                    Assert.That(Call("BakePose", variant, posed, false), Is.EqualTo(posed.Body != null));
                }
            }

            int Made(BodyRigVariant variant) => variant.Poses.Count(posed => posed.Body != null);

            // The body with the longest walk asks first, and one that asks last is the player's own.
            Ask(variants[0], 1);
            Ask(variants[1], 1);
            Ask(variants[2], 0);
            Call("OrderFrames");
            Assert.That(variants.Select(Made), Is.EqualTo(new[] { 1, 4, 1 }), "Six at a time: its own, the shorter walk, and then the longer.");
            Ask(variants[0], 1);
            Call("OrderFrames");
            Assert.That(Made(variants[0]), Is.EqualTo(7), "It goes on where it was.");
        });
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
                Assert.That(resources.ContentFileExists(rsi.Path.WithExtension("rsic")), Is.False, rsi.Path.ToString());
            }
        });
    }

    private const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

    private static readonly Rgba32 Red = new(255, 0, 0, 255);
    private static readonly Rgba32 Blue = new(0, 0, 255, 255);
}
