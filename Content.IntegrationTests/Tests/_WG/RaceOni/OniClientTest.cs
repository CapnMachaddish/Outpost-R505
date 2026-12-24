#nullable enable
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ClientMeleeSystem = Content.Client.Weapons.Melee.MeleeWeaponSystem;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>
/// An Oni played by a real client on a strip of floor. What it does goes in by the keys a player presses, so a move that
/// can't be made with them fails here.
/// </summary>
public abstract class OniClientTest : InteractionTest
{
    protected override string PlayerPrototype => "MobOni";

    /// <summary>How far the floor goes from the Oni on either side, in tiles.</summary>
    protected const int Reach = 10;

    /// <summary>Where the mouse is, from the Oni, in tiles.</summary>
    protected Vector2 Mouse = new(1f, 0f);

    [SetUp]
    public override async Task Setup()
    {
        await base.Setup();
        await GiveBackTheOtherHand();
        await Server.WaitPost(() =>
        {
            for (var x = -Reach; x <= Reach; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    MapSystem.SetTile(MapData.Grid.Owner, MapData.Grid.Comp, new Vector2i(x, y), MapData.Tile.Tile);
                }
            }

            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false, air);

            var gravity = SEntMan.EnsureComponent<GravityComponent>(MapData.Grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;
            SEntMan.Dirty(MapData.Grid.Owner, gravity);

            SEntMan.RemoveComponent<BarotraumaComponent>(SPlayer);
            SEntMan.RemoveComponent<RespiratorComponent>(SPlayer);
            Transform.SetCoordinates(SPlayer, Beside(0f));
            SEntMan.System<SharedGravitySystem>().RefreshWeightless(SPlayer);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
        });
        await Aim(true);
        await RunTicks(15);
    }

    /// <summary>The base takes a hand off its player. An Oni needs both, so it gets a whole body in place of that one.</summary>
    private async Task GiveBackTheOtherHand()
    {
        await Server.WaitPost(() =>
        {
            var old = SPlayer;
            SPlayer = SEntMan.SpawnAttachedTo(PlayerPrototype, SEntMan.GetCoordinates(PlayerCoords));
            Player = SEntMan.GetNetEntity(SPlayer);
            Server.PlayerMan.SetAttachedEntity(ServerSession, SPlayer);
            Hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            DoAfters = SEntMan.GetComponent<DoAfterComponent>(SPlayer);
            SEntMan.DeleteEntity(old);
        });
        await RunTicks(5);
        CPlayer = ToClient(Player);
        Assert.That(Hands.Count, Is.EqualTo(2));
    }

    /// <summary>A spot on the strip, some tiles east of where the Oni starts.</summary>
    protected EntityCoordinates Beside(float x, float y = 0f)
    {
        return new EntityCoordinates(MapData.Grid.Owner, new Vector2(0.5f + x, 0.5f + y));
    }

    /// <summary>Someone for the Oni to deal with. In combat mode, unless they are to be a bystander.</summary>
    protected async Task<EntityUid> Person(float x, bool fighting = true, string id = "MobHuman")
    {
        EntityUid uid = default;
        await Server.WaitPost(() =>
        {
            uid = OniTestFloor.Body(SEntMan, id, Beside(x));
            SEntMan.System<SharedGravitySystem>().RefreshWeightless(uid);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(uid, fighting);
            OniTestFloor.Face(SEntMan, uid, x < 0f);
        });
        await RunTicks(5);
        return uid;
    }

    /// <summary>How far east of the Oni's first spot a body is.</summary>
    protected float X(EntityUid uid)
    {
        return Transform.GetWorldPosition(uid).X - Transform.ToMapCoordinates(Beside(0f)).X;
    }

    /// <summary>Presses a key as a player does, and lets go of it.</summary>
    protected async Task Tap(BoundKeyFunction key, int ticks = 3)
    {
        await SetKey(key, BoundKeyState.Down, TargetCoords, NetEntity.Invalid);
        await RunTicks(ticks);
        await SetKey(key, BoundKeyState.Up, TargetCoords, NetEntity.Invalid);
        await RunTicks(1);
    }

    /// <summary>Uses one of the Oni's actions, as a click on its button does.</summary>
    protected async Task Use(EntityUid? action)
    {
        Assert.That(action, Is.Not.Null, "the Oni has no such action");
        var net = SEntMan.GetNetEntity(action!.Value);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(net)));
        await RunTicks(5);
    }

    /// <summary>
    /// The test client has no mouse, and the melee system sends nothing without a point under it. This puts it at
    /// <see cref="Mouse"/>, or takes it off again.
    /// </summary>
    private async Task Aim(bool on)
    {
        await Client.WaitPost(() =>
        {
            var melee = CEntMan.System<ClientMeleeSystem>();
            var field = typeof(ClientMeleeSystem).GetField("_eyeManager", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "the melee system has no eye manager to aim with");
            var eye = Client.ResolveDependency<IEyeManager>();
            if (on)
            {
                var aimed = DispatchProxy.Create<IEyeManager, AimedEye>();
                var proxy = (AimedEye) (object) aimed;
                proxy.Inner = eye;
                proxy.Point = () => CEntMan.System<SharedTransformSystem>().GetMapCoordinates(CPlayer).Offset(Mouse);
                eye = aimed;
            }

            field!.SetValue(melee, eye);
        });
    }

    /// <summary>Before the pair goes back.</summary>
    [TearDown]
    public async Task LetGoOfTheMouse()
    {
        await Aim(false);
    }

    /// <summary>An eye manager whose mouse is always over one point.</summary>
    [Robust.Shared.Analyzers.Virtual]
    public class AimedEye : DispatchProxy
    {
        public IEyeManager Inner = default!;
        public Func<MapCoordinates> Point = default!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            return method!.Name == nameof(IEyeManager.PixelToMap) ? Point() : method.Invoke(Inner, args);
        }
    }
}
