#nullable enable
using System;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.RaceChitinid.ShellKnock;
using Content.Shared.Speech.Muting;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceChitinid;

/// <summary>A shell knock carries ten tiles through walls, and only those who understand Chittin read its words.</summary>
[TestFixture]
[TestOf(typeof(WGShellKnockSystem))]
public sealed class ShellKnockTest : ChitinidTestBase
{
    private WGShellKnockSystem Knocks => SEntMan.System<WGShellKnockSystem>();

    [Test]
    public async Task WhoHearsWhat()
    {
        var map = await CreateTestMap();
        EntityUid ant = default, spider = default, human = default, far = default, adrift = default;
        await Server.WaitPost(() =>
        {
            LayDeck(map, 14);
            ant = Place(Chitinid, map, 0);
            spider = Place("MobArachnid", map, 6);
            human = Place("MobHuman", map, 8);
            far = Place(Chitinid, map, 12);
            Place("WallSolid", map, 3);
            // Near enough, but not on the same hull.
            adrift = SEntMan.Spawn(Chitinid, new MapCoordinates(map.MapCoords.Position + new Vector2(0f, 6f), map.MapId));
        });
        await RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<LanguageSystem>().CanUnderstand(ant, "Chittin"), Is.True, "a Chitinid doesn't know Chittin.");
            Assert.Multiple(() =>
            {
                Assert.That(Knocks.Hears(Ent(ant), spider), Is.EqualTo(WGKnockHeard.Words), "a wall stopped it, or Arachnids can't read it.");
                Assert.That(Knocks.Hears(Ent(ant), human), Is.EqualTo(WGKnockHeard.Knocking), "a Human read it.");
                Assert.That(Knocks.Hears(Ent(ant), far), Is.EqualTo(WGKnockHeard.No), "it carried 12 tiles.");
                Assert.That(Knocks.Hears(Ent(ant), adrift), Is.EqualTo(WGKnockHeard.No), "it left the hull.");
            });
        });
    }

    [Test]
    public async Task FiveWordsAndThenAWait()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            var ant = Ent(Place(Chitinid, map, 0));
            Assert.Multiple(() =>
            {
                Assert.That(Knocks.TryKnock(ant, "one two three four five six"), Is.False, "six words went out.");
                Assert.That(Knocks.TryKnock(ant, "one.two/three_four-five,six"), Is.False, "six words passed for one.");
                Assert.That(Knocks.TryKnock(ant, new string('a', 61)), Is.False, "one endless word went out.");
                Assert.That(Knocks.TryKnock(ant, " ... "), Is.False, "nothing went out.");
            });
            Assert.That(Knocks.TryKnock(ant, "meet at the red door"), Is.True);
            Assert.That(ant.Comp.NextKnock - SGameTiming.CurTime, Is.EqualTo(TimeSpan.FromSeconds(10)));
            Assert.That(Knocks.TryKnock(ant, "again"), Is.False, "it didn't have to wait.");
        });
    }

    [Test]
    public async Task MuteStaysMute()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            var ant = Ent(Place(Chitinid, map, 0));
            SEntMan.EnsureComponent<MutedComponent>(ant);
            Assert.That(Knocks.TryKnock(ant, "hello"), Is.False, "a muted player got words out.");
        });
    }

    [Test]
    public async Task NothingInSpace()
    {
        var map = await CreateVacuumTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            Assert.That(Knocks.TryKnock(Ent(Place(Chitinid, map, 0)), "hello"), Is.False);
        });
    }

    private Entity<WGShellKnockComponent> Ent(EntityUid uid)
    {
        return (uid, SEntMan.GetComponent<WGShellKnockComponent>(uid));
    }
}
