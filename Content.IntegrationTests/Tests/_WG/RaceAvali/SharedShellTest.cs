#nullable enable
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceAvali.SharedShell;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Carrying;
using Content.Server.Temperature.Components;
using Content.Shared._Starlight.Actions.Stasis;
using Content.Shared._WG.RaceAvali.SharedShell;
using Content.Shared.Actions.Events;
using Content.Shared.Bed.Sleep;
using Content.Shared.Carrying;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceAvali;

/// <summary>An Avali takes whoever it carries into its shell, if they agree or can't, and nobody stays shut in.</summary>
[TestFixture]
[TestOf(typeof(WGSharedShellSystem))]
public sealed class SharedShellTest
{
    private const string AskAlert = "WGSharedShellAsk";
    private static readonly ProtoId<DamageTypePrototype> BluntProto = "Blunt";

    [Test]
    public async Task ASleepingPersonIsHeldAndAHardHitLetsThemOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (grid, avali, guest) = await CarrySomeone(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SleepingSystem>().TrySleeping(guest), Is.True);
            Assert.That(Press(entMan, avali), Is.True, "an unconscious person was asked");
        });
        await pair.RunSeconds(6);

        var damage = entMan.System<DamageableSystem>();
        var blunt = pair.Server.ProtoMan.Index<DamageTypePrototype>(BluntProto);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<StasisComponent>(avali).IsInStasis, Is.True);
                Assert.That(entMan.GetComponent<TransformComponent>(guest).ParentUid, Is.EqualTo(avali), "not in the shell");
                Assert.That(entMan.HasComponent<BeingCarriedComponent>(guest), Is.False);
                Assert.That(entMan.HasComponent<WolfmedBleedHeldComponent>(guest), Is.True, "the bleeding is not held");
                Assert.That(entMan.GetComponent<TemperatureComponent>(guest).CurrentTemperature, Is.InRange(264f, 308f), "a human did not chill");
            });

            for (var i = 0; i < 3; i++)
            {
                damage.TryChangeDamage(avali, new DamageSpecifier(blunt, 10), true);
            }

            Assert.That(entMan.HasComponent<WGShellGuestComponent>(guest), Is.True, "light hits at once broke the shell");
        });
        await pair.RunTicksSync(2);

        await pair.Server.WaitAssertion(() =>
        {
            damage.TryChangeDamage(avali, new DamageSpecifier(blunt, 40), true);
            Assert.That(entMan.GetComponent<StasisComponent>(avali).IsInStasis, Is.False, "a hard hit did not break the shell");
            AssertFree(entMan, guest, grid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SomeoneAwakeHasToAgreeAndCanWalkOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (grid, avali, guest) = await CarrySomeone(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Press(entMan, avali), Is.False, "the shell closed before they answered");
            Assert.That(entMan.HasComponent<StasisFrozenComponent>(avali), Is.False);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(guest, AskAlert), Is.True);
            Assert.That(entMan.HasComponent<StasisFrozenComponent>(avali), Is.True, "a yes did not start the shell");
        });
        await pair.RunSeconds(4);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGShellGuestComponent>(guest), Is.True, "not in the shell");

            var step = new ContainerRelayMovementEntityEvent(guest);
            entMan.EventBus.RaiseLocalEvent(avali, ref step);
            AssertFree(entMan, guest, grid);
            Assert.That(entMan.GetComponent<StasisComponent>(avali).IsInStasis, Is.True, "the guest leaving opened the shell");
        });

        // Someone just out of a shell can't go straight into another, asleep or not.
        EntityUid other = default;
        await pair.Server.WaitAssertion(() =>
        {
            other = entMan.SpawnAttachedTo("MobAvali", entMan.GetComponent<TransformComponent>(guest).Coordinates);
            var pickup = new DoAfterArgs(entMan, other, 0.1f, new CarryDoAfterEvent(), guest, target: guest);
            Assert.That(entMan.System<SharedDoAfterSystem>().TryStartDoAfter(pickup), Is.True);
        });
        await pair.RunSeconds(1);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<BeingCarriedComponent>(guest), Is.True, "the second Avali carries nobody");
            Assert.That(entMan.System<SleepingSystem>().TrySleeping(guest), Is.True);
            Assert.That(Press(entMan, other), Is.False, "taken from one shell into the next");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WithoutAnAnswerTheAvaliGoesInAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (_, avali, guest) = await CarrySomeone(pair);

        await pair.Server.WaitAssertion(() => Assert.That(Press(entMan, avali), Is.False));
        await pair.RunSeconds(2);
        await pair.Server.WaitAssertion(() => Assert.That(Press(entMan, avali), Is.True, "a second press did not go in alone"));
        await pair.RunSeconds(3);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StasisComponent>(avali).IsInStasis, Is.True);
            Assert.That(entMan.HasComponent<WGShellGuestComponent>(guest), Is.False, "taken in without a yes");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APackedAwayShellLeavesItsGuestOutside()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (grid, avali, guest) = await CarrySomeone(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SleepingSystem>().TrySleeping(guest), Is.True);
            Assert.That(Press(entMan, avali), Is.True);
        });
        await pair.RunSeconds(3);

        await pair.Server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var box = entMan.SpawnAttachedTo(null, entMan.GetComponent<TransformComponent>(avali).Coordinates);
            var inside = containers.EnsureContainer<Container>(box, "test");
            Assert.That(entMan.HasComponent<WGShellGuestComponent>(guest), Is.True);
            Assert.That(containers.Insert(avali, inside), Is.True);
            AssertFree(entMan, guest, grid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADeletedAvaliLeavesItsGuestBehind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var (grid, avali, guest) = await CarrySomeone(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SleepingSystem>().TrySleeping(guest), Is.True);
            Assert.That(Press(entMan, avali), Is.True);
        });
        await pair.RunSeconds(3);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGShellGuestComponent>(guest), Is.True);
            entMan.DeleteEntity(avali);
            Assert.That(entMan.EntityExists(guest), Is.True, "the guest was deleted with the Avali");
            AssertFree(entMan, guest, grid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Presses the shell action as a player does. False if something held it back.</summary>
    private static bool Press(IEntityManager entMan, EntityUid avali)
    {
        var action = entMan.GetComponent<StasisComponent>(avali).EnterStasisActionEntity;
        Assert.That(action, Is.Not.Null, "the Avali has no shell action");
        var attempt = new ActionAttemptEvent(avali);
        entMan.EventBus.RaiseLocalEvent(action!.Value, ref attempt);
        if (attempt.Cancelled)
            return false;

        entMan.EventBus.RaiseLocalEvent(avali, new PrepareStasisActionEvent());
        return true;
    }

    private static void AssertFree(IEntityManager entMan, EntityUid guest, EntityUid grid)
    {
        Assert.Multiple(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(guest).ParentUid, Is.EqualTo(grid), "not back on the floor");
            Assert.That(entMan.HasComponent<WGShellGuestComponent>(guest), Is.False, "still held like a guest");
            Assert.That(entMan.HasComponent<WolfmedBleedHeldComponent>(guest), Is.False, "the bleeding is still held");
        });
    }

    private static async Task<(EntityUid Grid, EntityUid Avali, EntityUid Guest)> CarrySomeone(Content.IntegrationTests.Pair.TestPair pair)
    {
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid avali = default, guest = default;
        await pair.Server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            avali = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            guest = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var pickup = new DoAfterArgs(entMan, avali, 0.1f, new CarryDoAfterEvent(), guest, target: guest);
            Assert.That(entMan.System<SharedDoAfterSystem>().TryStartDoAfter(pickup), Is.True);
        });
        await pair.RunSeconds(1);

        await pair.Server.WaitAssertion(() => Assert.That(entMan.HasComponent<BeingCarriedComponent>(guest), Is.True, "the Avali carries nobody"));
        return (map.Grid.Owner, avali, guest);
    }
}
