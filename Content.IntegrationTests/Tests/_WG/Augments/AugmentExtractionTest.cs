#nullable enable
using System.Linq;
using Content.Server._WG.Augments;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// Extraction surgery takes an upgrade augment out of a torso: the body loses what it gave, and the spent autosurgeon
/// that comes out keeps the paid mark.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAugmentExtractionSystem))]
public sealed class AugmentExtractionTest
{
    [Test]
    public async Task ReviverComesOutSpentAndMarked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var surgeons = server.System<AutoSurgeonSystem>();
        var extraction = server.System<WGAugmentExtractionSystem>();
        var augments = server.System<WGAugmentSystem>();

        await server.WaitAssertion(() =>
        {
            var patient = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var doctor = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var kit = entities.SpawnAttachedTo("WGAutosurgeonReviver", map.GridCoords);
            Assert.That(surgeons.WgApplyUpgrade(patient, entities.GetComponent<AutoSurgeonComponent>(kit)), "The reviver didn't go in.");

            var torso = body.GetBodyChildrenOfType(patient, BodyPartType.Torso).First().Id;
            var mark = new WGAugmentMark(null, patient);
            entities.EnsureComponent<WGAugmentPaidComponent>(torso).Augments["WGAugmentReviver"] = mark;

            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGReviverComponent>(patient), "Precondition: the body has the reviver.");
                Assert.That(extraction.Upgrades(torso).Select(u => u.Augment.ID), Does.Contain("WGAugmentReviver"));
            });

            var spent = augments.Extract(torso, doctor);
            Assert.That(spent, Is.Not.Null, "Nothing came out.");
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGReviverComponent>(patient), Is.False, "The body kept the reviver.");
                Assert.That(extraction.Upgrades(torso), Is.Empty, "The torso still carries an upgrade.");
                Assert.That(entities.GetComponent<AutoSurgeonComponent>(spent!.Value).Used, "The autosurgeon isn't spent.");
                Assert.That(entities.GetComponent<WGAugmentPaidComponent>(spent.Value).Augments["WGAugmentReviver"],
                    Is.EqualTo(mark), "The paid mark didn't come out with it.");
                Assert.That(entities.HasComponent<WGAugmentPaidComponent>(torso), Is.False, "The torso kept the mark.");
            });

            entities.DeleteEntity(patient);
            entities.DeleteEntity(doctor);
            entities.DeleteEntity(kit);
            entities.DeleteEntity(spent.Value);
        });

        await pair.CleanReturnAsync();
    }
}
