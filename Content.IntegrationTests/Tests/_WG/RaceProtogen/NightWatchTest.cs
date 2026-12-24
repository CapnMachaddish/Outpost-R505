#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceProtogen.Watch;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Numob;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>The watch pings a sleeper once for a runner or its name, never for the hidden, and costs the sleep bonus.</summary>
[TestFixture]
[TestOf(typeof(WGNightWatchSystem))]
public sealed class NightWatchTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task PingsForRunnersAndItsName()
    {
        var map = await CreateTestMap();
        Entity<WGNightWatchComponent> sleeper = default, caller = default;
        EntityUid near = default;

        await Server.WaitAssertion(() =>
        {
            sleeper = Protogen(map, 0f);
            caller = Protogen(map, 6f);
            near = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(2f, 0f)));
            var far = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4f, 0f)));
            var cloaked = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f)));
            SEntMan.EnsureComponent<StealthComponent>(cloaked);
            SEntMan.System<MetaDataSystem>().SetEntityName(sleeper, "Null Pointer");

            var watch = SEntMan.System<WGNightWatchSystem>();
            Assert.That(watch.TrySet(sleeper, true) && watch.TrySet(caller, true), Is.True);
            Run(near);
            Assert.That(sleeper.Comp!.NextPing, Is.EqualTo(TimeSpan.Zero), "pinged awake.");

            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(sleeper.Owner), Is.True);
            Assert.That(watch.IsListening(sleeper), Is.True);
            Assert.That(watch.TrySet(sleeper, false), Is.False, "changed the watch asleep.");
            Run(far);
            Run(cloaked);
            Run(sleeper);
            Assert.That(sleeper.Comp!.NextPing, Is.EqualTo(TimeSpan.Zero), "pinged for someone far off or cloaked.");

            Run(near);
            Assert.That(sleeper.Comp!.NextPing, Is.GreaterThan(TimeSpan.Zero), "no ping for a runner two tiles away.");
        });

        var next = sleeper.Comp!.NextPing;
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Run(near);
            Assert.That(sleeper.Comp!.NextPing, Is.EqualTo(next), "two pings in a row.");

            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(caller.Owner), Is.True);
            SEntMan.System<MetaDataSystem>().SetEntityName(caller, "Kilo Byte");
            Speak(near, "Has anyone seen kilometres of cable?");
            Assert.That(caller.Comp!.NextPing, Is.EqualTo(TimeSpan.Zero), "pinged for part of a word.");
            Speak(near, "Wake up, kilo!");
            Assert.That(caller.Comp!.NextPing, Is.GreaterThan(TimeSpan.Zero), "slept through its name.");
        });
    }

    [Test]
    public async Task KnockedOutItHearsNothing()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var sleeper = Protogen(map, 0f);
            var watch = SEntMan.System<WGNightWatchSystem>();
            Assert.That(watch.TrySet(sleeper, true), Is.True);
            SEntMan.EnsureComponent<ForcedSleepingComponent>(sleeper);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(sleeper), Is.True);
            Assert.That(watch.IsListening(sleeper), Is.False, "listened through a sedative.");
        });
    }

    [Test]
    public async Task ABedHealsAWatcherSlower()
    {
        var map = await CreateTestMap();
        EntityUid watcher = default, dreamer = default;

        await Server.WaitAssertion(() =>
        {
            watcher = InBed(map, 0f, true);
            dreamer = InBed(map, 3f, false);
        });

        await RunSeconds(12);
        await Server.WaitAssertion(() =>
            Assert.That(Bruises(watcher), Is.GreaterThan(Bruises(dreamer) + 1f), "the watch costs nothing."));
    }

    private EntityUid InBed(TestMapData map, float x, bool watch)
    {
        var ent = Protogen(map, x);
        var bed = SEntMan.SpawnAttachedTo("Bed", map.GridCoords.Offset(new Vector2(x, 0f)));
        var damage = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Blunt"), FixedPoint2.New(15));
        Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(ent, Torso(ent), damage, ignoreResistances: true), Is.True);
        Assert.That(SEntMan.System<WGNightWatchSystem>().TrySet(ent, watch), Is.True);
        Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(ent, ent, bed), Is.True);
        Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(ent.Owner), Is.True);
        return ent;
    }

    private float Bruises(EntityUid uid)
    {
        return SEntMan.GetComponent<DamageableComponent>(Torso(uid)).Damage.DamageDict["Blunt"].Float();
    }

    private EntityUid Torso(EntityUid uid)
    {
        return SEntMan.System<SharedBodySystem>().GetRootPartOrNull(uid)!.Value.Entity;
    }

    private Entity<WGNightWatchComponent> Protogen(TestMapData map, float x)
    {
        var uid = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords.Offset(new Vector2(x, 0f)));
        return (uid, SEntMan.GetComponent<WGNightWatchComponent>(uid));
    }

    private void Run(EntityUid uid)
    {
        var step = new MobFootstepEvent(uid);
        SEntMan.EventBus.RaiseEvent(EventSource.Local, ref step);
    }

    private void Speak(EntityUid uid, string message)
    {
        var ev = new EntitySpokeEvent(uid, message, null, false, SProtoMan.Index<LanguagePrototype>("TauCetiBasic"));
        SEntMan.EventBus.RaiseLocalEvent(uid, ev, true);
    }
}
