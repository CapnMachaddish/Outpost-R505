#nullable enable
using Content.Server._WG.RaceSynth.EnergyCoil;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>A Synth's energy coil: charge is only ever moved, machines stop with the hand, and a full coil is a risk.</summary>
[TestFixture]
[TestOf(typeof(WGEnergyCoilSystem))]
public sealed class EnergyCoilTest : SynthGameTest
{
    private static readonly ProtoId<DamageTypePrototype> Shock = "Shock";

    private WGEnergyCoilSystem Coils => SEntMan.System<WGEnergyCoilSystem>();
    private Entity<WGCoilBodyComponent> Body => (Synth, SEntMan.GetComponent<WGCoilBodyComponent>(Synth));

    private Entity<WGEnergyCoilComponent> Coil
    {
        get
        {
            Assert.That(Coils.TryGetCoil(Body, out var coil), Is.True, "the Synth has no coil.");
            return coil;
        }
    }

    private bool Hot => SEntMan.HasComponent<WGCoilHotComponent>(Synth);
    private bool Powered(EntityUid machine) => SEntMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered;

    /// <summary>A machine next to the Synth with no power and nothing left in its buffer.</summary>
    private EntityUid Dead(string prototype)
    {
        var machine = Beside(prototype);
        if (SEntMan.HasComponent<BatteryComponent>(machine))
            Batteries.SetCharge(machine, 0f);

        return machine;
    }

    private async Task StartWith(float charge)
    {
        await Arrive();
        await Server.WaitPost(() => Coils.SetCharge(Synth, Coil, charge));
    }

