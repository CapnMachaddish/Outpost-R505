#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.AdminObserver;
using Content.Server.Administration.Managers;
using Content.Shared._WG.AdminObserver;
using Content.Shared.Input;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using ClientInputSystem = Robust.Client.GameObjects.InputSystem;
using ServerRestSystem = Content.Server._WG.AdminObserver.WGAvatarRestSystem;

namespace Content.IntegrationTests.Tests._WG.AdminObserver;

/// <summary>
/// The rest key lies a manifested avatar with a rest pose down and gets it up again, moving gets it up, and the key
/// still does for everyone else what it did.
/// </summary>
[TestFixture]
[TestOf(typeof(ServerRestSystem))]
public sealed class AvatarRestTest
{
    private const string Fox = "WGHoloFox";
    private const string FoxCyan = "WGHoloFoxCyan";
    private const string Stand = "fox";
    private const string Rest = "fox_rest";

    [Test]
    public async Task TheRestKeyLiesAnAvatarDownAndMovingGetsItUp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var manifest = server.System<WGManifestSystem>();
        var store = server.System<WGAdminObserverStore>();
        var rest = server.System<ServerRestSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var observer = await AdminKitFixture.Enter(pair, session, map.GridCoords);
        var netObserver = entMan.GetNetEntity(observer);

        bool Resting() => entMan.TryGetComponent<WGManifestedComponent>(observer, out var manifested) && manifested.Resting;

        async Task<(string? Rsi, string? State)> Drawn()
        {
            await pair.RunTicksSync(10);
            (string?, string?) drawn = default;
            await client.WaitPost(() =>
            {
                var uid = client.EntMan.GetEntity(netObserver);
                var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
                drawn = (sprite.BaseRSI?.Path.ToString(), client.System<SpriteSystem>().LayerGetRsiState((uid, sprite), 0).Name);
            });
            return drawn;
        }

        await server.WaitAssertion(() =>
        {
            store.Change(session, data =>
            {
                data.Presets.Add(new WGAvatarPreset { Name = "fox", Kind = WGAvatarKind.Mob, Prototype = Fox, EntryStyle = WGEntryStyle.Silent });
                data.Presets.Add(new WGAvatarPreset { Name = "tool", Kind = WGAvatarKind.Object, Prototype = "Crowbar", EntryStyle = WGEntryStyle.Silent });
            });

            // Hidden, and shown as something with no rest pose, there is nothing to lie down.
            Assert.That(rest.TryToggle(session), Is.False, "A hidden observer has no avatar to rest.");
            Assert.That(manifest.TryManifest(session, "tool", out var message), message);
            Assert.That(rest.TryToggle(session), Is.False, "A crowbar has no rest pose.");
            Assert.That(Resting(), Is.False);

            Assert.That(manifest.TryManifest(session, "fox", out message), message);
            Assert.That(Resting(), Is.False, "An avatar starts on its feet.");
        });
        var drawn = await Drawn();
        Assert.Multiple(() =>
        {
            Assert.That(drawn.Rsi, Does.Contain("holo_fox.rsi"));
            Assert.That(drawn.State, Is.EqualTo(Stand));
        });

        // The key itself, through the client's input system, where the laying-down system would otherwise take it.
        await Press(pair, ContentKeyFunctions.ToggleStanding);
        drawn = await Drawn();
        Assert.Multiple(() =>
        {
            Assert.That(Resting(), "The rest key did not reach the server.");
            Assert.That(drawn.State, Is.EqualTo(Rest), "The client did not draw the rest pose.");
        });

        await Press(pair, ContentKeyFunctions.ToggleStanding);
        drawn = await Drawn();
        Assert.Multiple(() =>
        {
            Assert.That(Resting(), Is.False, "The second press should get it up.");
            Assert.That(drawn.State, Is.EqualTo(Stand));
        });

        // Moving gets it up.
        await Press(pair, ContentKeyFunctions.ToggleStanding);
        await pair.RunTicksSync(10);
        Assert.That(Resting());
        await SetKey(pair, EngineKeyFunctions.MoveUp, BoundKeyState.Down);
        await pair.RunTicksSync(10);
        await SetKey(pair, EngineKeyFunctions.MoveUp, BoundKeyState.Up);
        drawn = await Drawn();
        Assert.Multiple(() =>
        {
            Assert.That(Resting(), Is.False, "Moving should get a resting avatar up.");
            Assert.That(drawn.State, Is.EqualTo(Stand));
        });

