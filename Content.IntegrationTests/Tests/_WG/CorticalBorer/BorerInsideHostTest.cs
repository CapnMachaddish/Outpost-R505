#nullable enable
using System.Linq;
using Content.Server._Mono.CorticalBorer;
using Content.Shared._Mono.CorticalBorer;
using Content.Shared._WG.CorticalBorer;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.MedicalScanner;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.CorticalBorer;

/// <summary>
/// A cortical borer inside a host can't unbuckle it or touch anything else around it, but its own abilities still work.
/// </summary>
[TestFixture]
[TestOf(typeof(BorerInsideHostSystem))]
public sealed class BorerInsideHostTest
{
    [Test]
    public async Task BorerCannotUnbuckleHost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var cEntMan = client.EntMan;

        var host = EntityUid.Invalid;
        var borer = EntityUid.Invalid;
        var chair = EntityUid.Invalid;
        var helper = EntityUid.Invalid;
        var serverOffers = false;
        var clientOffers = false;

        await server.WaitAssertion(() =>
        {
            host = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            chair = entMan.SpawnAttachedTo("Chair", map.GridCoords);
            helper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            borer = entMan.SpawnAttachedTo("MobCorticalBorer", map.GridCoords);

            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, borer);
            Assert.That(pair.Player.AttachedEntity, Is.EqualTo(borer), "The player didn't get the borer's body.");

            Assert.That(entMan.System<ActionBlockerSystem>().CanInteract(borer, host), Is.True,
                "A borer outside a host can't interact.");

            entMan.System<CorticalBorerSystem>()
                .InfestTarget((borer, entMan.GetComponent<CorticalBorerComponent>(borer)), host);
            Assert.That(entMan.GetComponent<CorticalBorerComponent>(borer).Host, Is.EqualTo(host));
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(host, helper, chair), Is.True);
        });

        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(HasUnbuckle(entMan, host, helper), Is.True, "Someone nearby isn't offered Unbuckle.");
            serverOffers = HasUnbuckle(entMan, host, borer);
        });

        // The client lists its own verbs first, and asks the server to run the one that was picked.
        var cHost = pair.ToClientUid(host);
        var cBorer = pair.ToClientUid(borer);
        await client.WaitPost(() =>
        {
            clientOffers = HasUnbuckle(cEntMan, cHost, cBorer);
            var verb = new InteractionVerb
            {
                Text = Loc.GetString("verb-categories-unbuckle"),
                Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/unbuckle.svg.192dpi.png")),
            };
            cEntMan.RaisePredictiveEvent(new ExecuteVerbEvent(cEntMan.GetNetEntity(cHost), verb));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var buckled = entMan.GetComponent<BuckleComponent>(host).Buckled;
            var canUseChair = entMan.System<ActionBlockerSystem>().CanInteract(borer, chair);

            Assert.That(entMan.System<CorticalBorerSystem>()
                .TryEjectBorer((borer, entMan.GetComponent<CorticalBorerComponent>(borer))), Is.True);
            Assert.That(entMan.System<ActionBlockerSystem>().CanInteract(borer, host), Is.True,
                "A borer that left its host can't interact.");

            Assert.Multiple(() =>
            {
                Assert.That(serverOffers, Is.False, "The server offers the borer Unbuckle.");
                Assert.That(clientOffers, Is.False, "The client offers the borer Unbuckle.");
                Assert.That(buckled, Is.True, "The borer unbuckled its host.");
                Assert.That(canUseChair, Is.False, "The borer can still interact with things around its host.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BorerAbilitiesWorkInsideHost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var ui = entMan.System<SharedUserInterfaceSystem>();

        var host = EntityUid.Invalid;
        var borer = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            host = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            borer = entMan.SpawnAttachedTo("MobCorticalBorer", map.GridCoords);
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, borer);
            entMan.System<CorticalBorerSystem>()
                .InfestTarget((borer, entMan.GetComponent<CorticalBorerComponent>(borer)), host);
        });

        await pair.RunSeconds(1);

        await UseAction("ActionCorticalBorerChemMenu");
        await server.WaitAssertion(() =>
            Assert.That(ui.IsUiOpen(borer, CorticalBorerDispenserUiKey.Key, borer), Is.True,
                "The chemicals menu didn't open."));

        // A message from the open menu goes through the same interaction check as everything else.
        await client.WaitPost(() => client.EntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
            pair.ToClientUid(borer),
            CorticalBorerDispenserUiKey.Key,
            new CorticalBorerDispenserSetInjectAmountMessage(25)));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<CorticalBorerComponent>(borer).InjectAmount, Is.EqualTo(25),
                "The chemicals menu doesn't answer."));

        await UseAction("ActionCheckBlood");
        await server.WaitAssertion(() =>
            Assert.That(ui.IsUiOpen(borer, HealthAnalyzerUiKey.Key, borer), Is.True, "Check Blood didn't open."));

        await UseAction("ActionControlHost");
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<CorticalBorerComponent>(borer);
            Assert.That(comp.ControlingHost, Is.True, "Take Control didn't work.");
            entMan.System<CorticalBorerSystem>().EndControl((borer, comp));
        });
        await pair.RunTicksSync(10);

        await UseAction("ActionCorticalBorerEject");
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<CorticalBorerComponent>(borer).Host, Is.Null, "Eject Host didn't work."));

        await pair.CleanReturnAsync();
        return;

        async Task UseAction(string proto)
        {
            await client.WaitAssertion(() =>
            {
                var cEntMan = client.EntMan;
                var action = cEntMan.System<SharedActionsSystem>()
                    .GetActions(pair.ToClientUid(borer))
                    .Select(a => a.Id)
                    .FirstOrDefault(a => cEntMan.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == proto);
                Assert.That(action.IsValid(), Is.True, $"The borer's client has no {proto}.");
                cEntMan.RaisePredictiveEvent(new RequestPerformActionEvent(cEntMan.GetNetEntity(action)));
            });
            await pair.RunTicksSync(10);
        }
    }

    private static bool HasUnbuckle(IEntityManager entMan, EntityUid target, EntityUid user)
    {
        return entMan.System<SharedVerbSystem>()
            .GetLocalVerbs(target, user, typeof(InteractionVerb))
            .Any(v => v.Text == Loc.GetString("verb-categories-unbuckle"));
    }
}
