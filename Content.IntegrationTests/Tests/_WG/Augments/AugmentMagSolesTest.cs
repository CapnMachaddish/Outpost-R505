#nullable enable
using System.Linq;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Gravity;
using Content.Shared.Slippery;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// The magnetic soles hold a body to a grid without gravity only while they are on, and stay while either foot has one.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMagSolesSystem))]
public sealed class AugmentMagSolesTest
{
    [Test]
    public async Task SolesHoldWhileOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var gravity = server.System<SharedGravitySystem>();
        var soles = server.System<WGMagSolesSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            entities.EnsureComponent<GravityComponent>(map.Grid.Owner);
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(server.ProtoMan.Index<EntityPrototype>("WGAutosurgeonLeftMagSole")
                .TryComp<AutoSurgeonComponent>(out var surgeon, factory));
            Assert.That(server.System<AutoSurgeonSystem>().WgApplyUpgrade(mob, surgeon!));
            Assert.That(entities.TryGetComponent<WGMagSolesComponent>(mob, out var comp), "The soles weren't fitted.");
            Assert.That(comp!.ActionEntity, Is.Not.Null);
            Assert.That(comp.Enabled, Is.False);

            gravity.RefreshWeightless(mob);
            Assert.That(gravity.IsWeightless(mob), "Precondition: the grid has no gravity.");

            soles.SetEnabled((mob, comp), true);
            Assert.That(gravity.IsWeightless(mob), Is.False, "The soles don't hold.");
            var slip = new SlipAttemptEvent();
            entities.EventBus.RaiseLocalEvent(mob, slip);
            Assert.That(slip.NoSlip);

            soles.SetEnabled((mob, comp), false);
            Assert.That(gravity.IsWeightless(mob));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>With a sole in both feet, losing either one leaves the switch as it was; losing the other takes it away.</summary>
    [TestCase(BodyPartSymmetry.Left, BodyPartSymmetry.Right)]
    [TestCase(BodyPartSymmetry.Right, BodyPartSymmetry.Left)]
    public async Task SolesStayWithTheOtherFoot(BodyPartSymmetry first, BodyPartSymmetry second)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var factory = server.ResolveDependency<IComponentFactory>();
        var body = server.System<SharedBodySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var id in new[] { "WGAutosurgeonLeftMagSole", "WGAutosurgeonRightMagSole" })
            {
                Assert.That(server.ProtoMan.Index<EntityPrototype>(id).TryComp<AutoSurgeonComponent>(out var surgeon, factory));
                Assert.That(server.System<AutoSurgeonSystem>().WgApplyUpgrade(mob, surgeon!), $"{id} wasn't fitted.");
            }

            void CutOff(BodyPartSymmetry side)
            {
                var foot = body.GetBodyChildrenOfType(mob, BodyPartType.Foot, symmetry: side).Single().Id;
                var ev = new AmputateAttemptEvent(foot);
                entities.EventBus.RaiseLocalEvent(foot, ref ev);
                Assert.That(entities.GetComponent<BodyPartComponent>(foot).Body, Is.Null, "The foot wasn't cut off.");
            }

            var comp = entities.GetComponent<WGMagSolesComponent>(mob);
            var action = comp.ActionEntity;
            server.System<WGMagSolesSystem>().SetEnabled((mob, comp), true);

            CutOff(first);
            Assert.That(entities.TryGetComponent<WGMagSolesComponent>(mob, out var left), "The other foot's sole went too.");
            Assert.That(left, Is.SameAs(comp));
            Assert.That(left!.Enabled, "The soles switched off.");
            Assert.That(left.ActionEntity, Is.EqualTo(action));
            Assert.That(entities.EntityExists(action), "The action is gone.");

            CutOff(second);
            Assert.That(entities.HasComponent<WGMagSolesComponent>(mob), Is.False, "The soles outlasted both feet.");
        });
        await pair.CleanReturnAsync();
    }
}
