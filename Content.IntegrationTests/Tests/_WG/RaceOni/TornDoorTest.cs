#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceOni.HoldDoor;
using Content.Server._WG.RaceOni.TornDoor;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Mono;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.TornDoor;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tiles;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni takes a dead airlock's door along. The airlock stays, and there is never a second door for it.</summary>
[TestFixture]
[TestOf(typeof(WGOniTearDoorSystem))]
public sealed class TornDoorTest
{
    /// <summary>Through the menu, behind the door, a shove with the right mouse button, and the drop key.</summary>
    [Test]
    public async Task APlayerTakesADoorAlong()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, airlock) = await Setup(pair);
        await OniTestClient.Enter(pair, oni);

        await OniTestClient.Pick<InnateVerb>(pair, airlock, "wg-oni-torn-verb");
        await pair.RunSeconds(4f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGOniDoorBearerComponent>(oni), Is.False, "it took no time"));
        await pair.RunSeconds(3f);

        EntityUid door = default, front = default, back = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGOniDoorBearerComponent>(oni, out var bearer), Is.True, "no door in their arms");
            door = bearer!.Door;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<DoorComponent>(airlock).State, Is.EqualTo(DoorState.Open));
                Assert.That(entMan.GetComponent<TransformComponent>(airlock).Anchored, Is.True, "the frame went too");
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.Zero);
                Assert.That(entMan.GetComponent<WGOniBreathComponent>(oni).Count, Is.Zero, "no breath was spent");
                Assert.That(entMan.GetComponent<StaminaComponent>(oni).StaminaDamage, Is.GreaterThan(20f));
                Assert.That(server.System<SharedDoorSystem>().TryClose(airlock), Is.False, "a frame without a door shut");
            });

            front = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            back = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, -1));
            Hit(server.ProtoMan, entMan, oni, front, 20);
            Assert.That(Hurt(entMan, oni), Is.Zero, "a blow from the front got past the door");
            Assert.That(Hurt(entMan, door), Is.EqualTo(20f).Within(0.1f), "the door took nothing");
            Hit(server.ProtoMan, entMan, oni, back, 20);
            Assert.That(Hurt(entMan, oni), Is.GreaterThan(0f), "the door covers their back");
            Assert.That(Hurt(entMan, door), Is.EqualTo(20f).Within(0.1f));
        });

        await OniTestClient.RightButton(pair, OniTestFloor.At(map, 1), BoundKeyState.Down);
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            var moved = entMan.GetComponent<TransformComponent>(front).LocalPosition.X - OniTestFloor.At(map, 1).Position.X;
            Assert.That(moved, Is.InRange(0.7f, 1.1f), "the shove moved them too far or not at all");
            Assert.That(Hurt(entMan, front), Is.Zero, "a shove hurt");

            // What the drop key does with whatever is in the active hand.
            server.System<SharedHandsSystem>().TryDrop(oni);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGOniDoorBearerComponent>(oni), Is.False);
                Assert.That(entMan.GetComponent<TransformComponent>(door).Anchored, Is.True, "it isn't standing as cover");
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
                Assert.That(Hurt(entMan, door), Is.EqualTo(20f).Within(0.1f), "it mended itself on the way down");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesWhatIsLockedOrProtected()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, airlock) = await Setup(pair);
        var system = server.System<WGOniTearDoorSystem>();
        var power = server.System<SharedPowerReceiverSystem>();
        Entity<WGOniDoorTearerComponent> Tearer() => (oni, entMan.GetComponent<WGOniDoorTearerComponent>(oni));

        EntityUid shutter = default, dock = default;
        await server.WaitPost(() =>
        {
            shutter = entMan.SpawnAttachedTo("Firelock", OniTestFloor.At(map, 0, 1));
            dock = entMan.SpawnAttachedTo("AirlockShuttle", OniTestFloor.At(map, 0, -1));
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanTear(Tearer(), airlock, out var reason), Is.True, reason);
            Assert.That(system.CanTear(Tearer(), shutter, out _), Is.False, "tore out a fire shutter");
            Assert.That(system.CanTear(Tearer(), dock, out _), Is.False, "tore out a docking port");
            power.SetNeedsPower(airlock, false);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanTear(Tearer(), airlock, out _), Is.False, "tore out a door with power");
            Assert.That(server.System<SharedDoorSystem>().TrySetBoltDown((airlock, entMan.GetComponent<DoorBoltComponent>(airlock)), true), Is.True);
            power.SetNeedsPower(airlock, true);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<AirlockComponent>(airlock).Powered, Is.False, "the test airlock kept its power");
            Assert.That(system.CanTear(Tearer(), airlock, out _), Is.False, "tore out a bolted door");
            // The bolts only move with power.
            power.SetNeedsPower(airlock, false);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedDoorSystem>().TrySetBoltDown((airlock, entMan.GetComponent<DoorBoltComponent>(airlock)), false), Is.True);
            power.SetNeedsPower(airlock, true);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanTear(Tearer(), airlock, out var reason), Is.True, reason);

            var breath = entMan.GetComponent<WGOniBreathComponent>(oni);
            server.System<WGOniBreathSystem>().Clear((oni, breath));
            Assert.That(system.CanTear(Tearer(), airlock, out _), Is.False, "it cost no breath");
            server.System<WGOniBreathSystem>().TryGather((oni, breath));

            entMan.EnsureComponent<ProtectedGridComponent>(map.Grid.Owner);
            Assert.That(system.CanTear(Tearer(), airlock, out _), Is.False, "took a depot apart");
            entMan.RemoveComponent<ProtectedGridComponent>(map.Grid.Owner);
            Assert.That(system.CanTear(Tearer(), airlock, out _), Is.True);

            entMan.EnsureComponent<GridRaiderComponent>(map.Grid.Owner);
            Assert.That(system.CanTear(Tearer(), airlock, out _), Is.False, "took a protected station apart");
            Assert.That(system.TryTear(Tearer(), airlock), Is.False);
            Assert.That(entMan.HasComponent<WGOniDoorlessComponent>(airlock), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The door goes back into its own frame, or steel makes a new one, and either way there is one door.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task TheFrameIsMended(bool steel)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, airlock) = await Setup(pair);
        var system = server.System<WGOniTearDoorSystem>();
        var interaction = server.System<SharedInteractionSystem>();

        EntityUid human = default, sheets = default, door = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryTear((oni, entMan.GetComponent<WGOniDoorTearerComponent>(oni)), airlock), Is.True);
            door = entMan.GetComponent<WGOniDoorBearerComponent>(oni).Door;
            Assert.That(server.ProtoMan.Index<EntityPrototype>(entMan.GetComponent<MetaDataComponent>(door).EntityPrototype!.ID).MapSavable, Is.False,
                "it would be saved with a ship, and the ship's airlock with it");
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 2));
            sheets = entMan.SpawnAttachedTo("SheetSteel10", OniTestFloor.At(map, 2));
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            var frame = (airlock, entMan.GetComponent<WGOniDoorlessComponent>(airlock));
            if (steel)
            {
                entMan.DeleteEntity(door);
                Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(human, sheets, checkActionBlocker: false, animate: false), Is.True);
                Assert.That(system.TryMend(frame, human, null), Is.False, "mended it with nothing");
                interaction.InteractUsing(human, sheets, airlock, entMan.GetComponent<TransformComponent>(airlock).Coordinates);
            }
            else
            {
                Assert.That(system.TryMend(frame, human, null), Is.False, "took the door out of an Oni's arms");
                Assert.That(system.TryMend(frame, oni, null), Is.True);
            }
        });
        await pair.RunSeconds(11f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGOniDoorlessComponent>(airlock), Is.False, "never mended");
                Assert.That(entMan.EntityQuery<WGOniTornDoorComponent>().Count(), Is.Zero, "the torn door is still about");
                Assert.That(entMan.HasComponent<WGOniDoorBearerComponent>(oni), Is.False);
                Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
            });
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            server.System<SharedDoorSystem>().StartClosing(airlock);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<DoorComponent>(airlock).State, Is.EqualTo(DoorState.Closed), "the mended door won't shut"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A door that was on its way down when it was torn out leaves a frame that stays open.</summary>
    [Test]
    public async Task AFrameNeverTriesToShut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (_, oni, airlock) = await Setup(pair);

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGDoorComingDownComponent>(airlock);
            Assert.That(server.System<WGOniTearDoorSystem>().TryTear((oni, entMan.GetComponent<WGOniDoorTearerComponent>(oni)), airlock), Is.True);
        });
        await pair.RunSeconds(1.5f);

        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() => Assert.That(entMan.GetComponent<DoorComponent>(airlock).State, Is.EqualTo(DoorState.Open), "an empty frame moved"));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItBreaks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, airlock) = await Setup(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniTearDoorSystem>().TryTear((oni, entMan.GetComponent<WGOniDoorTearerComponent>(oni)), airlock), Is.True);
            var front = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 1));
            Hit(server.ProtoMan, entMan, oni, front, 210);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOniDoorBearerComponent>(oni), Is.False, "it never breaks");
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
            Assert.That(entMan.HasComponent<WGOniDoorlessComponent>(airlock), Is.True);
            Assert.That(Hurt(entMan, oni), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A disabler bolt from the front wears the door, and one from behind tires the Oni.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ItStopsDisablersFromTheFront(bool front)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, oni, airlock) = await Setup(pair);
        EntityUid door = default;
        var tired = 0f;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOniTearDoorSystem>().TryTear((oni, entMan.GetComponent<WGOniDoorTearerComponent>(oni)), airlock), Is.True);
            door = entMan.GetComponent<WGOniDoorBearerComponent>(oni).Door;
        });
        // Until the frame stands open, it would stop the bolt by itself.
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(airlock).State, Is.EqualTo(DoorState.Open));
            // Tearing it out tired them already.
            entMan.GetComponent<StaminaComponent>(oni).StaminaDamage = 0f;
            var side = front ? 1 : -2;
            var shooter = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, front ? 3 : -3));
            var bolt = entMan.SpawnAttachedTo("BulletDisabler", OniTestFloor.At(map, side));
            server.System<GunSystem>().ShootProjectile(bolt, new Vector2(front ? -1f : 1f, 0f), Vector2.Zero, null, shooter);
        });

        for (var i = 0; i < 20; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => tired = MathF.Max(tired, entMan.GetComponent<StaminaComponent>(oni).StaminaDamage));
        }

        await server.WaitAssertion(() =>
        {
            if (front)
            {
                Assert.That(tired, Is.Zero, "the bolt went through the door");
                Assert.That(Hurt(entMan, door), Is.GreaterThan(15f), "the door took no wear");
            }
            else
            {
                Assert.That(tired, Is.GreaterThan(20f), "the door covers their back, or the bolt never hit");
                Assert.That(Hurt(entMan, door), Is.Zero);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Laid down it stops shots from the front, and whoever is right behind it shoots over it.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task LaidDownItIsCover(bool fromBehind)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);

        EntityUid door = default;
        await server.WaitPost(() =>
        {
            door = entMan.SpawnAttachedTo("WGOniTornDoor", OniTestFloor.At(map, 0));
            server.System<WGOniDoorBearerSystem>().Lay(door, OniTestFloor.At(map, 0), new Vector2(1f, 0f).ToWorldAngle());
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(door).Anchored, Is.True);
            var shooter = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, fromBehind ? 0 : 3));
            var bullet = entMan.SpawnAttachedTo("BulletMinigun", OniTestFloor.At(map, fromBehind ? 0 : 2));
            server.System<GunSystem>().ShootProjectile(bullet, new Vector2(fromBehind ? 1f : -1f, 0f), Vector2.Zero, null, shooter);
        });
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            if (fromBehind)
                Assert.That(Hurt(entMan, door), Is.Zero, "nobody can shoot over it");
            else
                Assert.That(Hurt(entMan, door), Is.GreaterThan(0f), "a shot went through it");
        });

        await pair.CleanReturnAsync();
    }

    private static void Hit(IPrototypeManager proto, IEntityManager entMan, EntityUid target, EntityUid from, int amount)
    {
        var damage = new DamageSpecifier(proto.Index<DamageTypePrototype>("Piercing"), FixedPoint2.New(amount));
        entMan.System<DamageableSystem>().TryChangeDamage(target, damage, origin: from);
    }

    private static float Hurt(IEntityManager entMan, EntityUid uid)
    {
        var total = entMan.GetComponent<DamageableComponent>(uid).TotalDamage;
        return total.Float();
    }

    /// <summary>An Oni with a breath, facing a dead airlock to the east.</summary>
    private static async Task<(TestMapData Map, EntityUid Oni, EntityUid Airlock)> Setup(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        await OniTestFloor.Ground(pair, map);
        EntityUid oni = default, airlock = default;
        await server.WaitAssertion(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            airlock = entMan.SpawnAttachedTo("Airlock", OniTestFloor.At(map, 1));
            OniTestFloor.Face(entMan, oni, true);
            Assert.That(server.System<WGOniBreathSystem>().TryGather((oni, entMan.GetComponent<WGOniBreathComponent>(oni))), Is.True);
        });
        await pair.RunTicksSync(5);
        return (map, oni, airlock);
    }
}
