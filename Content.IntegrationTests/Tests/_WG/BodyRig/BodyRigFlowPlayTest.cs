using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.BodyRig;
using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>A body goes from pose to pose without a jump, whatever is pressed, and its feet keep pace with the ground.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigFlowPlayTest : InteractionTest
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private const int Rear = 0;
    private const int Lie = 1;
    private const int Roll = 2;
    private const int Shake = 3;

    /// <summary>The frames of each pose, how many pixels its walk and its run go in a round, and how many frames those have.</summary>
    private const int Count = 4;

    private const int WalkStride = 40;
    private const int RunStride = 64;

    private static readonly int Runs = BodyRigData.WalkOf(-1, BodyRigGait.Run);

    protected override string PlayerPrototype => "MobHuman";

    private BodyRigData _rig = default!;
    private ClientBodyRigSystem _bodies = default!;

    public override async Task Setup()
    {
        await base.Setup();
        _bodies = CEntMan.System<ClientBodyRigSystem>();
        await Client.WaitPost(() => _rig = _bodies.Template("Human", Sex.Male)!.Clone());
        var head = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Head);
        var leg = _rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Leg);
        foreach (var (name, from, play, stays) in new[]
                 {
                     ("Rear Up", -1, BodyRigPlay.Hold, true), ("Lie Down", -1, BodyRigPlay.Hold, false), ("Roll Over", Lie, BodyRigPlay.Hold, false), ("Shake", Lie, BodyRigPlay.Once, false),
                 })
        {
            _rig.Animations.Add(new BodyRigAnimation { Trigger = BodyRigTrigger.Pose, Name = name, From = from, Play = play, Stays = stays, Frames = Frames(head, 120) });
        }

        _rig.Animations.Add(new BodyRigAnimation { Stride = WalkStride, Frames = Frames(leg, 100) });
        _rig.Animations.Add(new BodyRigAnimation { Stride = RunStride, Gait = BodyRigGait.Run, Frames = Frames(leg, 70) });
        Assert.That(BodyRigRules.Validate(_rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var hash = ServerBodyRigSystem.Hash(_rig);
        await Client.WaitPost(() => _bodies.Remember(hash, _rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, _rig);
        });
        await AddGravity();
        // In a vacuum it gets cold, and the cold slows a run to a walk.
        await AddAtmosphere();
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(_bodies.IsWorn(CPlayer), Is.True, "It is worn."));

        static List<BodyRigFrame> Frames(int part, int time)
        {
            return Enumerable.Range(1, Count).Select(x => new BodyRigFrame { Time = time, Parts = { new BodyRigFramePart { Part = part, X = new[] { x, x, x, x } } } }).ToList();
        }
    }

    /// <summary>What the body shows: which animation and which of its frames, or null while it stands.</summary>
    private (BodyRigTrigger Trigger, int Number, int Index)? Shown => _bodies.PoseOf(CPlayer) is { } posed ? (posed.Trigger, posed.Number, posed.Index) : null;

    private static (BodyRigTrigger, int, int)? In(int pose, int frame) => (BodyRigTrigger.Pose, pose, frame);

    private async Task Press(int pose)
    {
        await Client.WaitPost(() =>
        {
            var action = CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Actions[pose];
            CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(CEntMan.GetNetEntity(action)));
        });
    }

    /// <summary>What the body shows over some ticks, each only once it changes.</summary>
    private async Task<List<(BodyRigTrigger Trigger, int Number, int Index)?>> Watch(int ticks)
    {
        var seen = new List<(BodyRigTrigger Trigger, int Number, int Index)?>();
        for (var i = 0; i < ticks; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                if (seen.Count == 0 || seen[^1] != Shown)
                    seen.Add(Shown);
            });
        }

        return seen;
    }

    private async Task Pave()
    {
        for (var x = 1; x <= 30; x++)
        {
            await SetTile(Plating, new NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + new Vector2(x, 0)), MapData.Grid);
        }
    }

    private void Both(int pose, string why)
    {
        Assert.That(SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer).Pose, Is.EqualTo(pose), why);
        Assert.That(CEntMan.GetComponent<BodyRigPosesComponent>(CPlayer).Pose, Is.EqualTo(pose), why);
    }

    /// <summary>Whether two frames come one after the other on some way.</summary>
    private bool Meet((BodyRigTrigger Trigger, int Number, int Index)? a, (BodyRigTrigger Trigger, int Number, int Index)? b)
    {
        return a == b || a?.Number == b?.Number && Math.Abs(a!.Value.Index - b!.Value.Index) == 1 || Follows(a, b) || Follows(b, a);

        bool Follows((BodyRigTrigger Trigger, int Number, int Index)? child, (BodyRigTrigger Trigger, int Number, int Index)? parent)
        {
            if (child is not { } on || on.Index != 0 && !(on.Number == Shake && on.Index == Count - 1))
                return false;

            var from = _rig.Animation(BodyRigTrigger.Pose, on.Number)!.From;
            return from < 0 ? parent == null : parent is { } before && before.Number == from && before.Index == Count - 1;
        }
    }

    /// <summary>One button leads into a pose and back out of it, through all that is between, and nothing is left out though no frame was made before.</summary>
    [Test]
    public async Task ButtonsLeadThereAndBack()
    {
        var into = new[] { null, In(Rear, 0), In(Rear, 1), In(Rear, 2), In(Rear, 3) };
        await Press(Rear);
        Assert.That(await Watch(60), Is.EqualTo(into).Or.EqualTo(into.Skip(1)), "It rears up.");
        Both(Rear, "It is held.");
        await Press(Rear);
        Assert.That(await Watch(60), Is.EqualTo(Enumerable.Reverse(into)).Or.EqualTo(Enumerable.Reverse(into).Skip(1)), "And comes down again.");
        Both(-1, "It stands.");

        await Press(Roll);
        var down = Enumerable.Range(0, Count).Select(i => In(Lie, i)).Concat(Enumerable.Range(0, Count).Select(i => In(Roll, i))).ToList();
        Assert.That((await Watch(80)).SkipWhile(shown => shown == null), Is.EqualTo(down), "It lies down first.");
        await Press(Rear);
        var up = Enumerable.Reverse(down).Append(null).Concat(into.Skip(1)).ToList();
        Assert.That(await Watch(100), Is.EqualTo(up).Or.EqualTo(up.Skip(1)), "It gets up, stands and rears up.");
        Both(Rear, "It is there.");

        // One that ends does so where it started.
        await Press(Shake);
        await Watch(100);
        Assert.That(Shown, Is.EqualTo(In(Lie, Count - 1)), "It lies there.");
        Both(Lie, "It goes from there.");
    }

    /// <summary>However often and whenever buttons are pressed, it goes on from the frame it shows, and ends up where both sides say.</summary>
    [Test]
    public async Task PressesNeverJump()
    {
        var random = new Random(99);
        // Those made on the way there are shown late, and none is left out for it.
        var before = Shown;
        for (var press = 0; press < 40; press++)
        {
            await Press(random.Next(4));
            if (press % 5 == 0)
                await Press(random.Next(4));

            foreach (var shown in await Watch(random.Next(1, 14)))
            {
                Assert.That(Meet(before, shown), Is.True, $"After press {press}: from {before} to {shown}.");
                before = shown;
            }
        }

        await Watch(120);
        var goal = SEntMan.GetComponent<BodyRigPosesComponent>(SPlayer).Pose;
        Both(goal, "Both sides agree.");
        Assert.That(Shown, Is.EqualTo(goal < 0 ? null : In(goal, Count - 1)), "It is there.");
    }

    /// <summary>Moving leads out of what isn't kept, soon, and the walk begins once it is up. What is kept is kept.</summary>
    [Test]
    public async Task MovingGetsUpFirst()
    {
        await Pave();
        await Press(Roll);
        await Watch(80);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        // A quarter of a second, and a little for the word to go around.
        var seen = await Watch(12);
        Both(-1, "It goes.");
        var walks = seen.FindIndex(shown => shown?.Trigger == BodyRigTrigger.Walk);
        Assert.That(walks, Is.GreaterThan(1), $"It walks soon, but gets up first: {string.Join(", ", seen)}.");
        Assert.That(seen.Take(walks).Select(shown => shown?.Number ?? -1), Is.Ordered.Descending, "Off its back and off its belly.");
        Assert.That(seen.Skip(walks), Has.All.Matches<(BodyRigTrigger Trigger, int Number, int Index)?>(shown => shown?.Trigger == BodyRigTrigger.Walk), "Then it walks on.");

        // On the move it doesn't lie down.
        await Press(Lie);
        await Watch(5);
        Both(-1, "It would slide on its belly.");
        await Press(Rear);
        Assert.That((await Watch(15))[^1], Is.EqualTo(In(Rear, Count - 1)), "It can do this.");
        Both(Rear, "It is kept.");
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await Watch(5);
        Both(Rear, "It is kept still.");
    }

    /// <summary>One that falls is out of its pose at once, on the way too.</summary>
    [Test]
    public async Task FallingEndsAllAtOnce([Values(5, 60)] int after)
    {
        await Press(Roll);
        await Watch(after);
        Assert.That(Shown, Is.Not.Null, "It is on its way or there.");
        await Server.WaitPost(() => SEntMan.System<StandingStateSystem>().Down(SPlayer));
        await RunTicks(4);
        Assert.That(Shown, Is.Null, "It has nothing left to get up from.");
        Both(-1, "It fell.");
    }

    /// <summary>A walk with a stride shows as much of itself as the body went, at any speed, and stands still where that can't go on.</summary>
    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public async Task FeetKeepPaceWithTheGround(bool slowly)
    {
        await Pave();
        var stride = slowly ? WalkStride : RunStride;
        var number = slowly ? 0 : Runs;
        await SetKey(EngineKeyFunctions.Walk, slowly ? BoundKeyState.Down : BoundKeyState.Up);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(30);

        Vector2 Place() => CEntMan.GetComponent<TransformComponent>(CPlayer).LocalPosition;
        var (start, steps, last) = (Place(), 0, Shown);
        Assert.That(last?.Number, Is.EqualTo(number), "It goes at its gait.");
        for (var i = 0; i < 40; i++)
        {
            await RunTicks(1);
            Assert.That((Shown?.Trigger, Shown?.Number), Is.EqualTo(((BodyRigTrigger?) BodyRigTrigger.Walk, (int?) number)), "It goes on.");
            steps += (Shown!.Value.Index - last!.Value.Index + Count) % Count;
            last = Shown;
            var covered = (Place() - start).Length() * 32 * Count / stride;
            Assert.That(steps, Is.EqualTo(covered).Within(1.5f), $"After {i} ticks it made as many steps as the ground takes.");
        }

        Assert.That(steps, Is.GreaterThan(Count), "It went a good way.");

        // Put elsewhere it made no steps.
        await Server.WaitPost(() =>
        {
            var xform = SEntMan.System<SharedTransformSystem>();
            xform.SetLocalPosition(SPlayer, SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition - new Vector2(3, 0));
        });
        last = Shown;
        await RunTicks(1);
        Assert.That((Shown!.Value.Index - last!.Value.Index + Count) % Count, Is.LessThanOrEqualTo(1), "It was put there.");

        // Against a wall it gets nowhere.
        await Server.WaitPost(() => SEntMan.SpawnAtPosition("WallSolid", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates.Offset(new Vector2(3, 0))));
        await RunTicks(60);
        var (stuck, frame) = (Place(), Shown?.Index);
        await RunTicks(20);
        Assert.That((Place() - stuck).Length(), Is.LessThan(0.01f), "It is stopped.");
        Assert.That((Shown?.Trigger, Shown?.Index), Is.EqualTo(((BodyRigTrigger?) BodyRigTrigger.Walk, frame)), "Its feet stay where they are.");
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Up);
        await RunTicks(5);
        Assert.That(Shown, Is.Null, "It stands.");
    }

    /// <summary>One that goes backwards steps backwards, and sideways as ever.</summary>
    [Test]
    [TestCase(Direction.West, -1)]
    [TestCase(Direction.North, 1)]
    [TestCase(Direction.East, 1)]
    public async Task BackwardsIsBackwards(Direction faces, int way)
    {
        await Pave();
        await Server.WaitPost(() => Turn(SEntMan, SPlayer));
        await Client.WaitPost(() => Turn(CEntMan, CPlayer));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(30);
        var (last, forwards, backwards) = (Shown, 0, 0);
        for (var i = 0; i < 40; i++)
        {
            await RunTicks(1);
            var step = (Shown!.Value.Index - last!.Value.Index + Count) % Count;
            forwards += step == 1 ? 1 : 0;
            backwards += step == Count - 1 ? 1 : 0;
            last = Shown;
        }

        Assert.That(CEntMan.GetComponent<TransformComponent>(CPlayer).LocalRotation.GetCardinalDir(), Is.EqualTo(faces), "It faces there still.");
        Assert.That((forwards > Count, backwards > Count), Is.EqualTo((way > 0, way < 0)), $"{forwards} steps on and {backwards} back.");
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);

        void Turn(IEntityManager entMan, EntityUid uid)
        {
            entMan.EnsureComponent<NoRotateOnMoveComponent>(uid);
            entMan.System<SharedTransformSystem>().SetLocalRotation(uid, faces.ToAngle());
        }
    }

    /// <summary>One that turns round and goes the other way steps on, though it is drawn while it still turns.</summary>
    [Test]
    public async Task TurningRoundIsNoStepBack()
    {
        await Pave();
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(40);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(30);
        Assert.That(Shown, Is.Null, "It stands, or it would slide backwards for a moment.");
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Down);
        var transforms = CEntMan.System<TransformSystem>();
        var (round, back) = (0.0, 0.0);
        await Client.WaitPost(() => round = Round());
        for (var i = 0; i < 20; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                // The screen is drawn several times a tick.
                var (remainder, simulates) = (CTiming.TickRemainder, CTiming.InSimulation);
                CTiming.InSimulation = false;
                for (var part = 1; part < 4; part++)
                {
                    CTiming.TickRemainder = CTiming.TickPeriod * (part / 4.0);
                    transforms.FrameUpdate(0.008f);
                    _bodies.FrameUpdate(0.008f);
                    var now = Round();
                    // The shorter way round, as a round ends where the next begins.
                    back = Math.Min(back, now - round - Math.Round(now - round));
                    round = now;
                }

                (CTiming.TickRemainder, CTiming.InSimulation) = (remainder, simulates);
            });
        }

        Assert.That(CEntMan.GetComponent<TransformComponent>(CPlayer).LocalRotation.GetCardinalDir(), Is.EqualTo(Direction.West), "It went the other way.");
        Assert.That(back, Is.GreaterThan(-0.001), "It took no step back.");
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Up);

    }

    /// <summary>One that the server keeps pulling back a little goes on at its gait, and its feet no faster than it gets on.</summary>
    [Test]
    public async Task CorrectionsAreNoSteps([Values] bool slowly)
    {
        await Pave();
        await SetKey(EngineKeyFunctions.Walk, slowly ? BoundKeyState.Down : BoundKeyState.Up);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(30);
        await Client.WaitAssertion(() =>
        {
            var xforms = CEntMan.System<SharedTransformSystem>();
            var xform = CEntMan.GetComponent<TransformComponent>(CPlayer);
            var (round, back, steps) = (Round(), 0.0, 0.0);
            var start = xform.LocalPosition;
            for (var i = 0; i < 200; i++)
            {
                // A tick's way in four draws, and back by most of it with the next.
                xforms.SetLocalPositionNoLerp(CPlayer, xform.LocalPosition + new Vector2(i % 5 == 4 ? -0.12f : 0.05f, 0), xform);
                // Once the screen hangs.
                _bodies.FrameUpdate(i == 100 ? 0.3f : 0.007f);
                Assert.That(Shown?.Number, Is.EqualTo(slowly ? 0 : Runs), $"It goes as it did, drawn {i} times.");
                var gone = Round() - round - Math.Round(Round() - round);
                (back, steps, round) = (Math.Min(back, gone), steps + gone, Round());
            }

            Assert.That(back, Is.GreaterThan(-0.001), "It took no step back.");
            Assert.That(steps, Is.EqualTo((xform.LocalPosition - start).Length() * 32 / (slowly ? WalkStride : RunStride)).Within(0.15), "It made the steps that the ground takes.");
        });
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Up);
    }

    /// <summary>How much of a round of its walk the body has done.</summary>
    private double Round()
    {
        var worn = ((IDictionary) typeof(ClientBodyRigSystem).GetField("_worn", Private)!.GetValue(_bodies)!)[CPlayer]!;
        var flow = worn.GetType().GetField("Flow")!.GetValue(worn)!;
        return (double) flow.GetType().GetField("Round")!.GetValue(flow)!;
    }

    /// <summary>The frames to be made ahead are all of the player's own body, each once: its way first, and the walks before other poses.</summary>
    [Test]
    public async Task WhatComesFirstIsMadeFirst()
    {
        await Client.WaitAssertion(() =>
        {
            var frames = Ahead();
            Assert.That(frames, Is.Unique, "Each once.");
            Assert.That(frames, Has.Count.EqualTo(Count * _rig.Animations.Count), "All of them.");
            Assert.That(frames.Take(Count * 2).Select(posed => posed.Trigger), Is.All.EqualTo(BodyRigTrigger.Walk), "It may go at any moment.");
        });
        await Press(Roll);
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var shown = Shown!.Value.Index;
            var way = Enumerable.Range(shown, Count - shown).Select(i => (Lie, i)).Concat(Enumerable.Range(0, Count).Select(i => (Roll, i)));
            Assert.That(Ahead().Take(Count * 2 - shown).Select(posed => (posed.Number, posed.Index)), Is.EqualTo(way), "What is left of the way.");
        });

        List<Content.Client._WG.BodyRig.BodyRigPosed> Ahead()
        {
            var worn = ((IDictionary) typeof(ClientBodyRigSystem).GetField("_worn", Private)!.GetValue(_bodies)!)[CPlayer];
            return ((IEnumerable<Content.Client._WG.BodyRig.BodyRigPosed>) typeof(ClientBodyRigSystem).GetMethod("Ahead", Private)!.Invoke(_bodies, new object[] { CPlayer, worn })!).ToList();
        }
    }
}
