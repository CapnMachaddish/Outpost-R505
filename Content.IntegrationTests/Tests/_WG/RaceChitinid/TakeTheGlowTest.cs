#nullable enable
using System.Threading.Tasks;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceChitinid.TakeTheGlow;
using Content.Server.Abilities.Chitinid;
using Content.Server.Cargo.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.DoAfter;
using Content.Shared.Item;
using Content.Shared.Weapons.Melee;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.RaceChitinid;

/// <summary>A Chitinid moves radiation damage into itself: point for point, up to its cap, and only with a yes from someone awake.</summary>
[TestFixture]
[TestOf(typeof(WGTakeGlowSystem))]
public sealed class TakeTheGlowTest : ChitinidTestBase
{
    private const string Alert = "WGTakeGlowOffer";

    private WGTakeGlowSystem Glow => SEntMan.System<WGTakeGlowSystem>();

    [Test]
    public async Task MovesItAndStopsAtTheCap()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 6);
            var taker = Ent(Place(Chitinid, map, 0));
            var first = Place("MobHuman", map, 2);
            var second = Place("MobHuman", map, 4);
            Hurt(first, "Radiation", 50);
            Hurt(second, "Radiation", 50);

            Assert.That(Glow.Draw(taker, first).Float(), Is.EqualTo(15f).Within(0.01f));
            Assert.Multiple(() =>
            {
                Assert.That(Radiation(first), Is.EqualTo(35f).Within(0.01f));
                Assert.That(Radiation(taker), Is.EqualTo(15f).Within(0.01f), "the shell helped, or some of it vanished.");
            });

            Assert.That(Glow.Draw(taker, second).Float(), Is.EqualTo(15f).Within(0.01f));
            Assert.That(Glow.Draw(taker, second).Float(), Is.Zero, "it took more than 30.");
            Assert.That(Glow.Draw(taker, first).Float(), Is.Zero, "another patient got round the cap.");

            // Medicine makes room in the body, and none in the five minutes.
            Hurt(taker, "Radiation", -30);
            Assert.That(Radiation(taker), Is.Zero);
            Assert.That(Glow.Draw(taker, first).Float(), Is.Zero, "medicine turned it into a pipe.");
        });
    }

    [Test]
    public async Task HandingItBackAndForthLosesNothing()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            var one = Ent(Place(Chitinid, map, 0));
            var two = Ent(Place(Chitinid, map, 2));
            Hurt(one, "Radiation", 50);

            for (var i = 0; i < 6; i++)
            {
                Glow.Draw(two, one);
                Glow.Draw(one, two);
            }

            Assert.That(Radiation(one) + Radiation(two), Is.EqualTo(50f).Within(0.01f));
            Assert.That(Radiation(two), Is.LessThanOrEqualTo(30.01f));
        });
    }

    [Test]
    public async Task FullUntilItCoughs()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            var taker = Ent(Place(Chitinid, map, 0));
            var patient = Place("MobHuman", map, 2);
            Hurt(patient, "Radiation", 50);

            var chitinid = SEntMan.GetComponent<ChitinidComponent>(taker);
            chitinid.AmountAbsorbed = 24;
            Assert.That(Glow.Draw(taker, patient).Float(), Is.EqualTo(6f).Within(0.01f), "it took more than it had room for.");
            Assert.That(Glow.Draw(taker, patient).Float(), Is.Zero);
        });
    }

    /// <summary>Holding 29.3 is not full: the last fraction has to go in, or the cough at 30 never comes.</summary>
    [Test]
    public async Task FractionsDoNotStrandIt()
    {
        var map = await CreateTestMap();
        EntityUid taker = default, patient = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            taker = Place(Chitinid, map, 0);
            patient = Place("MobHuman", map, 1);
            Hurt(patient, "Radiation", 20);
            SEntMan.GetComponent<ChitinidComponent>(taker).AmountAbsorbed = 29.3f;
            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(patient), Is.True);
            Assert.That(Glow.TryStart(Ent(taker), patient), Is.True, "it was refused with room to spare.");
        });
        await RunSeconds(14);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Radiation(patient), Is.EqualTo(19.3f).Within(0.02f));
            Assert.That(SEntMan.GetComponent<ChitinidComponent>(taker).AmountAbsorbed.Float(), Is.EqualTo(30f).Within(0.001f), "it can never cough.");
            Assert.That(Glow.TryStart(Ent(taker), patient), Is.False, "it took more while full.");
        });
    }

    [Test]
    public async Task AsksSomeoneAwake()
    {
        var map = await CreateTestMap();
        EntityUid taker = default, patient = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            taker = Place(Chitinid, map, 0);
            patient = Place("MobHuman", map, 1);
            Hurt(patient, "Radiation", 30);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Glow.TryStart(Ent(taker), patient), Is.False, "it went ahead with nobody there to ask.");
            Server.PlayerMan.SetAttachedEntity(ServerSession!, patient);
            Assert.That(Glow.TryStart(Ent(taker), patient), Is.True);
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(taker), Is.False, "it didn't wait for a yes.");
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(patient, Alert), Is.True);
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(taker), Is.True);
        });
        await RunSeconds(11);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Radiation(patient), Is.EqualTo(15f).Within(0.01f));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, null);
        });
    }

    [Test]
    public async Task TreatsASleeperWithoutAsking()
    {
        var map = await CreateTestMap();
        EntityUid taker = default, patient = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            taker = Place(Chitinid, map, 0);
            patient = Place("MobHuman", map, 1);
            Hurt(patient, "Radiation", 30);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(patient), Is.True);
            Assert.That(Glow.TryStart(Ent(taker), patient), Is.True);
            Assert.That(SEntMan.HasComponent<WGAskedComponent>(patient), Is.False, "it asked a sleeper.");
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<SleepingComponent>(patient), Is.True, "Precondition: they woke up."));
        await RunSeconds(6);

        // The relief itself wakes them, as any large change of damage does.
        await Server.WaitAssertion(() =>
        {
            Assert.That(Radiation(patient), Is.EqualTo(15f).Within(0.01f), "the sleeper wasn't treated.");
        });
    }

    [Test]
    public async Task LeavesASleeperWhoWakesUp()
    {
        var map = await CreateTestMap();
        EntityUid taker = default, patient = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            taker = Place(Chitinid, map, 0);
            patient = Place("MobHuman", map, 1);
            Hurt(patient, "Radiation", 30);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(patient), Is.True);
            Assert.That(Glow.TryStart(Ent(taker), patient), Is.True);
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(taker), Is.True);
        });
        await RunSeconds(1);

        // Woken halfway, they haven't agreed.
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<SleepingSystem>().TryWaking(patient, force: true), Is.True));
        await RunSeconds(11);

        await Server.WaitAssertion(() =>
            Assert.That(Radiation(patient), Is.EqualTo(30f).Within(0.01f), "it treated someone who woke up and never agreed."));
    }

    [Test]
    public async Task StoneIsWorthNothing()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            var stone = Place("Chitzite", map, 0);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(stone), Is.Zero);
                Assert.That(SEntMan.GetComponent<TimedDespawnComponent>(stone).Lifetime, Is.InRange(1f, 600f), "stones pile up.");
                Assert.That(SEntMan.GetComponent<MeleeWeaponComponent>(stone).Damage.DamageDict.ContainsKey("Radiation"), Is.False);
                Assert.That(SEntMan.HasComponent<ItemComponent>(stone), Is.True);
            });
        });
    }

    private Entity<WGTakeGlowComponent> Ent(EntityUid uid)
    {
        return (uid, SEntMan.GetComponent<WGTakeGlowComponent>(uid));
    }
}
