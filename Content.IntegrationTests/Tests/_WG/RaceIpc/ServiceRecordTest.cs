#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceIpc;
using Content.Server._WG.Synthetics;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceIpc;

/// <summary>An IPC's repairs are listed, and a full service by someone else leaves a tag that cools overclocking until it is lost.</summary>
[TestFixture]
[TestOf(typeof(WGServiceRecordSystem))]
public sealed class ServiceRecordTest : WolfmedGameTest
{
    private const string Alert = "WGIpcServiceOffer";

    public override PoolSettings PoolSettings => PsDisconnected;

    private WGServiceRecordSystem Records => SEntMan.System<WGServiceRecordSystem>();

    [Test]
    public async Task ListsTheLastTen()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SpawnIpc(map);
            var mechanic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var arm = Part(ipc, BodyPartType.Arm);
            for (var i = 0; i < 12; i++)
            {
                var item = SEntMan.SpawnAttachedTo("Wrench", map.GridCoords);
                SEntMan.System<MetaDataSystem>().SetEntityName(item, $"part {i}");
                Repair(ipc, mechanic, WGChassisRepair.Installed, item);
            }

            Assert.That(ipc.Comp!.Entries, Has.Count.EqualTo(10));
            Assert.That(ipc.Comp!.Entries[0].Subject, Is.EqualTo("part 2"), "the wrong end of the list goes first.");

