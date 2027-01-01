#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.Headshot;
using Content.Shared._WG.Headshot;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Headshot;

/// <summary>Examining an AI's core, or the cyborg it is out in, shows the headshot its player spawned with.</summary>
[TestFixture]
[TestOf(typeof(HeadshotSystem))]
public sealed class WGAiHeadshotTest
{
    private const string Hash = "0123456789ABCDEF";

    [Test]
    public async Task CoreAndShellShowTheHeadshotTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var session = pair.Player!;
        var minds = entMan.System<SharedMindSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var spy = pair.Client.EntMan.System<WGHeadshotSpySystem>();
        var map = await pair.CreateTestMap();

        EntityUid brain = default, core = default, borg = default, person = default, mind = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(HeadshotCVars.Enabled, true);
            server.CfgMan.SetCVar(HeadshotCVars.AllowedHosts, "headshots.invalid"); // so that nothing is downloaded
            for (var x = 1; x < 5; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            borg = entMan.SpawnAttachedTo("WGBorgAiShip", new EntityCoordinates(map.Grid.Owner, new Vector2(2.5f, 0.5f)));
            person = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            entMan.System<SharedGodmodeSystem>().EnableGodmode(person);

            minds.WipeMind(session.ContentData()?.Mind);
            mind = minds.CreateMind(session.UserId, "Testing Designation");
            minds.TransferTo(mind, brain);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies().WithHeadshotUrl("https://example.com/headshot.png");
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(brain, session, null, false, true, 0, default, profile));
#pragma warning disable RA0002
            entMan.GetComponent<HeadshotComponent>(brain).Hash = Hash;
#pragma warning restore RA0002
        });

        // The one client looks on as the person, while the AI's mind stays where it is.
        async Task<NetEntity[]> Examine(EntityUid target)
        {
            await pair.Client.WaitPost(() => spy.Shown.Clear());
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(session, person);
                entMan.System<ExamineSystemShared>().GetExamineText(target, person);
            });
            await pair.RunTicksSync(10);

            var shown = Array.Empty<NetEntity>();
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(spy.Shown.All(show => show.Hash == Hash), Is.True);
                shown = spy.Shown.Select(show => show.Target).ToArray();
            });
            return shown;
        }

        Assert.That(await Examine(core), Is.EqualTo(new[] { entMan.GetNetEntity(core) }), "The core shows no headshot.");
        Assert.That(await Examine(borg), Is.Empty, "A cyborg no AI is in shows a headshot.");

        await server.WaitAssertion(() =>
        {
            server.PlayerMan.SetAttachedEntity(session, brain);
            remotes.AiTakeControl(brain, borg);
            Assert.That(session.AttachedEntity, Is.EqualTo(borg), "Precondition: the AI is out in the cyborg.");
        });
        Assert.That(await Examine(borg), Is.EqualTo(new[] { entMan.GetNetEntity(borg) }), "The cyborg an AI is out in shows no headshot.");
        Assert.That(await Examine(core), Is.EqualTo(new[] { entMan.GetNetEntity(core) }), "The core shows no headshot while its AI is out.");

        // Somebody else takes the AI over.
        await server.WaitPost(() =>
        {
            remotes.ReturnMindIntoAi(borg);
            minds.WipeMind(mind);
            minds.TransferTo(minds.CreateMind(null, "Somebody Else").Owner, brain);
        });
        Assert.That(await Examine(core), Is.Empty, "A new player's AI shows the last one's headshot.");

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(session, null);
            server.CfgMan.SetCVar(HeadshotCVars.AllowedHosts, HeadshotCVars.AllowedHosts.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }
}

/// <summary>Keeps the headshots a client is told to show.</summary>
public sealed class WGHeadshotSpySystem : EntitySystem
{
    public readonly List<HeadshotShowEvent> Shown = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<HeadshotShowEvent>(ev => Shown.Add(ev));
    }
}