    /// <summary>One pull takes 5,000 out of the APC and puts the same in the coil.</summary>
    [Test]
    public async Task FillsFromAnApcTest()
    {
        await StartWith(0f);
        EntityUid apc = default;
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            apc = Here("APCBasic");
            before = Charge(apc);
            Assert.That(before, Is.GreaterThan(5000f), "Precondition: the APC holds a pull.");
            Assert.That(Coils.TryStartFill(Body, apc), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(Coil.Comp.Charge, Is.Zero, "it filled in under 4 seconds."));
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Coil.Comp.Charge, Is.EqualTo(5000f).Within(1f));
            Assert.That(before - Charge(apc), Is.EqualTo(5000f).Within(1f), "the APC didn't pay for it.");
        });
    }

    /// <summary>A cell gains what the coil loses, and sells for no more than it did empty.</summary>
    [Test]
    public async Task ChargesACellTest()
    {
        await StartWith(1000f);
        EntityUid cell = default;
        double price = 0;
        await Server.WaitAssertion(() =>
        {
            cell = Here("PowerCellMediumPrinted");
            Assert.That(Charge(cell), Is.Zero);
            price = SEntMan.System<PricingSystem>().GetPrice(cell);
            Assert.That(Coils.TryStartGive(Body, cell), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(cell), Is.EqualTo(720f).Within(1f));
            Assert.That(Coil.Comp.Charge, Is.EqualTo(280f).Within(1f));
            Assert.That(SEntMan.System<PricingSystem>().GetPrice(cell), Is.EqualTo(price).Within(0.01), "the charge can be sold.");

            // Used up and filled by an ordinary charger, it sells for its charge again.
            Batteries.SetCharge(cell, 0f);
            Batteries.SetCharge(cell, 720f);
            var worth = 720f * SEntMan.GetComponent<BatteryComponent>(cell).PricePerJoule;
            Assert.That(worth, Is.GreaterThan(1f), "Precondition: a full cell is worth something.");
            Assert.That(SEntMan.System<PricingSystem>().GetPrice(cell), Is.EqualTo(price + worth).Within(0.01), "an ordinary charge is discounted.");
            Assert.That(Coils.TryStartGive(Body, cell), Is.False, "a full cell takes more.");
        });
    }

    /// <summary>A gun gets half of what the coil spends, and the next one has to wait a minute.</summary>
    [Test]
    public async Task WeaponsTakeHalfTest()
    {
        await StartWith(9000f);
        EntityUid gun = default;
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            gun = Here("WeaponDisabler");
            Batteries.SetCharge(gun, 0f);
            before = Coil.Comp.Charge;
            Assert.That(Coils.TryStartGive(Body, gun), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            var gained = SEntMan.GetComponent<WGCoilChargedComponent>(gun).Charge;
            Assert.That(gained, Is.GreaterThan(100f), "the gun took nothing.");
            Assert.That(before - Coil.Comp.Charge, Is.EqualTo(gained * 2f).Within(1f), "a gun fills at full value.");

            var next = Here("WeaponDisabler");
            Batteries.SetCharge(next, 0f);
            Assert.That(Coils.TryStartGive(Body, next), Is.False, "a second gun fills within the minute.");
        });
    }

    /// <summary>A cell made for a gun counts as the gun, out of it too. An ordinary cell fills at full value.</summary>
    [TestCase("PowerCellIRSMG", 2f)]
    [TestCase("PowerCellMedium", 1f)]
    [TestCase("PowerCellSmall", 1f)]
    public async Task GunCellsCountAsGunsTest(string prototype, float price)
    {
        await StartWith(9000f);
        EntityUid cell = default;
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            cell = Here(prototype);
            Batteries.SetCharge(cell, 0f);
            before = Coil.Comp.Charge;
            Assert.That(Coils.TryStartGive(Body, cell), Is.True);
        });
        await RunSeconds(4.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(cell), Is.GreaterThan(100f), "the cell took nothing.");
            Assert.That(before - Coil.Comp.Charge, Is.EqualTo(Charge(cell) * price).Within(1f));
        });
    }

    /// <summary>A body that is paused, as a polymorphed one is, lets go of its machine at once.</summary>
    [Test]
    public async Task PausedBodyLetsGoTest()
    {
        await StartWith(9000f);
        EntityUid machine = default;
        await Server.WaitPost(() => machine = Dead("Airlock"));
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Coils.TryStartFeed(Body, machine), Is.True);
            SEntMan.System<MetaDataSystem>().SetEntityPaused(Synth, true);
            Assert.That(Powered(machine), Is.False, "it runs on for free.");
            SEntMan.System<MetaDataSystem>().SetEntityPaused(Synth, false);
        });
    }

    /// <summary>The helm and an airlock run while the hand is on them, are paid for, and stop in the tick it leaves.</summary>
    [TestCase("ComputerShuttle", 200f)]
    [TestCase("Airlock", 20f)]
    public async Task RunsADeadMachineTest(string prototype, float draw)
    {
        await StartWith(9000f);
        EntityUid machine = default;
        await Server.WaitPost(() => machine = Dead(prototype));
        await RunSeconds(2);

        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Powered(machine), Is.False, "Precondition: the machine is dead.");
            before = Coil.Comp.Charge;
            Assert.That(Coils.TryStartFeed(Body, machine), Is.True);
            Assert.That(Powered(machine), Is.True, "it doesn't start with the hand.");
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Powered(machine), Is.True, "it stops with the hand still on it.");
            Assert.That(before - Coil.Comp.Charge, Is.EqualTo(draw * 6f).Within(draw * 1.5f), "the coil doesn't pay its draw.");

            var job = SEntMan.GetComponent<WGCoilFeedingComponent>(Synth).Job;
            SEntMan.System<SharedDoAfterSystem>().Cancel(job);
            Assert.That(Powered(machine), Is.False, "it runs on after the hand is gone.");
            Assert.That(SEntMan.HasComponent<WGCoilFeedingComponent>(Synth), Is.False);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Powered(machine), Is.False, "it comes back on by itself."));
    }

    /// <summary>The hand on the machine stays empty: something picked up into it ends the feeding.</summary>
    [Test]
    public async Task FeedingHandStaysEmptyTest()
    {
        await StartWith(9000f);
        EntityUid machine = default;
        await Server.WaitPost(() => machine = Dead("Airlock"));
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Coils.TryStartFeed(Body, machine), Is.True));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Powered(machine), Is.True, "Precondition: it runs with the hand empty.");
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickup(Synth, Here("Wrench"), SEntMan.GetComponent<WGCoilFeedingComponent>(Synth).Hand), Is.True);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGCoilFeedingComponent>(Synth), Is.False);
            Assert.That(Powered(machine), Is.False, "it runs on a hand with a wrench in it.");
        });
    }

    [Test]
    public async Task StopsWhenTheCoilIsSpentTest()
    {
        await StartWith(500f);
        EntityUid machine = default;
        await Server.WaitPost(() => machine = Dead("ComputerShuttle"));
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Coils.TryStartFeed(Body, machine), Is.True));
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Powered(machine), Is.False);
            Assert.That(Coil.Comp.Charge, Is.GreaterThanOrEqualTo(0f).And.LessThan(200f));
        });
    }

    /// <summary>Thrusters and chargers don't run by hand, and nothing on a grid can be filled.</summary>
    [Test]
    public async Task RefusesTest()
    {
        await StartWith(9000f);
        EntityUid thruster = default, charger = default, apc = default;
        await Server.WaitPost(() =>
        {
            thruster = Beside("Thruster");
            charger = Beside("PowerCellRecharger", -1f);
            apc = Here("APCBasic");
            Batteries.SetCharge(apc, 0f);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Coils.FeedRefusal(Coil, thruster)?.Id, Is.EqualTo("wg-coil-feed-ship"));
            Assert.That(Coils.FeedRefusal(Coil, charger)?.Id, Is.EqualTo("wg-coil-feed-battery"));
            Assert.That(Coils.TryStartGive(Body, apc), Is.False, "the coil feeds a ship's grid.");
        });
    }

    /// <summary>Above half the coil is hot: double shock, and an EMP dumps it all into the body.</summary>
    [Test]
    public async Task HotCoilTest()
    {
        await StartWith(10000f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hot, Is.False, "exactly half counts as hot.");
            Coils.SetCharge(Synth, Coil, 15000f);
            Assert.That(Hot, Is.True);

            var damage = new DamageSpecifier();
            damage.DamageDict[Shock] = FixedPoint2.New(10);
            var hit = new DamageModifyEvent(damage);
            SEntMan.EventBus.RaiseLocalEvent(Synth, hit);
            Assert.That(hit.Damage.DamageDict[Shock], Is.EqualTo(FixedPoint2.New(20)));

            SEntMan.System<SharedEmpSystem>().DoEmpEffects(Synth, 0f, TimeSpan.FromSeconds(1));
            Assert.That(Coil.Comp.Charge, Is.Zero);
            Assert.That(Hot, Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(Synth), Is.True, "the dump doesn't stun.");
        });
    }

    /// <summary>A coil is empty when it comes out, whoever pulls it, and does nothing in another body.</summary>
    [Test]
    public async Task OnlyWorksInASynthTest()
    {
        await StartWith(15000f);
        await Server.WaitAssertion(() =>
        {
            var coil = Organ(Synth, "kidneys");
            Assert.That(Bodies.RemoveOrgan(coil), Is.True);
            Assert.That(SEntMan.GetComponent<WGEnergyCoilComponent>(coil).Charge, Is.Zero);
            Assert.That(SEntMan.HasComponent<WGCoilBodyComponent>(Synth), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(Synth), Is.True, "a hot coil comes out without a dump.");

            var human = Here("MobHuman");
            Bodies.RemoveOrgan(Organ(human, "kidneys"));
            Assert.That(Bodies.InsertOrgan(Torso(human), coil, "kidneys"), Is.True);
            Assert.That(SEntMan.HasComponent<WGCoilBodyComponent>(human), Is.False, "the coil works in a human.");
        });
    }
}
