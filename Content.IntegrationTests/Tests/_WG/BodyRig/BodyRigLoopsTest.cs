using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CharacterStudio;
using Content.Client.Atmos.EntitySystems;
using Content.Client.Inventory;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Client._WG.CustomMarkings;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.BodyRig;
using Content.Server.Body.Components;
using Content.Shared._WG.BloodColour;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>Parts of a body that loop by themselves, on layers of their own, and what is drawn on them.</summary>
[TestOf(typeof(BodyRigLooped))]
public sealed class BodyRigLoopsTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    // Art stays cached by hash on a pooled client, so no other fixture may use it.
    private const string Marking = "4b2c1e044b2c1e044b2c1e044b2c1e044b2c1e044b2c1e044b2c1e044b2c1e04";
    private const string Animated = "4b2c1e054b2c1e054b2c1e054b2c1e054b2c1e054b2c1e054b2c1e054b2c1e05";

    private const string OnTail = "4b2c1e064b2c1e064b2c1e064b2c1e064b2c1e064b2c1e064b2c1e064b2c1e06";
    private const string OnTailAnimated = "4b2c1e074b2c1e074b2c1e074b2c1e074b2c1e074b2c1e074b2c1e074b2c1e07";

    private static readonly string Slice = ClientBodyRigSystem.SliceKey(ClientBodyRigSystem.BehindKey, 1);

    private ClientBodyRigSystem _bodies = default!;
    private SpriteSystem _sprites = default!;
    private BodyRigData _rig = default!;
    private int _torso;
    private int _head;
    private int _tail;

    public override async Task Setup()
    {
        await base.Setup();
        _bodies = CEntMan.System<ClientBodyRigSystem>();
        _sprites = CEntMan.System<SpriteSystem>();
        await Client.WaitPost(() =>
        {
            _rig = _bodies.Template("Human", Sex.Male)!.Clone();
            var markings = CustomMarkingResources.For(Client.ResolveDependency<IResourceCache>());
            markings.Store(Marking, Covering(1).ToPng());
            markings.Store(Animated, Covering(2).ToPng(), new[] { 400, 400 });
        });
        _torso = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);
        _head = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Head);
        _tail = _rig.Parts.Count;

        // A tail that holds things, behind the body.
        var tail = new BodyRigPart { Name = "Tail", Kind = BodyRigKind.Tail, Parent = _torso, Pixels = new byte[BodyRigRules.SheetBytes(_rig.Canvas)] };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            tail.Depth[f] = BodyRigDepth.Behind;
            for (var i = 0; i < 24; i++)
            {
                tail.Pixels.AsSpan(BodyRigRules.PixelIndex(_rig.Canvas, f, 2 + i % 6, 20 + i / 6), 4).Fill(255);
            }
        }

        _rig.Parts.Add(tail);
        await AddGravity();
    }

    private static CustomMarkingArt Covering(int frames, int left = 0, int top = 0, int width = 99, int height = 99)
    {
        var art = new CustomMarkingArt();
        while (art.Frames < frames)
        {
            art.AddFrame(0);
        }

        for (var frame = 0; frame < frames; frame++)
        {
            for (var i = 0; i < art.Size * art.Size * CustomMarkingRules.Facings; i++)
            {
                var (x, y) = (i % art.Size, i / art.Size % art.Size);
                if (x >= left && x < left + width && y >= top && y < top + height)
                    art.SetPixel(frame, i / (art.Size * art.Size), x, y, new Rgba32(255, (byte) (frame * 99), 0, 255));
            }
        }

        return art;
    }

    private BodyRigFrame Moved(int part, int x, int y, int time = 100)
    {
        return new BodyRigFrame
        {
            Time = time,
            Parts = { new BodyRigFramePart { Part = part, X = new[] { x, x, x, x }, Y = new[] { y, y, y, y } } },
        };
    }

    private BodyRigAnimation Loop(string name, BodyRigWhen when, params BodyRigFrame[] frames)
    {
        return new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = name, Part = _tail, When = when, Frames = frames.ToList() };
    }

    /// <summary>Has the player wear a body with some animations, and markings.</summary>
    private async Task<BodyRigData> Wear(string[] markings, params BodyRigAnimation[] animations)
    {
        var rig = _rig.Clone();
        rig.Animations.AddRange(animations);
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => _bodies.Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            humanoid.CustomMarkings = markings.Select(marking => new CustomMarking(marking, CustomMarkingPlacement.Skin)).ToList();
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(_bodies.TryGetWorn(CPlayer, out var variant) && variant.Key == hash, Is.True));
        return rig;
    }

    private SpriteComponent Sprite => CEntMan.GetComponent<SpriteComponent>(CPlayer);

    private int Index(string key)
    {
        Assert.That(_sprites.LayerMapTryGet((CPlayer, Sprite), key, out var index, false), Is.True, key);
        return index;
    }

    private SpriteComponent.Layer Layer(string key)
    {
        return (SpriteComponent.Layer) Sprite[Index(key)];
    }

    /// <summary>The layers of what the player holds, of which there are some.</summary>
    private List<string> HeldLayers()
    {
        var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values
            .SelectMany(k => k).Where(k => !k.EndsWith("-displacement")).ToList();
        Assert.That(keys, Is.Not.Empty);
        return keys;
    }

    private bool HasLayer(string key)
    {
        return _sprites.LayerMapTryGet((CPlayer, Sprite), key, out _, false);
    }

    /// <summary>The steps the tail shows over some ticks. Each time, its layer shows the step that is said.</summary>
    private async Task<HashSet<int>> Watch(int ticks)
    {
        var seen = new HashSet<int>();
        for (var i = 0; i < ticks; i++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                var step = _bodies.StepOf(CPlayer, 0);
                seen.Add(step);

                Assert.That(Layer(Slice).State.ToString(), Is.EqualTo($"Behind-1-{step}"));
            });
        }

        return seen;
    }

    [Test]
    public async Task LoopsHaveLayers()
    {
        await Wear(Array.Empty<string>(), Loop("Sway", BodyRigWhen.Always, Moved(_tail, 1, 0), Moved(_tail, -1, 0)));
        Assert.That(await Watch(60), Is.EquivalentTo(new[] { 1, 2 }), "It sways all the time.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Index(Slice), Is.EqualTo(Index(ClientBodyRigSystem.BehindKey) + 1));
            Assert.That(_bodies.TryGetTop((CPlayer, Sprite), ClientBodyRigSystem.BehindKey, out var top) && top == Index(Slice), Is.True);
            Assert.That(_bodies.TryGetTop((CPlayer, Sprite), ClientBodyRigSystem.BodyKey, out top) && top == Index(ClientBodyRigSystem.BodyKey), Is.True);
            Assert.That(_bodies.PoseOf(CPlayer), Is.Null, "The rest of the body stands.");
            Assert.That(Layer(Slice).ActualState?.StateId.IsValid, Is.True);
            Assert.That(Layer(Slice).AutoAnimated && Layer(Slice).ActualState!.IsAnimated, Is.False, "Its steps are ours to show.");
        });

        // As a limb is lost the others go on; losing the tail takes its layer away.
        await Present(BodyRigRules.AllPresent(_rig) & ~(1UL << _head));
        Assert.That(await Watch(60), Is.EquivalentTo(new[] { 1, 2 }));
        await Present(BodyRigRules.AllPresent(_rig) & ~(1UL << _tail));
        await Client.WaitAssertion(() => Assert.That(HasLayer(Slice), Is.False));
        await Present(BodyRigRules.AllPresent(_rig));
        Assert.That(await Watch(60), Is.EquivalentTo(new[] { 1, 2 }));

        // Nothing loops on the dead.
        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Dead));
        await RunTicks(10);
        Assert.That(await Watch(30), Is.EquivalentTo(new[] { 0 }));

        // And nothing is left of it on a body that has none.
        await Wear(Array.Empty<string>());
        await Client.WaitAssertion(() => Assert.That(HasLayer(Slice), Is.False));
    }

    private async Task Present(ulong present)
    {
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRigPresent = present;
            SEntMan.Dirty(SPlayer, humanoid);
        });
        await RunTicks(10);
    }

    [Test]
    public async Task LoopsPlayWhenTheirPlayerWants()
    {
        var curl = Loop("Curl", BodyRigWhen.Standing, Moved(_tail, 1, 0), Moved(_tail, 2, 0));
        curl.Play = BodyRigPlay.Hold;
        await Wear(Array.Empty<string>(),
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 0, 1)),
            curl,
            Loop("Stream", BodyRigWhen.Moving, Moved(_tail, 0, -1), Moved(_tail, 0, -2)));
        await RunTicks(20);
        Assert.That(await Watch(30), Is.EquivalentTo(new[] { 3 }), "It curls once and stays so.");
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(3);
        // It is not far to the end of the floor, and drifting isn't moving.
        Assert.That(await Watch(8), Is.EquivalentTo(new[] { 4, 5 }), "It streams.");
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(3);
        var after = await Watch(40);
        Assert.That(after, Does.Contain(2).And.Contain(3).And.Not.Contain(1), "It curls again.");

        // A doll of the studio's stands with nothing looping until told to play.
        await Client.WaitPost(() => _bodies.Stand(CPlayer));
        await RunTicks(3);
        Assert.That(await Watch(20), Is.EquivalentTo(new[] { 0 }));
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Loop, 1, 2));
        await RunTicks(3);
        Assert.That(await Watch(20), Is.EquivalentTo(new[] { 5 }));
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Loop, null, 1));
        await RunTicks(3);
        Assert.That(await Watch(80), Is.SupersetOf(new[] { 2, 3 }));
    }

    [Test]
    public async Task ButtonsPlayLoops()
    {
        var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Kneel", Frames = { Moved(_torso, 0, 2) } };
        var flick = Loop("Flick", BodyRigWhen.Button, Moved(_tail, 0, 1, 800));
        flick.Play = BodyRigPlay.Once;
        await Wear(Array.Empty<string>(),
            pose,
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 1, 0)),
            Loop("[b]Wag", BodyRigWhen.Button, Moved(_tail, 2, 0), Moved(_tail, -2, 0)),
            flick);
        var comp = SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer);
        var known = comp.Actions.ToList();
        await Client.WaitAssertion(() =>
        {
            var names = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions.Select(a => CEntMan.GetComponent<MetaDataComponent>(a).EntityName);
            Assert.That(names, Is.EqualTo(new[] { "Kneel", "bWag", "Flick" }), "The loops' actions follow the poses'.");
        });

        async Task Use(int action)
        {
            await Client.WaitPost(() =>
            {
                var used = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[action];
                CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(used)));
            });
            await RunTicks(10);
        }

        void Toggled(params bool[] expected)
        {
            Assert.That(known.Select(action => SEntMan.GetComponent<InstantActionComponent>(action).Toggled), Is.EqualTo(expected));
            Assert.That(CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions.Select(a => CEntMan.GetComponent<InstantActionComponent>(a).Toggled), Is.EqualTo(expected));
        }

        Assert.That(await Watch(20), Is.EquivalentTo(new[] { 1 }));
        await Use(1);
        Toggled(false, true, false);
        Assert.That(await Watch(40), Is.EquivalentTo(new[] { 2, 3 }), "It wags in place of what always plays.");

        // A pose and walking leave it as it is.
        await Use(0);
        Toggled(true, true, false);
        Assert.That(await Watch(40), Is.EquivalentTo(new[] { 2, 3 }));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(10);
        Toggled(false, true, false);
        Assert.That(await Watch(30), Is.EquivalentTo(new[] { 2, 3 }));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(5);
        await Use(1);
        Toggled(false, false, false);
        Assert.That(await Watch(20), Is.EquivalentTo(new[] { 1 }));

        // One that ends by itself.
        await Use(2);
        Toggled(false, false, true);
        Assert.That(await Watch(5), Is.EquivalentTo(new[] { 4 }));
        await RunTicks(60);
        Toggled(false, false, false);
        Assert.That(await Watch(10), Is.EquivalentTo(new[] { 1 }));

        // A part plays one of its loops at a time, so the other's action goes out.
        await Use(1);
        await Use(2);
        Toggled(false, false, true);
        Assert.That(await Watch(5), Is.EquivalentTo(new[] { 4 }));
        await Use(1);
        Toggled(false, true, false);
        Assert.That(await Watch(40), Is.EquivalentTo(new[] { 2, 3 }));
        await Use(1);
        Toggled(false, false, false);

        // Death ends it.
        await Use(1);
        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Dead));
        await RunTicks(10);
        Toggled(false, false, false);
        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Alive));
        await RunTicks(10);

        // A body with the most poses and loops has an action for each.
        await Server.WaitAssertion(() =>
        {
            var rig = _rig.Clone();
            for (var i = 0; i < BodyRigRules.MaxPosesCap; i++)
            {
                rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = $"Pose {i}", Frames = { new BodyRigFrame() } });
            }

            for (var i = 0; i < BodyRigRules.MaxLoopsCap; i++)
            {
                rig.Animations.Add(Loop($"Loop {i}", BodyRigWhen.Button, new BodyRigFrame()));
            }

            SEntMan.System<BodyRigPoseSystem>().SetPoses(SPlayer, rig);
            var all = SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer);
            Assert.That(all.Actions, Has.Count.EqualTo(BodyRigRules.MaxPosesCap + BodyRigRules.MaxLoopsCap));
            for (var i = 0; i < all.Actions.Count; i++)
            {
                var action = SEntMan.GetComponent<InstantActionComponent>(all.Actions[i]);
                Assert.That((action.Event as BodyRigPoseActionEvent)?.Pose, Is.EqualTo(i));
                Assert.That(action.Icon, Is.Not.Null);
            }
        });
    }

    private static BodyRigAnimation Waits(BodyRigAnimation loop, int shortest, int longest)
    {
        (loop.ShortestWait, loop.LongestWait) = (shortest, longest);
        return loop;
    }

    /// <summary>The steps some looping parts show in each of some ticks.</summary>
    private async Task<List<int[]>> Record(int ticks, params int[] looped)
    {
        var steps = new List<int[]>();
        for (var i = 0; i < ticks; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => steps.Add(looped.Select(part => _bodies.StepOf(CPlayer, part)).ToArray()));
        }

        return steps;
    }

    /// <summary>How many ticks in a row each step was shown for, without the first and the last, which are cut short.</summary>
    private static List<(int Step, int Ticks)> Runs(IEnumerable<int> steps)
    {
        var runs = new List<(int Step, int Ticks)>();
        foreach (var step in steps)
        {
            if (runs.Count > 0 && runs[^1].Step == step)
                runs[^1] = (step, runs[^1].Ticks + 1);
            else
                runs.Add((step, 1));
        }

        return runs.Skip(1).SkipLast(1).ToList();
    }

    /// <summary>A loop with waits rests between its plays, each time for another time between the two it has.</summary>
    [Test]
    public async Task LoopsWaitBetweenPlays()
    {
        await Wear(Array.Empty<string>(), Waits(Loop("Twitch", BodyRigWhen.Always, Moved(_tail, 1, 0), Moved(_tail, 2, 0)), 200, 600));
        var runs = Runs((await Record(200, 0)).Select(steps => steps[0]));
        var rests = runs.Where(run => run.Step == 0).Select(run => run.Ticks).ToList();
        Assert.That(rests, Has.Count.GreaterThan(4), "It plays again and again.");
        Assert.That(rests, Is.All.InRange(5, 19), "It rests for 200 to 600 milliseconds.");
        Assert.That(rests.Distinct().Count(), Is.GreaterThan(1), "Not for the same time each time.");
        Assert.That(runs.Where(run => run.Step != 0).Select(run => run.Ticks), Is.All.InRange(2, 4), "Each frame shows for as long as it has.");
        for (var i = 1; i < runs.Count; i++)
        {
            Assert.That(runs[i].Step, Is.EqualTo((runs[i - 1].Step + 1) % 3), "The frames play in order, then it rests.");
        }

        // It waits before its first play too, up to the longest.
        await Wear(Array.Empty<string>(), Waits(Loop("Twitch", BodyRigWhen.Always, Moved(_tail, 1, 0)), 500, 500));
        var first = new List<int>();
        for (var i = 0; i < 8; i++)
        {
            await Client.WaitPost(() => _bodies.Stand(CPlayer));
            await RunTicks(2);
            await Client.WaitPost(() => _bodies.Idle(CPlayer));
            first.Add((await Record(18, 0)).FindIndex(steps => steps[0] == 1));
        }

        Assert.That(first, Is.All.GreaterThanOrEqualTo(0), "It plays within the longest wait.");
        Assert.That(first.Distinct().Count(), Is.GreaterThan(1), "The first wait is random.");
    }

    /// <summary>A loop for a body that stands rests on the way from one pose to another. One that always plays goes on.</summary>
    [Test]
    public async Task StandingLoopsWaitOnTheWay()
    {
        var pose = new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Bow", Play = BodyRigPlay.Hold, Frames = { Moved(_head, 0, 1, 500), Moved(_head, 0, 2, 500), Moved(_head, 0, 3, 500) } };
        await Wear(Array.Empty<string>(), pose, Loop("Sway", BodyRigWhen.Standing, Moved(_tail, 1, 0)), Loop("Breathe", BodyRigWhen.Always, Moved(_tail, 2, 0)));
        Assert.That(await Watch(5), Is.EquivalentTo(new[] { 1 }), "It stands.");
        await Client.WaitPost(() =>
        {
            var used = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[0];
            CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(used)));
        });
        await RunTicks(5);
        Assert.That(await Watch(15), Is.EquivalentTo(new[] { 2 }), "It is on its way.");
        await RunTicks(30);
        Assert.That(await Watch(5), Is.EquivalentTo(new[] { 1 }), "It is there, and stands in its pose.");
    }

    /// <summary>A loop with a button plays as soon as that is used, and waits between plays while it is on.</summary>
    [Test]
    public async Task ButtonLoopsWait()
    {
        async Task Use()
        {
            await Client.WaitPost(() =>
            {
                var used = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[0];
                CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(used)));
            });
            await RunTicks(5);
        }

        await Wear(Array.Empty<string>(), Waits(Loop("Wag", BodyRigWhen.Button, Moved(_tail, 1, 0, 3000)), 60000, 60000));
        await Use();
        Assert.That(await Watch(5), Is.EquivalentTo(new[] { 1 }), "It answers its button at once, however long it waits later.");
        await Use();

        await Wear(Array.Empty<string>(), Waits(Loop("Wag", BodyRigWhen.Button, Moved(_tail, 1, 0)), 100, 300));
        Assert.That(await Watch(20), Is.EquivalentTo(new[] { 0 }), "Its button is off.");
        await Use();
        var rests = Runs((await Record(90, 0)).Select(steps => steps[0])).Where(run => run.Step == 0).Select(run => run.Ticks).ToList();
        Assert.That(rests, Has.Count.GreaterThan(2), "It plays again and again.");
        Assert.That(rests, Is.All.InRange(2, 10), "It rests in between.");
        await Use();
        Assert.That(await Watch(20), Is.EquivalentTo(new[] { 0 }), "Its button is off again.");
    }

    /// <summary>A loop that follows another starts with each of its plays, runs its own frames and rests until the next.</summary>
    [Test]
    public async Task LoopsPlayWithOthers([Values] bool before)
    {
        // Something else that loops, on the head.
        var wisp = _rig.Parts.Count;
        var part = _rig.Parts[_tail].Clone();
        (part.Name, part.Kind, part.Parent) = ("Wisp", BodyRigKind.None, _head);
        _rig.Parts.Add(part);

        async Task<List<int[]>> Play(BodyRigWhen leads, BodyRigWhen follows, int ticks)
        {
            var glow = Waits(Loop("Glow", leads, Moved(_tail, 1, 0)), 300, 700);
            var rise = Loop("Rise", follows, Moved(wisp, 0, 1), Moved(wisp, 0, 2));
            rise.Part = wisp;
            rise.Follows = before ? 1 : 0;
            await Wear(Array.Empty<string>(), before ? new[] { rise, glow } : new[] { glow, rise });
            var parts = Array.Empty<int>();
            await Client.WaitAssertion(() =>
            {
                Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True, "It is drawn.");
                var roots = variant!.Baked.Looped.Select(looped => looped.Root).ToList();
                parts = new[] { roots.IndexOf(_tail), roots.IndexOf(wisp) };
            });
            Assert.That(parts, Is.All.GreaterThanOrEqualTo(0), "Both loop.");
            return await Record(ticks, parts);
        }

        var steps = await Play(BodyRigWhen.Always, BodyRigWhen.Standing, 150);
        var plays = 0;
        for (var i = 1; i < steps.Count; i++)
        {
            Assert.That(steps[i][1] == 1, Is.EqualTo(steps[i][0] == 1), $"Its first frame shows with the other's only one, as long as that is. Tick {i}.");
            if (steps[i][1] == 2 && steps[i - 1][1] != 2)
                Assert.That(steps[i - 1][1], Is.EqualTo(1), "Its second comes after its first, while the other rests.");

            if (steps[i][1] == 1 && steps[i - 1][1] != 1)
            {
                plays++;
                Assert.That(steps[i - 1][1], Is.Zero, "It had rested, too.");
            }
        }

        Assert.That(plays, Is.GreaterThan(3), "They stay together play after play.");
        Assert.That(steps.Select(step => step[1]), Does.Contain(2), "It has a frame more.");

        // One that doesn't show still leads.
        steps = await Play(BodyRigWhen.Moving, BodyRigWhen.Always, 90);
        Assert.That(steps.Select(step => step[0]), Is.All.Zero, "It is for walking.");
        var rests = Runs(steps.Select(step => step[1])).Where(run => run.Step == 0).Select(run => run.Ticks).ToList();
        Assert.That(rests, Has.Count.GreaterThan(1), "The other plays again and again.");
        Assert.That(rests, Is.All.InRange(5, 19), "It rests for the wait less its frame more.");

        // And one that follows only plays when it would by itself.
        steps = await Play(BodyRigWhen.Always, BodyRigWhen.Moving, 60);
        Assert.That(steps.Select(step => step[0]), Does.Contain(1), "It plays.");
        Assert.That(steps.Select(step => step[1]), Is.All.Zero, "The other is for walking.");
    }

    /// <summary>While a loop waits, another on the same part shows, and gives way as the first plays.</summary>
    [Test]
    public async Task WaitingLoopsLetOthersShow()
    {
        await Wear(Array.Empty<string>(),
            Waits(Loop("Twitch", BodyRigWhen.Standing, Moved(_tail, 1, 0)), 200, 400),
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 2, 0)));
        Assert.That(await Watch(60), Is.EquivalentTo(new[] { 1, 2 }), "One of a lower rank.");
        await Wear(Array.Empty<string>(),
            Waits(Loop("Twitch", BodyRigWhen.Always, Moved(_tail, 1, 0)), 200, 400),
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 2, 0)));
        Assert.That(await Watch(60), Is.EquivalentTo(new[] { 1, 2 }), "And one of the same.");
    }

    /// <summary>A frame that carries the tail along leaves it looping; one that changes it shows it as it is there.</summary>
    [Test]
    public async Task PosesCarryLoopsOrEndThem()
    {
        var changed = Moved(_tail, 0, 1);
        changed.Parts[0].Pixels = (byte[]) _rig.Parts[_tail].Pixels.Clone();
        await Wear(Array.Empty<string>(),
            new BodyRigAnimation { Frames = { Moved(_torso, 0, 3), changed } },
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 1, 0), Moved(_tail, -1, 0)));
        Vector2 offset = default;
        await Client.WaitPost(() => offset = Layer(Slice).Offset);

        // Played on a doll, so that the loops go on.
        var carried = false;
        var replaced = false;
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk));
        for (var i = 0; i < 90; i++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                if (_bodies.PoseOf(CPlayer) is not { } posed)
                    return;

                Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True);
                var layer = Layer(Slice);
                var step = _bodies.StepOf(CPlayer, 0);
                if (posed.Index == 0)
                {
                    carried = true;
                    Assert.That(step, Is.Not.Zero);
                    Assert.That(layer.ActualRsi, Is.SameAs(variant!.Body));
                    Assert.That((layer.Offset - offset - new Vector2(0, -3) / 32).Length(), Is.LessThan(0.001f));
                }
                else
                {
                    replaced = true;
                    Assert.That(step, Is.Zero);
                    Assert.That(layer.ActualRsi, Is.SameAs(posed.Body));
                    Assert.That((layer.Offset - offset).Length(), Is.LessThan(0.001f));
                }

                Assert.That(layer.State.ToString(), Is.EqualTo($"Behind-1-{step}"));
            });
        }

        Assert.That(carried && replaced, Is.True);
    }

    /// <summary>
    /// A looping part that a frame carries over the edge of the canvas isn't drawn there: it is cut while some of it sticks out, gone
    /// while all of it is off, and loops as before once it is back. So in a pose as in a walk, and for the wounds and markings on it.
    /// </summary>
    [Test]
    [TestCase(BodyRigTrigger.Pose)]
    [TestCase(BodyRigTrigger.Walk)]
    public async Task LoopsStayOnTheCanvas(BodyRigTrigger trigger)
    {
        // The tail is 2 pixels from the edge, and 6 wide.
        var (off, partly, inside) = (Moved(_tail, -_rig.Canvas, 0, 400), Moved(_tail, -4, 0, 400), Moved(_tail, 1, 0, 400));
        await Wear(new[] { Marking },
            new BodyRigAnimation { Trigger = trigger, Name = trigger == BodyRigTrigger.Pose ? "Edge" : "", Play = BodyRigPlay.Loop, Frames = { off, partly, inside } },
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 1, 0), Moved(_tail, -1, 0)));
        await Server.WaitPost(() =>
        {
            var wounds = SEntMan.EnsureComponent<BodyRigWoundsComponent>(SPlayer);
            wounds.Tiers = Enumerable.Repeat(3, _rig.Parts.Count * 2).Select(tier => (byte) tier).ToList();
            SEntMan.Dirty(SPlayer, wounds);
            SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).NextWoundUpdate = TimeSpan.MaxValue;
        });
        await RunTicks(5);
        var piece = CustomMarkingSystem.OnLoop(CustomMarkingSystem.LayerKey(0), 0);
        var wound = $"wg-body-rig-wound-{_tail}-0";
        var rests = new Dictionary<string, Vector2>();
        await Client.WaitPost(() =>
        {
            // Without what the loop moves them by.
            rests[Slice] = Layer(ClientBodyRigSystem.BodyKey).Offset;
            rests[wound] = Layer(ClientBodyRigSystem.BodyKey).Offset;
            rests[piece] = Layer(CustomMarkingSystem.LayerKey(0)).Offset;
            _bodies.ShowFrames(CPlayer, trigger);
        });
        var seen = new Dictionary<int, HashSet<int>>();
        var cuts = new HashSet<object>();
        for (var i = 0; i < 150; i++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                if (_bodies.PoseOf(CPlayer) is not { } posed)
                    return;

                Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True, "It is drawn.");
                var layer = Layer(Slice);
                var step = _bodies.StepOf(CPlayer, 0);
                if (!seen.TryGetValue(posed.Index, out var steps))
                    seen[posed.Index] = steps = new HashSet<int>();

                steps.Add(step);
                if (posed.Index == 2)
                {
                    Assert.That(layer.ActualRsi, Is.SameAs(variant!.Body), "It loops there.");
                    Assert.That((layer.Offset - rests[Slice] - new Vector2(1, 0) / 32).Length(), Is.LessThan(0.001f), "It is carried along.");
                    return;
                }

                Assert.That(layer.ActualRsi, Is.Not.SameAs(variant!.Body), "It isn't the whole of it.");
                foreach (var (key, rest) in rests)
                {
                    Assert.That((Layer(key).Offset - rest).Length(), Is.LessThan(0.001f), $"{key} is where nothing can stick out.");
                }

                if (layer.ActualRsi != posed.Body)
                    cuts.Add(layer.ActualRsi!);

                if (posed.Index == 0)
                    Assert.That(Layer(piece).Visible, Is.False, "Nothing of a marking is left.");
            });
        }

        Assert.That(seen.Keys, Is.EquivalentTo(new[] { 0, 1, 2 }), "All frames were shown.");
        Assert.That(seen[1], Is.SupersetOf(new[] { 1, 2 }), "It loops while it sticks out.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True, "It is drawn.");
            Assert.That(variant!.Cuts, Has.Count.EqualTo(2), "Each step has one picture for the frame it sticks out in.");
            Assert.That(cuts, Is.SubsetOf(variant.Cuts.Values.Select(cut => cut?.Body)), "They are what is shown.");
            foreach (var (key, cut) in variant.Cuts)
            {
                var shows = BodyRigLoops.Bounds(cut!.Frame.Get(_tail)!.Pixels!, _rig.Canvas, 0);
                var by = key.Step == 1 ? 1 : -1;
                Assert.That(shows, Is.EqualTo(new UIBox2i(0, 20, 4 + by, 24)), "It is cut at the edge.");
            }
        });
        await Client.WaitPost(() => _bodies.Stand(CPlayer));
    }

    /// <summary>
    /// Looping parts that a frame puts off the canvas altogether take no pictures there, however many they are. One that sticks out
    /// partly still has its own, but for a step that is off too: that isn't shown.
    /// </summary>
    [Test]
    public async Task PartsKeptOffTheCanvasTakeNoPictures()
    {
        const int kept = 4;
        var frame = Moved(_tail, -4, 0, 400);
        var loops = new List<BodyRigAnimation> { Loop("Dart", BodyRigWhen.Always, Moved(_tail, 1, 0), Moved(_tail, -6, 0)) };
        for (var i = 0; i < kept; i++)
        {
            var part = _rig.Parts.Count;
            var spare = _rig.Parts[_tail].Clone();
            (spare.Name, spare.Kind) = ($"Spare {i}", BodyRigKind.None);
            _rig.Parts.Add(spare);
            frame.Ensure(part).X = Enumerable.Repeat(-_rig.Canvas, BodyRigRules.Facings).ToArray();
            loops.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = spare.Name, Part = part, When = BodyRigWhen.Always, Frames = { Moved(part, 1, 0), Moved(part, 0, 1) } });
        }

        loops.Insert(0, new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Edge", Play = BodyRigPlay.Loop, Frames = { frame } });
        await Wear(Array.Empty<string>(), loops.ToArray());
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose));
        await RunTicks(5);
        var shown = new HashSet<(int, bool)>();
        for (var i = 0; i < 40; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => shown.Add((_bodies.StepOf(CPlayer, 0), Layer(Slice).Visible)));
        }

        Assert.That(shown, Is.EquivalentTo(new[] { (1, true), (2, false) }), "The step that is off isn't shown, and the other is.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True, "It is drawn.");
            Assert.That(variant!.Baked.Looped, Has.Count.EqualTo(kept + 1), "All of them loop.");
            Assert.That(variant.Cuts.Keys.Select(key => (key.Looped, key.Step)), Is.EqualTo(new[] { (0, 1) }), "Only what is cut has a picture.");
        });
        await Client.WaitPost(() => _bodies.Stand(CPlayer));
        await RunTicks(5);
        await Client.WaitAssertion(() => Assert.That(Layer(Slice).Visible, Is.True, "It is back."));
    }

    /// <summary>What lies on a looping part moves with it: things at its anchor and the part of a marking on it.</summary>
    [Test]
    public async Task ThingsOnLoopsMoveAlong()
    {
        var still = _rig.Parts[_tail].Pixels;
        await Wear(new[] { Marking },
            new BodyRigAnimation { Frames = { Moved(_torso, 0, 3) } },
            Loop("Sway", BodyRigWhen.Always, Moved(_tail, 2, 0, 400), Moved(_tail, -2, 0, 400)));

        // Skin markings are drawn over the body, and the tail is behind: only that of the tail no body hides has a piece.
        var key = CustomMarkingSystem.OnLoop(CustomMarkingSystem.LayerKey(0), 0);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HasLayer(CustomMarkingSystem.LayerKey(0)), Is.True);
            Assert.That(HasLayer(key), Is.True);
            Assert.That(Index(key), Is.GreaterThan(Index(CustomMarkingSystem.LayerKey(0))));
        });

        var pictures = new Dictionary<int, object>();
        object rest = default!;
        await Client.WaitPost(() => rest = Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!);
        for (var i = 0; i < 80; i++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                var step = _bodies.StepOf(CPlayer, 0);
                var picture = Layer(key).ActualRsi!;
                if (pictures.TryGetValue(step, out var known))
                    Assert.That(picture, Is.SameAs(known));

                pictures[step] = picture;
                Assert.That(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi, Is.SameAs(rest), "The rest of it stays.");
            });
        }

        Assert.That(pictures.Keys, Is.EquivalentTo(new[] { 1, 2 }));
        Assert.That(pictures[1], Is.Not.SameAs(pictures[2]));

        // Carried by a frame, the piece is moved and not made again.
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk));
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.PoseOf(CPlayer), Is.Not.Null);
            Assert.That(pictures.Values, Does.Contain(Layer(key).ActualRsi));
            Assert.That((Layer(key).Offset - new Vector2(0, -3) / 32).Length(), Is.LessThan(0.001f));
            Assert.That(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi, Is.Not.SameAs(rest));
        });

        // Loops that only draw the tail anew move nothing, so markings are of one piece.
        var blink = new BodyRigFrame { Time = 300, Parts = { new BodyRigFramePart { Part = _tail, Pixels = still } } };
        await Wear(new[] { Marking }, Loop("Blink", BodyRigWhen.Always, blink));
        await Client.WaitAssertion(() =>
        {
            Assert.That(HasLayer(CustomMarkingSystem.LayerKey(0)), Is.True);
            Assert.That(HasLayer(key), Is.False);
        });
    }

    /// <summary>Things worn on a looping part and its wounds move with it.</summary>
    [Test]
    public async Task AnchorsAndWoundsFollowLoops()
    {
        for (var part = 0; part < _rig.Parts.Count; part++)
        {
            if (BodyRigLoops.IsUnder(_rig, part, _head))
                _rig.Parts[part].WearAll(BodyRigWear.Under);
        }

        await Wear(Array.Empty<string>(),
            new BodyRigAnimation { Trigger = BodyRigTrigger.Loop, Name = "Nod", Part = _head, Frames = { Moved(_head, 2, 3, 300), Moved(_head, 0, 1, 300) } });
        await Server.WaitPost(() =>
        {
            var wounds = SEntMan.EnsureComponent<BodyRigWoundsComponent>(SPlayer);
            wounds.Tiers = Enumerable.Repeat(2, _rig.Parts.Count * 2).Select(tier => (byte) tier).ToList();
            SEntMan.Dirty(SPlayer, wounds);
            // Or the server sees that nothing is hurt.
            SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).NextWoundUpdate = TimeSpan.MaxValue;
        });
        await RunTicks(5);

        const string worn = "wg-test-hat";
        var still = Vector2.Zero;
        await Client.WaitPost(() =>
        {
            _sprites.LayerMapReserve((CPlayer, Sprite), worn);
            _bodies.Stand(CPlayer);
        });
        await RunTicks(3);
        await Client.WaitPost(() =>
        {
            _bodies.AnchorLayer(CPlayer, worn, BodyRigAnchorSlot.Hair);
            still = Layer(worn).Offset;
            _bodies.ShowFrames(CPlayer, BodyRigTrigger.Loop);
        });
        var wound = $"wg-body-rig-wound-{_head}-0";
        var body = Vector2.Zero;
        await Client.WaitPost(() => body = Layer(ClientBodyRigSystem.BodyKey).Offset);
        var seen = new HashSet<int>();
        for (var i = 0; i < 60; i++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() =>
            {
                var step = _bodies.StepOf(CPlayer, 0);
                seen.Add(step);
                var move = step switch { 1 => new Vector2(2, -3), 2 => new Vector2(0, -1), _ => Vector2.Zero } / 32;
                Assert.That((Layer(worn).Offset - still - move).Length(), Is.LessThan(0.001f), $"Step {step}");
                Assert.That((Layer(wound).Offset - body - move).Length(), Is.LessThan(0.001f), $"Step {step}");
                _bodies.TryGetTop((CPlayer, Sprite), ClientBodyRigSystem.BodyKey, out var top);
                Assert.That(Index(wound), Is.GreaterThan(top), "Wounds lie over every run of parts.");
                Assert.That(Index(ClientBodyRigSystem.BodyKey), Is.LessThan(top));
            });
        }

        Assert.That(seen, Is.SupersetOf(new[] { 1, 2 }));
    }

    /// <summary>
    /// Wounds stay on a part that a frame draws anew somewhere else: they are cut to its art there, in a pose and in a step
    /// of a loop, and are gone where nothing of it shows.
    /// </summary>
    [Test]
    public async Task WoundsStayOnRedrawnParts()
    {
        var clicks = Client.ResolveDependency<Content.Client.Clickable.IClickMapManager>();
        var low = new BodyRigFrame();
        low.Ensure(_torso).Pixels = BodyRigPose.Shift(_rig.Parts[_torso].Pixels, _rig.Canvas, Enumerable.Repeat(new Vector2i(3, 6), BodyRigRules.Facings).ToArray());
        // What a frame also says of the part's move is for what is on it.
        low.Ensure(_torso).Y = new[] { 9, 9, 9, 9 };
        var gone = new BodyRigFrame();
        gone.Ensure(_torso).Pixels = new byte[BodyRigRules.SheetBytes(_rig.Canvas)];
        gone.Ensure(_head).Y = new[] { 2, 2, 2, 2 };
        var wag = new BodyRigFrame { Time = 5000 };
        wag.Ensure(_tail).Pixels = BodyRigPose.Shift(_rig.Parts[_tail].Pixels, _rig.Canvas, Enumerable.Repeat(new Vector2i(0, -9), BodyRigRules.Facings).ToArray());
        await Wear(Array.Empty<string>(),
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Low", Play = BodyRigPlay.Hold, Frames = { low } },
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Gone", Play = BodyRigPlay.Hold, Frames = { gone } },
            Loop("Wag", BodyRigWhen.Button, wag));
        await Server.WaitPost(() =>
        {
            var wounds = SEntMan.EnsureComponent<BodyRigWoundsComponent>(SPlayer);
            wounds.Tiers = Enumerable.Repeat(3, _rig.Parts.Count * 2).Select(tier => (byte) tier).ToList();
            SEntMan.Dirty(SPlayer, wounds);
            SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).NextWoundUpdate = TimeSpan.MaxValue;
        });
        await RunTicks(5);

        // Where the wounds of a part are drawn on the canvas, by facing.
        async Task<HashSet<(int Facing, int X, int Y)>> Wounds(int part, int type)
        {
            var found = new HashSet<(int, int, int)>();
            await Client.WaitAssertion(() =>
            {
                var layer = Layer($"wg-body-rig-wound-{part}-{type}");
                var by = (layer.Offset - Layer(ClientBodyRigSystem.BodyKey).Offset) * 32;
                for (var i = 0; i < _rig.Canvas * _rig.Canvas * BodyRigRules.Facings; i++)
                {
                    var (f, x, y) = (i / (_rig.Canvas * _rig.Canvas), i % _rig.Canvas, i / _rig.Canvas % _rig.Canvas);
                    if (clicks.IsOpaque(layer.ActualRsi!, layer.State, (RsiDirection) f, 0, new Vector2i(x, y)))
                        found.Add((f, x + (int) MathF.Round(by.X), y - (int) MathF.Round(by.Y)));
                }
            });
            return found;
        }

        async Task Pose(int number)
        {
            await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0, number));
            await RunTicks(10);
        }

        // They are on the part's art, and the same marks are at the same places of it where both show.
        void Follow(HashSet<(int Facing, int X, int Y)> standing, HashSet<(int Facing, int X, int Y)> moved, byte[] art, int dx, int dy)
        {
            Assert.That(standing, Is.Not.Empty, "It is hurt.");
            Assert.That(moved, Is.Not.Empty, "The wounds still show.");
            Assert.That(moved.All(at => art[BodyRigRules.PixelIndex(_rig.Canvas, at.Facing, at.X, at.Y) + 3] > 0), Is.True, "They are on it.");
            Assert.That(moved.Count(at => standing.Contains((at.Facing, at.X - dx, at.Y - dy))), Is.GreaterThan(moved.Count / 2), "They went along with it.");
        }

        for (var type = 0; type < 2; type++)
        {
            await Client.WaitPost(() => _bodies.Stand(CPlayer));
            await RunTicks(10);
            var standing = await Wounds(_torso, type);
            await Pose(0);
            Follow(standing, await Wounds(_torso, type), low.Get(_torso)!.Pixels!, 3, 6);
            await Pose(1);
            Assert.That(await Wounds(_torso, type), Is.Empty, "Without a trunk there is nothing to be hurt.");
        }

        await Client.WaitPost(() => _bodies.Stand(CPlayer));
        await RunTicks(10);
        var tail = await Wounds(_tail, 1);
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Loop, 0, 0));
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(_bodies.StepOf(CPlayer, 0), Is.EqualTo(1), "It wags."));
        Follow(tail, await Wounds(_tail, 1), wag.Get(_tail)!.Pixels!, 0, -9);
    }

    /// <summary>Of the wounds on parts that a frame draws anew, a few are made each time the screen is drawn, until all are there.</summary>
    /// <param name="busy">Whether as many masks are made as may be, which has nothing to do with it.</param>
    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public async Task WoundsAreMadeAFewAtATime(bool busy)
    {
        var variant = await WearHurtAnew();
        var most = 0;
        await Make(busy ? 0 : 4);
        try
        {
            await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0));
            for (var i = 0; i < 40; i++)
            {
                var before = variant.FrameWounds.Count;
                await RunTicks(1);
                most = Math.Max(most, variant.FrameWounds.Count - before);
            }
        }
        finally
        {
            await Make(4);
        }

        Assert.That(most, Is.InRange(1, 5), "A few at a time.");
        await AllShow(variant);

        Task Make(int masks) => Client.WaitPost(() => typeof(ClientBodyRigSystem).GetField("_mostMade", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_bodies, masks));
    }

    /// <summary>A body that leaves sight before its wounds are made shows them once it is back.</summary>
    [Test]
    public async Task WoundsWaitOutOfSight()
    {
        var variant = await WearHurtAnew();
        var meta = CEntMan.System<MetaDataSystem>();
        // The client by itself: no word comes of somebody out of sight.
        await Client.WaitRunTicks(10);
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0));
        for (var i = 0; i < 40 && variant.FrameWounds.Count == 0; i++)
        {
            await Client.WaitRunTicks(1);
        }

        await Client.WaitPost(() => meta.AddFlag(CPlayer, MetaDataFlags.Detached));
        await Client.WaitRunTicks(2);
        var made = variant.FrameWounds.Count;
        await Client.WaitRunTicks(10);
        Assert.That(variant.FrameWounds, Has.Count.EqualTo(made).And.Count.LessThan(variant.WoundParts.Count * 2), "No more are made for one that nobody sees.");
        await Client.WaitPost(() => meta.RemoveFlag(CPlayer, MetaDataFlags.Detached));
        await RunTicks(40);
        await AllShow(variant);
    }

    /// <summary>Whether every wound of a body in a frame that draws all of it anew has its picture and shows it.</summary>
    private async Task AllShow(BodyRigVariant variant)
    {
        Assert.That(variant.FrameWounds, Has.Count.EqualTo(variant.WoundParts.Count * 2), "All are there.");
        await Client.WaitAssertion(() =>
        {
            foreach (var ((_, part, type), (art, _)) in variant.FrameWounds)
            {
                Assert.That(art, Is.Not.Null, $"Part {part} has a picture of its wound {type}.");
                var layer = Layer($"wg-body-rig-wound-{part}-{type}");
                Assert.That((layer.Visible, ReferenceEquals(layer.ActualRsi, art)), Is.EqualTo((true, true)), $"Part {part} shows its wound {type}.");
            }
        });
    }

    /// <summary>Has the player wear a body that is hurt everywhere, with a pose that draws all of it anew.</summary>
    private async Task<BodyRigVariant> WearHurtAnew()
    {
        var anew = new BodyRigFrame();
        for (var part = 0; part < _rig.Parts.Count; part++)
        {
            anew.Ensure(part).Pixels = BodyRigPose.Shift(_rig.Parts[part].Pixels, _rig.Canvas, Enumerable.Repeat(new Vector2i(1, 0), BodyRigRules.Facings).ToArray());
        }

        await Wear(Array.Empty<string>(), new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Anew", Play = BodyRigPlay.Hold, Frames = { anew } });
        await Server.WaitPost(() =>
        {
            var wounds = SEntMan.EnsureComponent<BodyRigWoundsComponent>(SPlayer);
            wounds.Tiers = Enumerable.Repeat(3, _rig.Parts.Count * 2).Select(tier => (byte) tier).ToList();
            SEntMan.Dirty(SPlayer, wounds);
            SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).NextWoundUpdate = TimeSpan.MaxValue;
        });
        await RunTicks(5);
        Assert.That(_bodies.TryGetWorn(CPlayer, out var variant), Is.True, "It is drawn.");
        return variant;
    }

    /// <summary>Brute wounds are drawn in the wearer's blood, which the server sends with them; burns keep their own colours.</summary>
    [Test]
    public async Task WoundsAreTheColourOfTheBlood()
    {
        await Wear(Array.Empty<string>());
        var green = Color.FromHex("#20C040");
        var blue = Color.FromHex("#3050E0");
        var torso = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso);

        // The server reads the profile's blood colour on its next look at the wounds.
        await Server.WaitPost(() =>
        {
            var blood = SEntMan.EnsureComponent<WGBloodColourComponent>(SPlayer);
            blood.Color = green;
            blood.Reagent = SEntMan.GetComponent<BloodstreamComponent>(SPlayer).BloodReagent;
            SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).NextWoundUpdate = TimeSpan.Zero;
        });
        await RunTicks(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<BodyRigWoundsComponent>(SPlayer).Blood, Is.EqualTo(green)));

        // Shown at their worst, and kept so, as nothing is hurt.
        async Task Wound(Color blood)
        {
            await Server.WaitPost(() =>
            {
                var wounds = SEntMan.GetComponent<BodyRigWoundsComponent>(SPlayer);
                wounds.Tiers = Enumerable.Repeat(3, _rig.Parts.Count * 2).Select(tier => (byte) tier).ToList();
                wounds.Blood = blood;
                SEntMan.Dirty(SPlayer, wounds);
                SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).NextWoundUpdate = TimeSpan.MaxValue;
            });
            await RunTicks(5);
        }

        await Wound(green);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Layer($"wg-body-rig-wound-{torso}-0").Color, Is.EqualTo(green), "Brute is drawn in the blood.");
            Assert.That(Layer($"wg-body-rig-wound-{torso}-1").Color, Is.EqualTo(Color.White), "Burns keep their colours.");
        });

        await Wound(blue);
        await Client.WaitAssertion(() => Assert.That(Layer($"wg-body-rig-wound-{torso}-0").Color, Is.EqualTo(blue)));
    }

    /// <summary>An item held is placed from where it is drawn, not from where the one before it was.</summary>
    [Test]
    public async Task HeldItemsStartAnew()
    {
        await Wear(Array.Empty<string>(), Loop("Sway", BodyRigWhen.Button, Moved(_tail, 0, 1)));
        await Client.WaitAssertion(() =>
        {
            const string key = "wg-test-inhand-left";
            Vector2 Hold(Vector2 drawn)
            {
                var index = _sprites.LayerMapReserve((CPlayer, Sprite), key);
                _sprites.LayerSetOffset((CPlayer, Sprite), index, drawn);
                CEntMan.EventBus.RaiseEvent(EventSource.Local, new HeldVisualsUpdatedEvent(CPlayer, new HashSet<string> { key }));
                var shown = Layer(key).Offset;
                _sprites.RemoveLayer((CPlayer, Sprite), key);
                return shown;
            }

            Assert.That(Hold(Vector2.One) - Vector2.One, Is.EqualTo(Vector2.Zero));
            Assert.That(Hold(Vector2.Zero), Is.EqualTo(Vector2.Zero));
        });
    }

    /// <summary>What other systems draw on a humanoid goes where the body has it, and is as it was once the body is off.</summary>
    [Test]
    public async Task OverlaysFollowTheBody()
    {
        const string placed = "wg-test-overlay";
        const string hidden = "wg-test-overlay-hidden";
        var drawn = new Vector2(0.25f, 0f);
        _rig.Anchors.RemoveAll(anchor => anchor.Slot == BodyRigAnchorSlot.Back);
        var back = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Back };
        Array.Fill(back.Y, -3);
        _rig.Anchors.Add(back);

        // Said before any body is worn, as by a system that knows nothing of one.
        await Client.WaitPost(() =>
        {
            foreach (var key in new[] { placed, hidden })
            {
                var index = _sprites.LayerMapReserve((CPlayer, Sprite), key);
                _sprites.LayerSetOffset((CPlayer, Sprite), index, drawn);
            }

            _bodies.FollowBody(CPlayer, placed, BodyRigAnchorSlot.Back);
            _bodies.FollowBody(CPlayer, hidden, null);
        });
        await Wear(Array.Empty<string>());

        void AssertPlaced()
        {
            Assert.That((Layer(placed).Offset - drawn).Length(), Is.EqualTo(3f / 32).Within(0.001f));
            Assert.That(Layer(placed).CopyToShaderParameters, Is.Null);
            Assert.That(Layer(hidden).CopyToShaderParameters, Is.Not.Null, "The layer a body doesn't draw is drawn.");
        }

        await Client.WaitAssertion(AssertPlaced);

        // Drawn anew, as on any change to the humanoid, it isn't moved a second time.
        await Client.WaitPost(() => _bodies.Refresh(CPlayer));
        await RunTicks(5);
        await Client.WaitAssertion(AssertPlaced);

        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, humanoid));
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_bodies.IsWorn(CPlayer), Is.False);
            Assert.That(Layer(placed).Offset, Is.EqualTo(drawn));
            Assert.That(Layer(hidden).CopyToShaderParameters, Is.Null);
        });
    }

    /// <summary>Clothing is refitted from what is drawn for humans, whatever the wearer's species has drawn for it.</summary>
    [Test]
    public async Task SpeciesClothingIsRefitted()
    {
        StudioBody.Resize(_rig, BodyRigRules.MaxCanvas);
        await Wear(Array.Empty<string>());
        foreach (var species in new[] { "vox", "human" })
        {
            await Client.WaitPost(() => typeof(InventoryComponent).GetProperty("SpeciesId")!.SetValue(CEntMan.GetComponent<InventoryComponent>(CPlayer), species));
            EntityUid vest = default;
            await Server.WaitAssertion(() =>
            {
                vest = SEntMan.SpawnAttachedTo("ClothingOuterArmorReflective", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, vest, "outerClothing", true, true), Is.True);
            });
            await RunTicks(10);
            await Client.WaitAssertion(() =>
            {
                var keys = CEntMan.GetComponent<InventorySlotsComponent>(CPlayer).VisualLayerKeys["outerClothing"];
                var key = keys.First(k => !k.EndsWith("-displacement"));
                var layer = Layer(key);
                Assert.That(keys.Contains($"{key}-displacement"), Is.True, species);
                Assert.That(layer.State.ToString(), Is.EqualTo("equipped-OUTERCLOTHING"), species);
                Assert.That(layer.Scale, Is.EqualTo(new Vector2(2, 2)), species);
            });
            await Server.WaitPost(() =>
            {
                SEntMan.System<InventorySystem>().TryUnequip(SPlayer, "outerClothing", true, true);
                SEntMan.DeleteEntity(vest);
            });
            await RunTicks(5);
        }
    }

    /// <summary>Clothing too large to be refitted loses its map and shader, and what is drawn over it keeps its own.</summary>
    [Test]
    public async Task LargeClothingLeavesOtherShaders()
    {
        StudioBody.Resize(_rig, BodyRigRules.MaxCanvas);
        await Wear(Array.Empty<string>());
        await Server.WaitAssertion(() =>
        {
            var vest = SEntMan.SpawnAttachedTo("ClothingOuterArmorReflective", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, vest, "outerClothing", true, true), Is.True);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            const string key = "wg-test-large";
            var body = Layer(ClientBodyRigSystem.BodyKey);
            foreach (var name in new[] { $"{key}-displacement", key, "wg-test-over" })
            {
                var index = _sprites.AddRsiLayer((CPlayer, Sprite), body.State, body.ActualRsi!);
                _sprites.LayerMapSet((CPlayer, Sprite), name, index);
                Sprite.LayerSetShader(index, "StencilDraw");
            }

            CEntMan.EventBus.RaiseEvent(EventSource.Local, new Content.Shared.Clothing.EquipmentVisualsUpdatedEvent(CPlayer, "outerClothing", new HashSet<string> { $"{key}-displacement", key }));
            Assert.That(HasLayer($"{key}-displacement"), Is.False);
            Assert.That(Layer(key).Shader, Is.Null);
            Assert.That(Layer("wg-test-over").Shader, Is.Not.Null, "Another layer's shader was taken.");
            _sprites.RemoveLayer((CPlayer, Sprite), key);
            _sprites.RemoveLayer((CPlayer, Sprite), "wg-test-over");
        });
    }

    /// <summary>Flames are refitted to the body, in each frame of its walk, and are as they were once it is gone.</summary>
    [Test]
    public async Task FlamesAreRefitted()
    {
        const string map = "wg-body-rig-fire";
        StudioBody.Resize(_rig, BodyRigRules.MaxCanvas);
        SpriteComponent.Layer Fire(Enum key)
        {
            Assert.That(_sprites.LayerMapTryGet((CPlayer, Sprite), key, out var index, false), Is.True);
            return (SpriteComponent.Layer) Sprite[index];
        }

        await Wear(Array.Empty<string>(), new BodyRigAnimation { Trigger = BodyRigTrigger.Walk, Frames = { Moved(_tail, 0, 1) } });
        await Client.WaitAssertion(() =>
        {
            foreach (var (key, mapKey) in new (Enum, string)[] { (FireVisualLayers.Fire, map), (FireUnderlayVisualLayers.Underlay, $"{map}-underlay") })
            {
                Assert.That(Fire(key).Scale, Is.EqualTo(new Vector2(2, 2)));
                Assert.That(Fire(key).Offset, Is.EqualTo(ClientBodyRigSystem.BodyOffset(_rig)));
                Assert.That(Fire(key).ShaderPrototype?.ToString(), Is.EqualTo("WGBodyRigFire"));
                Assert.That(Layer(mapKey).State.ToString(), Is.EqualTo(BodyRigVariant.FireState));
                Assert.That(Layer(mapKey).CopyToShaderParameters?.LayerKey, Is.EqualTo(key));
            }

            _sprites.LayerMapTryGet((CPlayer, Sprite), FireUnderlayVisualLayers.Underlay, out var underlay, false);
            _sprites.LayerMapTryGet((CPlayer, Sprite), ClientBodyRigSystem.BehindKey, out var behind, false);
            Assert.That(underlay, Is.LessThan(behind), "Flames behind a body are behind all of it.");
            _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk, 0);
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var posed = _bodies.PoseOf(CPlayer);
            Assert.That(posed?.Maps, Is.Not.Null);
            Assert.That(posed!.Drawn & BodyRigDrawn.Fire, Is.EqualTo(BodyRigDrawn.None), "Nothing burns, so there is no map for it.");
            Assert.That(Layer(map).ActualRsi, Is.Not.EqualTo(posed.Maps));
            Assert.That(Layer(map).ActualRsi!.TryGetState(BodyRigVariant.FireState, out _), Is.True);
            _sprites.LayerSetVisible((CPlayer, Sprite), FireVisualLayers.Fire, true);
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Layer(map).ActualRsi, Is.EqualTo(_bodies.PoseOf(CPlayer)!.Maps), "Once it does, there is, in the frame shown.");
            // Again, as after a limb is lost.
            _bodies.Refresh(CPlayer);
            Assert.That(Fire(FireVisualLayers.Fire).Scale, Is.EqualTo(new Vector2(2, 2)));
        });

        await Server.WaitPost(() => SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer))));
        await RunTicks(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HasLayer(map), Is.False);
            Assert.That(Fire(FireVisualLayers.Fire).Scale, Is.EqualTo(Vector2.One));
            Assert.That(Fire(FireVisualLayers.Fire).Offset, Is.EqualTo(Vector2.Zero));
            Assert.That(Fire(FireVisualLayers.Fire).ShaderPrototype?.ToString(), Is.EqualTo("unshaded"));
        });
    }

    /// <summary>A view of somebody who faces elsewhere has hair and items where they go in the facing it shows, and only there.</summary>
    [Test]
    public async Task ViewsTurnAnchors()
    {
        const string hair = "wg-test-view";
        _rig.Anchors.RemoveAll(anchor => anchor.Slot == BodyRigAnchorSlot.Hair);
        _rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hair, X = new[] { 1, 2, 3, 4 } });
        await Wear(Array.Empty<string>());
        await Client.WaitPost(() =>
        {
            var index = _sprites.LayerMapReserve((CPlayer, Sprite), hair);
            _sprites.LayerSetOffset((CPlayer, Sprite), index, Vector2.Zero);
            Assert.That(_bodies.AnchorLayer(CPlayer, hair, BodyRigAnchorSlot.Hair), Is.True);
            Sprite.EnableDirectionOverride = true;
            Sprite.DirectionOverride = Direction.West;
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            float X() => Layer(hair).Offset.X * 32;
            Assert.That(X(), Is.EqualTo(4).Within(0.01f));
            var before = _bodies.Turn(CPlayer, RsiDirection.South);
            Assert.That(before, Is.EqualTo(RsiDirection.West));
            Assert.That(X(), Is.EqualTo(1).Within(0.01f));
            Assert.That(_bodies.Turn(CPlayer, before), Is.EqualTo(RsiDirection.South));
            Assert.That(X(), Is.EqualTo(4).Within(0.01f));
            Assert.That(_bodies.Turn(CPlayer, before), Is.EqualTo(before), "It faces there already.");
            _sprites.RemoveLayer((CPlayer, Sprite), hair);
            Sprite.EnableDirectionOverride = false;
        });
    }

    /// <summary>What is held goes to where the body's hand is when the body comes, and back when it goes.</summary>
    [Test]
    public async Task HeldItemsFollowTheBody()
    {
        await Server.WaitAssertion(() =>
        {
            var tool = SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, tool, checkActionBlocker: false), Is.True);
        });
        await RunTicks(10);
        for (var shift = 1; shift < 3; shift++)
        {
            _rig.Anchors.RemoveAll(anchor => anchor.Slot == BodyRigAnchorSlot.Hand);
            for (var i = 0; i < _rig.Parts.Count; i++)
            {
                if (_rig.Parts[i].Kind != BodyRigKind.Hand)
                    continue;

                var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = i };
                Array.Fill(anchor.Y, -3 * shift);
                _rig.Anchors.Add(anchor);
            }

            await Wear(Array.Empty<string>());
            await Held(3f * shift / 32);
        }

        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, humanoid));
        });
        await RunTicks(20);
        await Held(0);

        async Task Held(float expected)
        {
            await Client.WaitAssertion(() =>
            {
                var keys = HeldLayers();
                foreach (var key in keys)
                {
                    Assert.That(Math.Abs(Layer(key).Offset.Y), Is.EqualTo(expected).Within(0.001f), key);
                }
            });
        }
    }

    /// <summary>
    /// Items are turned, moved and hidden as their anchors, the frame shown and the loop on their part have it, and are
    /// as they were when the body stands again.
    /// </summary>
    [Test]
    public async Task ItemsTurnInFrames()
    {
        const string hair = "wg-test-hair";
        _rig.Anchors.RemoveAll(anchor => anchor.Slot is BodyRigAnchorSlot.Hair or BodyRigAnchorSlot.Hand);
        var standing = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hair };
        Array.Fill(standing.Turn, 90);
        _rig.Anchors.Add(standing);
        var lie = Moved(_head, 0, 4);
        Array.Fill(lie.EnsureAnchor(BodyRigAnchorSlot.Hair).Turn, 30);
        Array.Fill(lie.EnsureAnchor(BodyRigAnchorSlot.Hair).X, 2);
        var hide = new BodyRigFrame();
        hide.EnsureAnchor(BodyRigAnchorSlot.Hair).Hidden = true;
        await Wear(Array.Empty<string>(),
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Lie", Frames = { lie } },
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Hide", Frames = { hide } });
        await Client.WaitAssertion(() =>
        {
            var body = Layer(ClientBodyRigSystem.BodyKey);
            var index = _sprites.AddRsiLayer((CPlayer, Sprite), body.State, body.ActualRsi!);
            _sprites.LayerMapSet((CPlayer, Sprite), hair, index);
            _sprites.LayerSetOffset((CPlayer, Sprite), index, new Vector2(0, 1));
            Assert.That(_bodies.AnchorLayer(CPlayer, hair, BodyRigAnchorSlot.Hair), Is.True);
        });

        // Its own offset turns along: what was above is to the right.
        await Sits(90, 1, 0, false);
        await Pose(0);
        var turned = -Angle.FromDegrees(120);
        var offset = turned.RotateVec(new Vector2(0, 1));
        await Sits(120, offset.X + 2f / 32, offset.Y - 4f / 32, false);
        await Pose(1);
        await Sits(90, 1, 0, true);
        await Client.WaitAssertion(() => Assert.That(Layer(hair).Visible, Is.True, "Whether it is visible is for others to say."));
        await Client.WaitPost(() => _bodies.Stand(CPlayer));
        await RunTicks(10);
        await Sits(90, 1, 0, false);
        await Client.WaitPost(() =>
        {
            _bodies.ReleaseLayer(CPlayer, hair);
            _sprites.RemoveLayer((CPlayer, Sprite), hair);
        });

        // A loop turns what its own part carries.
        _rig.Parts[_tail].Abilities = BodyRigAbility.Holds;
        _rig.Parts[_tail].Side = BodyRigSide.Right;
        foreach (var part in _rig.Parts.Where(part => part.Kind == BodyRigKind.Hand && part.Side == BodyRigSide.Right))
        {
            part.Kind = BodyRigKind.None;
        }

        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Loop, 0, 0));
        var sway = Moved(_tail, 1, 0);
        Array.Fill(sway.EnsureAnchor(BodyRigAnchorSlot.Hand, _tail).Turn, 40);
        _rig.Anchors.Add(new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = _tail });
        await Wear(Array.Empty<string>(), Loop("Sway", BodyRigWhen.Always, sway));
        await Server.WaitAssertion(() =>
        {
            var tool = SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, tool, "body_part_slot_tail", checkActionBlocker: false), Is.True);
        });
        await RunTicks(30);
        await Client.WaitAssertion(() =>
        {
            var keys = HeldLayers();
            Assert.That(keys.Select(key => Layer(key).Rotation.Degrees), Has.All.EqualTo(-40).Within(0.01));
        });

        async Task Pose(int number)
        {
            await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0, number));
            await RunTicks(10);
        }

        async Task Sits(int degrees, float x, float y, bool hidden)
        {
            await Client.WaitAssertion(() =>
            {
                var layer = Layer(hair);
                Assert.That(layer.Rotation.Degrees, Is.EqualTo(-degrees).Within(0.01));
                Assert.That(layer.Offset.X, Is.EqualTo(x).Within(0.001f));
                Assert.That(layer.Offset.Y, Is.EqualTo(y).Within(0.001f));
                Assert.That(_sprites.IsVisible(layer), Is.EqualTo(!hidden));
                Assert.That(() => _sprites.GetLocalBounds((CPlayer, Sprite)), Throws.Nothing);
            });
        }
    }

    /// <summary>In a frame that moves a part off the canvas, what is drawn on it is gone too, until it is back.</summary>
    [Test]
    public async Task MarkingsGoOffTheCanvas([Values] bool animated)
    {
        await Client.WaitPost(() => CustomMarkingResources.For(Client.ResolveDependency<IResourceCache>())
            .Store(animated ? OnTailAnimated : OnTail, Covering(animated ? 2 : 1, 2, 20, 2, 4).ToPng(), animated ? new[] { 400, 400 } : null));
        await Wear(new[] { animated ? OnTailAnimated : OnTail },
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Away", Frames = { Moved(_tail, -_rig.Canvas, 0) } });
        var key = CustomMarkingSystem.LayerKey(0);
        await Client.WaitAssertion(() => Assert.That(Layer(key).Visible, Is.True));
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0, 0));
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(Layer(key).Visible, Is.False, "It stays where the body stood."));
        await Client.WaitPost(() => _bodies.Stand(CPlayer));
        await RunTicks(10);
        await Client.WaitAssertion(() => Assert.That(Layer(key).Visible, Is.True));
    }

    /// <summary>The head is elsewhere in each pose, and so is what is drawn on it.</summary>
    [Test]
    public async Task MarkingsTellPosesApart()
    {
        await Wear(new[] { Marking },
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Nod", Frames = { Moved(_head, 0, 3) } },
            new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = "Tilt", Frames = { Moved(_head, 3, 0) } });
        var seen = new HashSet<object>();
        await Client.WaitPost(() => seen.Add(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!));
        for (var pose = 0; pose < 2; pose++)
        {
            await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Pose, 0, pose));
            await RunTicks(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(_bodies.PoseOf(CPlayer)?.Number, Is.EqualTo(pose));
                Assert.That(seen.Add(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!), Is.True);
            });
        }
    }

    /// <summary>A marking's own animation goes on while the body goes through its frames.</summary>
    [Test]
    public async Task AnimatedMarkingsKeepTheirTime()
    {
        await Wear(new[] { Animated }, new BodyRigAnimation { Frames = { Moved(_head, 0, 3), Moved(_head, 0, 2) } });
        var frames = new HashSet<int>();
        var pictures = new HashSet<object>();
        await Client.WaitPost(() => _bodies.ShowFrames(CPlayer, BodyRigTrigger.Walk));
        for (var i = 0; i < 90; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                // Only sprites that are seen are animated, and nothing is in a headless client.
                _sprites.ForceUpdate(CPlayer);
                frames.Add(Layer(CustomMarkingSystem.LayerKey(0)).AnimationFrame);
                pictures.Add(Layer(CustomMarkingSystem.LayerKey(0)).ActualRsi!);
            });
        }

        Assert.That(pictures, Has.Count.GreaterThan(1), "The body's frames change the picture, faster than the marking's go by.");
        Assert.That(frames, Is.EquivalentTo(new[] { 0, 1 }));
    }
}