            Repair(ipc, ipc, WGChassisRepair.Mended, arm);
            Repair(ipc, ipc, WGChassisRepair.Mended, arm);
            Assert.That(ipc.Comp!.Entries.Count(entry => entry.Kind == WGChassisRepair.Mended), Is.EqualTo(1), "every pass of a weld is a line.");
            Assert.That(ipc.Comp!.Entries[^1].By, Is.Null, "the IPC's own work is under someone's name.");
            Assert.That(Records.GetList(ipc).ToString(), Does.Contain("part 11").And.Contain("itself"));
        });
    }

    [Test]
    public async Task ServiceTakesSomeoneElseAndSupplies()
    {
        var map = await CreateTestMap();
        Entity<WGServiceRecordComponent> ipc = default;
        EntityUid mechanic = default, tool = default, cable = default;

        await Server.WaitAssertion(() =>
        {
            ipc = SpawnIpc(map);
            ipc.Comp!.ServiceTime = TimeSpan.FromSeconds(3);
            mechanic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.8f, 0f)));
            tool = SEntMan.SpawnAttachedTo("Multitool", map.GridCoords);
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(mechanic, tool));
            hands.SetActiveHand(mechanic, SEntMan.GetComponent<Content.Shared.Hands.Components.HandsComponent>(mechanic).Hands.Values.First(hand => hand.HeldEntity == tool));

            Assert.That(Records.TryOffer(ipc, mechanic, tool), Is.False, "a service through a closed chest.");
            SEntMan.System<WGChassisBaySystem>().SetBay((ipc, SEntMan.GetComponent<WGChassisComponent>(ipc)), true);
            Assert.That(Records.TryOffer(ipc, ipc, tool), Is.False, "an IPC serviced itself.");
            Assert.That(Records.TryOffer(ipc, mechanic, tool), Is.False, "a service without cable or fuel.");

            // A toolbelt counts as being carried.
            cable = SEntMan.SpawnAttachedTo("CableApcStack", map.GridCoords);
            var belt = SEntMan.SpawnAttachedTo("ClothingBeltUtility", map.GridCoords);
            var storage = SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            Assert.That(storage.Insert(belt, cable, out _, playSound: false));
            Assert.That(storage.Insert(belt, SEntMan.SpawnAttachedTo("Welder", map.GridCoords), out _, playSound: false));
            Assert.That(hands.TryPickupAnyHand(mechanic, belt));

            Assert.That(Records.TryOffer(ipc, mechanic, tool), Is.True);
            Assert.That(ipc.Comp!.Tag, Is.Null);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(ipc.Owner, Alert), Is.True);
        });
        var before = 0;
        await Server.WaitPost(() => before = SEntMan.GetComponent<StackComponent>(cable).Count);
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            var tag = Records.FreshTag(ipc);
            Assert.That(tag, Is.Not.Null, "the service left no tag.");
            Assert.That(tag!.By, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(mechanic).EntityName));
            Assert.That(SEntMan.GetComponent<StackComponent>(cable).Count, Is.EqualTo(before - 5));
            Assert.That(ipc.Comp!.Entries[^1].Kind, Is.Null, "the service isn't on the list.");
        });
    }

    [Test]
    public async Task ClosingTheChestEndsTheService()
    {
        var map = await CreateTestMap();
        Entity<WGServiceRecordComponent> ipc = default;

        await Server.WaitAssertion(() =>
        {
            ipc = SpawnOpen(map);
            var (mechanic, tool) = SpawnMechanic(map);
            Assert.That(Records.TryOffer(ipc, mechanic, tool), Is.True);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(ipc.Owner, Alert), Is.True);
        });
        await RunSeconds(1);
        await Server.WaitPost(() => SetBay(ipc, false));
        await RunSeconds(0.5f);
        await Server.WaitPost(() => SetBay(ipc, true));
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(Records.FreshTag(ipc), Is.Null, "the service went on through a closed chest."));
    }

    /// <summary>A Synth is serviced as an IPC is. A Protogen of flesh has no chest to open, and has its visor uncovered instead.</summary>
    [TestCase("MobSynth")]
    [TestCase("MobProtogen")]
    public async Task ServicesTheOthers(string body)
    {
        var map = await CreateTestMap();
        Entity<WGServiceRecordComponent> patient = default;

        await Server.WaitAssertion(() =>
        {
            patient = SpawnBody(map, body);
            patient.Comp!.ServiceTime = TimeSpan.FromSeconds(3);
            var (mechanic, tool) = SpawnMechanic(map);
            var inventory = SEntMan.System<InventorySystem>();
            if (body == "MobSynth")
            {
                Assert.That(Records.TryOffer(patient, mechanic, tool), Is.False, "a service through a closed chest.");
                SetBay(patient, true);
            }
            else
            {
                var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
                Assert.That(inventory.TryEquip(patient, mask, "mask", silent: true, force: true), Is.True);
                Assert.That(Records.TryOffer(patient, mechanic, tool), Is.False, "a service through a gas mask.");
                Assert.That(inventory.TryUnequip(patient, "mask", silent: true, force: true), Is.True);
            }

            Assert.That(Records.ReadingWait(patient), Is.EqualTo(1f));
            Assert.That(Records.TryOffer(patient, mechanic, tool), Is.True);
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(patient.Owner, Alert), Is.True);
        });
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Records.FreshTag(patient), Is.Not.Null, "the service left no tag.");
            Assert.That(Heat(patient), Is.EqualTo(3f).Within(0.01f));
            Assert.That(Records.ReadingWait(patient), Is.EqualTo(body == "MobSynth" ? 1f : 0.5f));
        });
    }

    [Test]
    public async Task FleshIsntLogged()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var protogen = SpawnBody(map, "MobProtogen");
            var medic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Repair(protogen, medic, WGChassisRepair.Treated, SEntMan.SpawnAttachedTo("Gauze", map.GridCoords));
            Assert.That(protogen.Comp!.Entries, Is.Empty, "a bandage is listed as a repair.");
            Repair(protogen, medic, WGChassisRepair.Mended, Part(protogen, BodyPartType.Arm));
            Assert.That(protogen.Comp!.Entries, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task OneOfferAtATime()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var first = SpawnOpen(map);
            var second = SpawnOpen(map);
            var (mechanic, tool) = SpawnMechanic(map);
            var asks = SEntMan.System<WGPlayerAskSystem>();
            Assert.That(Records.TryOffer(first, mechanic, tool), Is.True);
            Assert.That(Records.TryOffer(second, mechanic, tool), Is.True);
            Assert.That(asks.TryAccept(first.Owner, Alert), Is.False, "the first offer still stands.");
            Assert.That(asks.TryAccept(second.Owner, Alert), Is.True);
        });
    }

    [Test]
    public async Task TagCoolsUntilItIsLost()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipc = SpawnIpc(map);
            Assert.That(Heat(ipc), Is.EqualTo(4f).Within(0.01f));
            Records.PutTag(ipc, "Bob");
            Assert.That(Heat(ipc), Is.EqualTo(3f).Within(0.01f));

            var torso = Part(ipc, BodyPartType.Torso);
            Hit(ipc, torso, 5);
            Assert.That(Records.FreshTag(ipc), Is.Not.Null, "a scratch took the tag.");
            Hit(ipc, torso, 20);
            Assert.That(Records.FreshTag(ipc), Is.Null, "a heavy hit left the tag.");
            Assert.That(Heat(ipc), Is.EqualTo(4f).Within(0.01f));

            ipc.Comp!.TagTime = TimeSpan.Zero;
            Records.PutTag(ipc, "Bob");
            Assert.That(Heat(ipc), Is.EqualTo(4f).Within(0.01f), "an old tag still counts.");
        });
    }

    private Entity<WGServiceRecordComponent> SpawnIpc(TestMapData map)
    {
        return SpawnBody(map, "MobIPC");
    }

    private Entity<WGServiceRecordComponent> SpawnBody(TestMapData map, string body)
    {
        var uid = SEntMan.SpawnAttachedTo(body, map.GridCoords);
        return (uid, SEntMan.GetComponent<WGServiceRecordComponent>(uid));
    }

    /// <summary>An IPC with its chest open, and a short service.</summary>
    private Entity<WGServiceRecordComponent> SpawnOpen(TestMapData map)
    {
        var ipc = SpawnIpc(map);
        ipc.Comp!.ServiceTime = TimeSpan.FromSeconds(3);
        SetBay(ipc, true);
        return ipc;
    }

    private void SetBay(EntityUid ipc, bool open)
    {
        SEntMan.System<WGChassisBaySystem>().SetBay((ipc, SEntMan.GetComponent<WGChassisComponent>(ipc)), open);
    }

    /// <summary>Someone with a multitool in the active hand, and cable and a welder in a belt in the other.</summary>
    private (EntityUid Mechanic, EntityUid Tool) SpawnMechanic(TestMapData map)
    {
        var mechanic = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.8f, 0f)));
        var tool = SEntMan.SpawnAttachedTo("Multitool", map.GridCoords);
        var belt = SEntMan.SpawnAttachedTo("ClothingBeltUtility", map.GridCoords);
        var hands = SEntMan.System<SharedHandsSystem>();
        var storage = SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
        Assert.That(hands.TryPickupAnyHand(mechanic, tool));
        hands.SetActiveHand(mechanic, SEntMan.GetComponent<Content.Shared.Hands.Components.HandsComponent>(mechanic).Hands.Values.First(hand => hand.HeldEntity == tool));
        Assert.That(storage.Insert(belt, SEntMan.SpawnAttachedTo("CableApcStack", map.GridCoords), out _, playSound: false));
        Assert.That(storage.Insert(belt, SEntMan.SpawnAttachedTo("Welder", map.GridCoords), out _, playSound: false));
        Assert.That(hands.TryPickupAnyHand(mechanic, belt));
        return (mechanic, tool);
    }

    private EntityUid Part(EntityUid body, BodyPartType type)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type).First().Id;
    }

    private void Repair(EntityUid ipc, EntityUid user, WGChassisRepair kind, EntityUid subject)
    {
        var ev = new WGChassisRepairedEvent(user, kind, subject);
        SEntMan.EventBus.RaiseLocalEvent(ipc, ref ev);
    }

    private float Heat(EntityUid ipc)
    {
        var ev = new WGOverclockHeatEvent(FixedPoint2.New(4));
        SEntMan.EventBus.RaiseLocalEvent(ipc, ref ev);
        return ev.Heat.Float();
    }

    private void Hit(EntityUid ipc, EntityUid part, int amount)
    {
        var damage = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Blunt"), FixedPoint2.New(amount));
        Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(ipc, part, damage, ignoreResistances: true));
    }
}
