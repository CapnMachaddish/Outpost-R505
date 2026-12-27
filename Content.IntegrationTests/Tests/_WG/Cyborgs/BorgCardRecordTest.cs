#nullable enable
using System.Linq;
using Content.Server._NF.SectorServices;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.Traders;
using Content.Server.Silicons.Borgs;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// A cyborg built in robotics has a crew record and an owner on its ID card as soon as it has a player and a gripper
/// module, whichever comes first, without selecting the module.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBorgIdCardServerSystem))]
public sealed class BorgCardRecordTest
{
    private const string Chassis = "BorgChassisSelectable";
    private const string Cell = "PowerCellHigh";
    private const string Gripper = "WGBorgModuleGripper";
    private const string Type = "engineering";
    private const string Subtype = "engineer_default";

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task CardIsFiledTest(bool playerFirst)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var borgs = entMan.System<BorgSystem>();
        var cards = entMan.System<WGBorgIdCardSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var borg = EntityUid.Invalid;

        void AddPlayer()
        {
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, borg);
        }

        void PickType()
        {
            entMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage(Type, Subtype)
            {
                Actor = borg,
                UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
            });
        }

        await server.WaitPost(() =>
        {
            // The record goes on the sector records service, which a station hosts.
            var station = entMan.Spawn();
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationRecordsComponent>(station);
            entMan.EnsureComponent<StationSectorServiceHostComponent>(station);
            entMan.System<StationSystem>().AddGridToStation(station, map.Grid.Owner);

            borg = entMan.SpawnAttachedTo(Chassis, map.GridCoords);
            containers.Insert(entMan.SpawnAttachedTo(Cell, map.GridCoords), containers.GetContainer(borg, "cell_slot"), force: true);
            if (playerFirst)
                AddPlayer();
            else
                PickType();
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            if (playerFirst)
                PickType();
            else
                AddPlayer();
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
            var gripper = chassis.ModuleContainer.ContainedEntities.Single(IsGripper);
            Assert.That(chassis.SelectedModule, Is.Not.EqualTo(gripper), "Precondition: the gripper module was never selected.");
            AssertFiled("The cyborg's first card");

            // The old module takes its card along; the next one brings a card of its own.
            cards.TryGetCard(borg, out var first);
            Assert.That(containers.Remove(gripper, chassis.ModuleContainer));
            borgs.InsertModule((borg, chassis), entMan.SpawnAttachedTo(Gripper, map.GridCoords));
            Assert.That(cards.TryGetCard(borg, out var second) && second != first);
            AssertFiled("The card of a second gripper module");
        });

        // A client still attached to a cyborg throws while the pair's cleanup deletes it.
        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);

        await pair.CleanReturnAsync();
        return;

        bool IsGripper(EntityUid uid) => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == Gripper;

        void AssertFiled(string what)
        {
            Assert.That(cards.TryGetCard(borg, out var card), $"{what} is missing.");
            Assert.That(entMan.System<WGShipAccessSystem>().TryGetKey(card, out _), $"{what} has no crew record.");
            Assert.That(entMan.System<IdCardOwnerSystem>().IsOwnedBy(card, borg), $"{what} has no owner.");
        }
    }
}
