#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceDwarf;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>A knock finds one vein past the dwarf's sight and within hearing, on natural rock, and then has to wait.</summary>
[TestFixture]
[TestOf(typeof(WGStoneEarSystem))]
public sealed class DwarfStoneEarTest : WolfmedGameTest
{
    [Test]
    public async Task KnockFindsTheNearestVeinOutOfSight()
    {
        var map = await CreateTestMap();
        EntityUid dwarf = default, rock = default, wall = default;

        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -18, 18);
            dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            rock = SEntMan.SpawnAtPosition("AsteroidRock", At(map, 1));
            wall = SEntMan.SpawnAtPosition("WallSolid", At(map, 0, 1));
            var ear = Ent(dwarf);
            Assert.That(Ear.FindVein(ear), Is.Null, "plain rock and a wall sounded like a vein.");

            // In plain sight, not an ore, and too far.
            SEntMan.SpawnAtPosition("AsteroidRockCoal", At(map, -4));
            SEntMan.SpawnAtPosition("AsteroidRockQuartzCrab", At(map, -7));
            SEntMan.SpawnAtPosition("AsteroidRockCoal", At(map, -16));
            Assert.That(Ear.FindVein(ear), Is.Null, "a vein in sight, a crab or a vein out of reach was heard.");

            SEntMan.SpawnAtPosition("AsteroidRockCoal", At(map, -12));
            SEntMan.SpawnAtPosition("AsteroidRockGold", At(map, 9));
            var found = Ear.FindVein(ear);
            Assert.That(found, Is.Not.Null);
            Assert.That(found!.Value.Offset.X, Is.EqualTo(9f).Within(0.1f), "it isn't the nearest vein.");
            Assert.That(found.Value.Ring.ID, Is.EqualTo("WGOreRingSoftMetal"));

            Assert.That(Ear.TryKnock(ear, wall), Is.False, "a wall was knocked on for a vein.");
            Assert.That(Ear.TryKnock(ear, rock), Is.True);
            Assert.That((ear.Comp.NextKnock - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(5).Within(0.1));

            // One knock at a time, also with the wait out of the way.
            var second = SEntMan.SpawnAtPosition("AsteroidRock", At(map, 1, 1));
            Assert.That(Ear.TryKnock(ear, second), Is.False, "it knocked on two rocks at once.");
            ear.Comp.NextKnock = TimeSpan.Zero;
            Assert.That(Ear.TryKnock(ear, second), Is.False, "it knocked on two rocks at once.");
        });
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            var ear = Ent(dwarf);
            Assert.That((ear.Comp.NextKnock - SGameTiming.CurTime).TotalSeconds, Is.InRange(17.0, 20.0));
            Assert.That(Ear.TryKnock(ear, rock), Is.False, "it knocked twice in a row.");
        });
    }

    [Test]
    public async Task KnockTakesAPickaxeOrKnuckles()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -2, 2);
            var dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            var rock = SEntMan.SpawnAtPosition("AsteroidRock", At(map, 1));
            var hands = SEntMan.System<SharedHandsSystem>();
            var wrench = SEntMan.SpawnAtPosition("Wrench", At(map, 0));
            Assert.That(hands.TryPickup(dwarf, wrench), Is.True);
            Assert.That(Ear.TryKnock(Ent(dwarf), rock), Is.False, "a wrench is no pickaxe.");

            Assert.That(hands.TryDrop(dwarf, wrench), Is.True);
            var pickaxe = SEntMan.SpawnAtPosition("Pickaxe", At(map, 0));
            Assert.That(hands.TryPickup(dwarf, pickaxe), Is.True);
            Assert.That(Ear.TryKnock(Ent(dwarf), rock), Is.True);
        });
    }

    private WGStoneEarSystem Ear => SEntMan.System<WGStoneEarSystem>();

    private Entity<WGStoneEarComponent> Ent(EntityUid dwarf)
    {
        return (dwarf, SEntMan.GetComponent<WGStoneEarComponent>(dwarf));
    }
}