        // Manifesting again starts on its feet, and without the Admin flag the request does nothing.
        await Press(pair, ContentKeyFunctions.ToggleStanding);
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(Resting());
            Assert.That(manifest.TryManifest(session, "fox", out var message), message);
            Assert.That(Resting(), Is.False, "A new manifest should not inherit the rest pose.");
            Assert.That(rest.TryToggle(session));
            Assert.That(Resting());
        });
        await server.WaitPost(() => admins.DeAdmin(session));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(rest.TryToggle(session), Is.False, "Only an admin's avatar takes the request.");
            Assert.That(Resting(), "A refused request must change nothing.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheRestKeyStillLiesALivingBodyDown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var standing = server.System<StandingStateSystem>();
        var map = await pair.CreateTestMap();
        var human = await AdminKitFixture.Living(pair, map.GridCoords);

        Assert.That(standing.IsDown(human), Is.False);
        await Press(pair, ContentKeyFunctions.ToggleStanding);
        await pair.RunTicksSync(10);
        Assert.That(standing.IsDown(human), "The rest key no longer lies a living body down.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A rest pose names a layer and a state its prototype's sprite must have, or the avatar draws an error.</summary>
    [Test]
    public async Task EveryRestPoseIsInItsSprite()
    {
        // The client's systems only run once it is in the game. Engine v297 leaves a prototype's sprite without layers
        // when resources aren't preloaded, as in tests, so look at a copy made the way the avatar's is.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var factory = client.ResolveDependency<IComponentFactory>();
            var sprites = client.System<SpriteSystem>();
            var copy = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var copySprite = client.EntMan.AddComponent<SpriteComponent>(copy);
            var found = 0;
            Assert.Multiple(() =>
            {
                foreach (var prototype in client.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (!prototype.TryComp<WGAvatarRestComponent>(out var rest, factory))
                        continue;

                    found++;
                    if (!prototype.TryComp<SpriteComponent>(out var sprite, factory))
                    {
                        Assert.Fail($"{prototype.ID} has a rest pose and no sprite.");
                        continue;
                    }

                    sprites.CopySprite((EntityUid.Invalid, sprite), (copy, copySprite));
                    if (!sprites.TryGetLayer((copy, copySprite), rest.Layer, out var layer, false))
                    {
                        Assert.Fail($"{prototype.ID}: its sprite has no layer {rest.Layer}.");
                        continue;
                    }

                    Assert.That(layer.ActualRsi?.TryGetState(rest.RestState, out _), Is.True,
                        $"{prototype.ID}: state \"{rest.RestState}\" is not in {layer.ActualRsi?.Path}.");
                }
            });
            Assert.That(found, Is.GreaterThan(0), "The holo-fox should have a rest pose.");
            client.EntMan.DeleteEntity(copy);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A child prototype does not inherit its parent's Fluent name, so each colour has its own entry.</summary>
    [Test]
    public async Task EveryFoxColourIsNamed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var green = server.ProtoMan.Index<EntityPrototype>(Fox);
            var cyan = server.ProtoMan.Index<EntityPrototype>(FoxCyan);
            Assert.Multiple(() =>
            {
                Assert.That(green.Name, Is.Not.Empty);
                Assert.That(green.Description, Is.Not.Empty);
                Assert.That(green.EditorSuffix, Is.Not.Empty);
                Assert.That(cyan.Name, Is.EqualTo(green.Name));
                Assert.That(cyan.Description, Is.EqualTo(green.Description));
                Assert.That(cyan.EditorSuffix, Is.Not.Empty.And.Not.EqualTo(green.EditorSuffix));
            });
        });

        await pair.CleanReturnAsync();
    }

    private static async Task Press(TestPair pair, BoundKeyFunction key)
    {
        await SetKey(pair, key, BoundKeyState.Down);
        await pair.RunTicksSync(2);
        await SetKey(pair, key, BoundKeyState.Up);
    }

    private static async Task SetKey(TestPair pair, BoundKeyFunction key, BoundKeyState state)
    {
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var input = client.ResolveDependency<IInputManager>();
            var session = client.ResolveDependency<IPlayerManager>().LocalSession!;
            var message = new ClientFullInputCmdMessage(client.Timing.CurTick, client.Timing.TickFraction,
                input.NetworkBindMap.KeyFunctionID(key))
            {
                State = state,
                Coordinates = EntityCoordinates.Invalid,
            };

            client.System<ClientInputSystem>().HandleInputCommand(session, key, message);
        });
    }
}
