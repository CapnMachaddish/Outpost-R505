#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Client._WG.Cyborgs;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._WG.Cyborgs;
using Content.Server.EUI;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Actions;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>An AI leaves its core by a right-click on itself and a yes, and by nothing on its action bar.</summary>
[TestFixture]
[TestOf(typeof(WGAiCoreExitSystem))]
public sealed class WGAiLeaveTest
{
    /// <summary>Names of action events that would end somebody's role, such as WGLeaveAiCoreActionEvent was.</summary>
    private static readonly Regex Ends = new("Leave|Ghost|Suicide|SelfDestruct|Abandon|Succumb|Cryo");

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGAiLeaveTestBorg
  components:
  - type: MindContainer
  - type: MobState
  - type: Actions
  - type: AiRemoteController
";

    /// <summary>No AI core, cyborg or cyborg brain has an action that ends its player's role.</summary>
    [Test]
    public async Task NoActionEndsTheRoleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var actions = entMan.System<SharedActionsSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                var checkedKinds = 0;
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || pair.IsTestPrototype(proto))
                        continue;

                    // What an AI is given in a core isn't an entity of its own that anyone spawns.
                    if (proto.HasComp<StationAiHeldComponent>(factory) && proto.TryComp<ActionGrantComponent>(out var granted, factory))
                    {
                        foreach (var id in granted.Actions)
                        {
                            AssertHarmless(server.ProtoMan.Index(id), factory, proto.ID);
                        }
                    }

                    if (!proto.HasComp<BorgChassisComponent>(factory) && !proto.HasComp<BorgBrainComponent>(factory) && !proto.HasComp<StationAiCoreComponent>(factory))
                        continue;

                    checkedKinds++;
                    var uid = entMan.SpawnAttachedTo(proto.ID, map.GridCoords);
                    var bodies = new List<EntityUid> { uid };
                    if (entMan.TryGetComponent(uid, out StationAiCoreComponent? core)
                        && entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(uid, core), out var brain))
                        bodies.Add(brain);

                    foreach (var body in bodies)
                    {
                        if (!entMan.TryGetComponent(body, out ActionsComponent? bar))
                            continue;

                        foreach (var action in bar.Actions)
                        {
                            Assert.That(actions.TryGetActionData(action, out var data), Is.True);
                            var name = data!.BaseEvent?.GetType().Name ?? string.Empty;
                            Assert.That(Ends.IsMatch(name), Is.False, $"{proto.ID} has {name} on its action bar.");
                        }
                    }

                    entMan.DeleteEntity(uid);
                }

                Assert.That(checkedKinds, Is.GreaterThan(10), "The search for cyborgs and cores finds nothing.");
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The entry is on an AI's own core and on the cyborg it is out in, for nobody else, and also while the core is loose.</summary>
    [Test]
    public async Task OnlyItselfCanLeaveTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            var borg = entMan.SpawnAttachedTo("WGAiLeaveTestBorg", map.GridCoords);
            var person = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            EntityUid mind = minds.CreateMind(pair.Player!.UserId, "Testing Designation");

            minds.TransferTo(mind, person);
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, core, person), Is.Null, "Somebody else can throw an AI out of its core.");

            minds.TransferTo(mind, brain);
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, core, brain), Is.Not.Null, "An AI can't leave its core.");
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, borg, brain), Is.Null, "An AI leaves by a cyborg it isn't in.");

            remotes.AiTakeControl(brain, borg);
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, borg, borg), Is.Not.Null, "An AI can't leave from its cyborg.");
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, borg, person), Is.Null);
            remotes.ReturnMindIntoAi(borg);
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, borg, borg), Is.Null, "A cyborg without an AI has the entry.");

            entMan.System<SharedTransformSystem>().Unanchor(core);
            Assert.That(WGAiTestHelpers.LeaveVerb(entMan, core, brain), Is.Not.Null, "An AI is stuck in a loose core.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The entry only opens a window, one press there does nothing yet, and the second makes the player a ghost, also from a cyborg.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task LeavingAsksFirstTest(bool cyborg)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var session = pair.Player!;
        var map = await pair.CreateTestMap();

        EntityUid body = default, borg = default;
        await server.WaitAssertion(() =>
        {
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            borg = entMan.SpawnAttachedTo("WGAiLeaveTestBorg", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId, "Testing Designation"), brain);
            body = brain;
            if (cyborg)
            {
                entMan.System<AiRemoteControlSystem>().AiTakeControl(brain, borg);
                body = borg;
            }

            WGAiTestHelpers.LeaveVerb(entMan, cyborg ? borg : core, body)!.Act!();
        });
        await pair.RunTicksSync(15);
        await server.WaitAssertion(() => Assert.That(session.AttachedEntity, Is.EqualTo(body), "The AI left before it was asked."));

        await PressLeave(pair);
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(session.AttachedEntity, Is.EqualTo(body), "One press is enough to leave."));

        // A second press within 0.4 seconds is taken for a double click, and one after 4 counts as a first.
        await Task.Delay(500);
        await PressLeave(pair);
        await pair.RunTicksSync(15);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostComponent>(session.AttachedEntity), Is.True, "The AI didn't leave.");
            Assert.That(entMan.GetComponent<AiRemoteControllerComponent>(borg).AiHolder, Is.Null, "The cyborg would hand the ghost back to the core.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The window says what becomes of the AI: open to ghosts, later, or closed by the ship's owner.</summary>
    [Test]
    public async Task WindowTellsTheTruthTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var roles = entMan.System<WGAiCoreGhostRoleSystem>();
            var exits = entMan.System<WGAiCoreExitSystem>();
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            Assert.That(roles.RoleAfter(brain), Is.EqualTo(WGAiRoleAfter.Opens));
            Assert.That(exits.WhatHappens(brain), Is.EqualTo(Loc.GetString("wg-ai-core-leave-text-opens")));

            exits.SetClosed(core, true);
            Assert.That(roles.RoleAfter(brain), Is.EqualTo(WGAiRoleAfter.Closed));
            exits.SetClosed(core, false);
            entMan.System<SharedTransformSystem>().Unanchor(core);
            Assert.That(roles.RoleAfter(brain), Is.EqualTo(WGAiRoleAfter.OpensLater));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A yes to a text that has changed since is refused, also once the newer text is on its way to the player.</summary>
    [Test]
    public async Task LateYesIsRefusedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var exits = entMan.System<WGAiCoreExitSystem>();
        var session = pair.Player!;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var core = entMan.GetComponent<TransformComponent>(brain).ParentUid;
            minds.TransferTo(minds.CreateMind(session.UserId, "Testing Designation"), brain);
            var window = new Content.Server._WG.Cyborgs.WGAiLeaveEui(brain, exits);
            server.ResolveDependency<EuiManager>().OpenEui(window, session);
            WGAiLeaveEuiState Show() => (WGAiLeaveEuiState) window.GetNewState();

            var first = Show();
            Assert.That(Show().Revision, Is.EqualTo(first.Revision), "The same text counts as a new one.");

            exits.SetClosed(core, true);
            window.HandleMessage(new WGAiLeaveMessage(first.Revision));
            Assert.That(session.AttachedEntity, Is.EqualTo(brain), "The AI left on terms that no longer hold.");

            var second = Show();
            Assert.That(second.Text, Is.Not.EqualTo(first.Text));
            window.HandleMessage(new WGAiLeaveMessage(first.Revision));
            Assert.That(session.AttachedEntity, Is.EqualTo(brain), "A yes to the old text counted for the new one.");

            window.HandleMessage(new WGAiLeaveMessage(second.Revision));
            Assert.That(entMan.HasComponent<GhostComponent>(session.AttachedEntity), Is.True, "The AI can't leave after the text changed.");
        });
        await pair.CleanReturnAsync();
    }

    private static async Task PressLeave(TestPair pair)
    {
        await pair.Client.WaitAssertion(() =>
        {
            var window = pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGAiLeaveWindow>().SingleOrDefault();
            Assert.That(window, Is.Not.Null, "No window asks whether to leave.");
            WGButtonTestInput.Click(window!.Leave);
        });
    }

    private static void AssertHarmless(EntityPrototype action, IComponentFactory factory, string owner)
    {
        if (!action.TryComp<InstantActionComponent>(out var instant, factory))
            return;

        var name = instant.BaseEvent?.GetType().Name ?? string.Empty;
        Assert.That(Ends.IsMatch(name), Is.False, $"{owner} grants {action.ID}, which is {name}.");
    }
}
