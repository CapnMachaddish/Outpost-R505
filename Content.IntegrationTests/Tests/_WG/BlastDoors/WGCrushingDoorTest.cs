#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.BlastDoors;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Doors.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.BlastDoors;

/// <summary>Blast doors crush the living, wait for anything else, and keep trying until shut or told to open.</summary>
[TestFixture]
[TestOf(typeof(WGCrushingDoorRetrySystem))]
public sealed class WGCrushingDoorTest
{
    private const string Close = "Close";
    private const string Open = "Open";
    private const string Toggle = "Toggle";

    private sealed class Rig
    {
        public required TestPair Pair;
        public required TestMapData Map;
        public EntityUid Door;
        public EntityUid Blocker;
        public DoorComponent DoorComp = default!;

        public IEntityManager EntMan => Pair.Server.EntMan;

        public EntityCoordinates At(int x) => new(Map.Grid.Owner, new Vector2(x + 0.5f, 0.5f));

        public bool Crushing => DoorComp.CurrentlyCrushing.Count > 0;

        public Task Signal(string port) => Pair.Server.WaitPost(() =>
        {
            var ev = new SignalReceivedEvent(port);
            EntMan.EventBus.RaiseLocalEvent(Door, ref ev);
        });

        public Task MoveAway() => Pair.Server.WaitPost(() =>
            EntMan.System<SharedTransformSystem>().SetCoordinates(Blocker, At(6)));

        public async Task Until(Func<bool> done, string failure)
        {
            await PoolManager.WaitUntil(Pair.Server, done, maxTicks: 900);
            await Pair.Server.WaitAssertion(() => Assert.That(done(), Is.True, failure));
        }
    }

    private static async Task<Rig> Setup(TestPair pair, string door, string blocker)
    {
        var rig = new Rig { Pair = pair, Map = await pair.CreateTestMap() };
        await pair.Server.WaitAssertion(() =>
        {
            var maps = rig.EntMan.System<SharedMapSystem>();
            for (var x = 0; x < 8; x++)
                maps.SetTile(rig.Map.Grid.Owner, rig.Map.Grid.Comp, new Vector2i(x, 0), rig.Map.Tile.Tile);

            rig.Door = rig.EntMan.SpawnAttachedTo(door, rig.At(1));
            rig.DoorComp = rig.EntMan.GetComponent<DoorComponent>(rig.Door);
            rig.Blocker = rig.EntMan.SpawnAttachedTo(blocker, rig.At(1));
            Assert.That(rig.DoorComp.State, Is.EqualTo(DoorState.Open), "Precondition: the door starts open.");
        });
        await pair.Server.WaitRunTicks(5);
        return rig;
    }

    private static async Task Return(Rig rig)
    {
        await rig.Pair.Server.WaitPost(() =>
        {
            foreach (var uid in new[] { rig.Door, rig.Blocker })
            {
                if (!rig.EntMan.Deleted(uid))
                    rig.EntMan.DeleteEntity(uid);
            }
        });
        await rig.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task CrushesSpacedOutUntilShut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, "BlastDoorOpen", "MobHuman");
        var timing = pair.Server.ResolveDependency<IGameTiming>();

        await rig.Signal(Close);
        await rig.Until(() => rig.Crushing, "The door didn't close on someone in its way.");
        var first = timing.CurTime;
        await rig.Until(() => !rig.Crushing, "The door never let go.");
        await rig.Until(() => rig.Crushing, "The door didn't try again.");
        Assert.That((timing.CurTime - first).TotalSeconds, Is.GreaterThan(2).And.LessThan(4), "The crushes are badly spaced.");

        await rig.MoveAway();
        await rig.Until(() => rig.DoorComp.State == DoorState.Closed, "The door didn't shut once the way was clear.");
        await Return(rig);
    }

    [TestCase(Open)]
    [TestCase(Toggle)]
    public async Task ToldToOpenItStaysOpen(string port)
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, "BlastDoorOpen", "MobHuman");

        await rig.Signal(Close);
        await rig.Until(() => rig.Crushing, "The door didn't close on someone in its way.");
        await rig.Signal(port);
        await rig.Until(() => rig.DoorComp.State == DoorState.Open, "The door didn't open again.");
        await pair.Server.WaitRunTicks(pair.SecondsToTicks(4f));
        await pair.Server.WaitAssertion(() =>
            Assert.That(rig.DoorComp.State, Is.EqualTo(DoorState.Open), $"The door went on closing after {port}."));
        await Return(rig);
    }

    [Test]
    public async Task WaitsForACrate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, "BlastDoorOpen", "CrateGenericSteel");

        await rig.Signal(Close);
        for (var i = 0; i < 6; i++)
        {
            await pair.Server.WaitRunTicks(pair.SecondsToTicks(0.5f));
            await pair.Server.WaitAssertion(() => Assert.That(rig.Crushing, Is.False, "The door crushed a crate."));
        }

        await rig.MoveAway();
        await rig.Until(() => rig.DoorComp.State == DoorState.Closed, "The door gave up on a crate that has since gone.");
        await Return(rig);
    }

    [Test]
    public async Task ShuttersStillRefuse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var rig = await Setup(pair, "ShuttersNormalOpen", "MobHuman");

        await rig.Signal(Close);
        await pair.Server.WaitRunTicks(pair.SecondsToTicks(3f));
        await pair.Server.WaitAssertion(() =>
            Assert.That(rig.DoorComp.State, Is.EqualTo(DoorState.Open), "A shutter closed on someone."));
        await Return(rig);
    }
}
