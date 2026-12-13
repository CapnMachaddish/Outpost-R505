#nullable enable
using Content.IntegrationTests.Tests._WG.BloodChemistry;
using Content.Server._WG.Activity;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.MeridianTraits;

/// <summary>
/// A hemophage's hunger: the tumor uses more blood the harder the body works, and Master of the House only brings a
/// starving pool back up to one bloodstream.
/// </summary>
[TestFixture]
[TestOf(typeof(WGHemophageSystem))]
public sealed class HemophageHungerTest
{
    /// <summary>Long enough for a held burst to raise the smoothed activity most of the way to 1.</summary>
    private const int DrainSeconds = 60;

    /// <summary>Seconds Master of the House is left on: about 1.3u of regeneration.</summary>
    private const int MasterSeconds = 10;

    /// <summary>A starving pool: below one bloodstream, above Wolfmed's downed line.</summary>
    private const float Starving = 270f;

    /// <summary>A hemophage kept at full exertion uses more blood over a minute than one standing idle beside it.</summary>
    [Test]
    public async Task DrainFollowsActivityTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var activity = entMan.System<WGActivitySystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid idle = default, busy = default;
        await server.WaitPost(() =>
        {
            idle = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            busy = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
        });

        await pair.RunSeconds(2);

        FixedPoint2 idleBefore = default, busyBefore = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGActivityComponent>(idle), "A hemophage should be tracked for activity.");
            idleBefore = hemophages.TotalBlood(HemophageKit.Full(entMan, idle));
            busyBefore = hemophages.TotalBlood(HemophageKit.Full(entMan, busy));
        });

        // A full burst before every activity sample holds the busy body at sprinting effort.
        for (var i = 0; i < DrainSeconds; i++)
        {
            await server.WaitPost(() => activity.Pulse(busy, 1f));
            await pair.RunSeconds(1);
        }

        await server.WaitAssertion(() =>
        {
            var idleLoss = (idleBefore - hemophages.TotalBlood(HemophageKit.Full(entMan, idle))).Float();
            var busyLoss = (busyBefore - hemophages.TotalBlood(HemophageKit.Full(entMan, busy))).Float();
            Assert.Multiple(() =>
            {
                Assert.That(activity.GetLevel(busy), Is.GreaterThan(activity.GetLevel(idle) + 0.3f),
                    "The bursts did not raise the busy hemophage's activity.");
                Assert.That(busyLoss, Is.GreaterThan(idleLoss + 0.5f),
                    $"Exertion did not raise the drain: {busyLoss}u busy against {idleLoss}u idle.");
                Assert.That(busyLoss, Is.LessThanOrEqualTo(4f * DrainSeconds / 60f + 0.1f),
                    "The busy hemophage drained faster than the sprinting rate.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Master of the House raises a starving pool towards one bloodstream, never past it, and leaves a fed pool to drain.</summary>
    [Test]
    public async Task MasterOfTheHouseIsASafetyNetTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hemophages = entMan.System<WGHemophageSystem>();
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid starving = default, control = default, fed = default, edge = default;
        await server.WaitPost(() =>
        {
            starving = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            control = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            fed = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
            edge = HemophageKit.Spawn(entMan, server.ProtoMan, map.GridCoords);
        });

        await pair.RunSeconds(2);

        const float fedPool = 400f;
        const float edgePool = 299.5f;
        await server.WaitAssertion(() =>
        {
            HemophageKit.SetPool(hemophages, HemophageKit.Full(entMan, starving), Starving);
            HemophageKit.SetPool(hemophages, HemophageKit.Full(entMan, control), Starving);
            HemophageKit.SetPool(hemophages, HemophageKit.Full(entMan, fed), fedPool);
            HemophageKit.SetPool(hemophages, HemophageKit.Full(entMan, edge), edgePool);

            foreach (var uid in new[] { starving, fed, edge })
            {
                entMan.EventBus.RaiseLocalEvent(uid, new WGHemophageMasterActionEvent { Performer = uid });
                Assert.That(entMan.GetComponent<WGHemophageComponent>(uid).MasterOfTheHouse, "Master of the House did not start.");
            }
        });

        await pair.RunSeconds(MasterSeconds);

        await server.WaitAssertion(() =>
        {
            float Pool(EntityUid uid) => hemophages.TotalBlood(HemophageKit.Full(entMan, uid)).Float();
            var edgeFull = HemophageKit.Full(entMan, edge);
            var ceiling = (edgeFull.Comp2.BloodMaxVolume * edgeFull.Comp1.HungryRatio).Float();

            Assert.Multiple(() =>
            {
                Assert.That(Pool(starving), Is.GreaterThan(Starving), "Master of the House did not raise a starving pool.");
                Assert.That(Pool(starving), Is.GreaterThan(Pool(control) + 0.5f),
                    $"Master of the House barely helped: {Pool(starving)}u against {Pool(control)}u without it.");
                Assert.That(Pool(fed), Is.LessThanOrEqualTo(fedPool), "Master of the House raised a pool above one bloodstream.");
                Assert.That(Pool(edge), Is.LessThanOrEqualTo(ceiling + 0.001f), "Master of the House filled past one bloodstream.");
                Assert.That(Pool(edge), Is.GreaterThan(edgePool), "Master of the House did not top up a pool just short of one bloodstream.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
