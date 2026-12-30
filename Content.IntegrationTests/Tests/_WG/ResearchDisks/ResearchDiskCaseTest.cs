#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Research.Disk;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ResearchDisks;

/// <summary>The research disk case sweeps up point disks and hands them all in at an R&amp;D server (suggestion 2768).</summary>
public sealed class ResearchDiskCaseTest : InteractionTest
{
    private const string Case = "WGResearchDiskCase";
    private const string RdServer = "ResearchAndDevelopmentServer";

    private static readonly string[] Disks =
        ["ResearchDisk", "ResearchDisk5000", "ResearchDisk10000", "ResearchDisk35000", "ResearchDisk65000",
         "RogueSiliconResearchDisk5000", "RogueSiliconResearchDisk10000", "RogueSiliconResearchDisk25000",
         "RogueSiliconResearchDisk50000"];

    /// <summary>What a sweep has to leave on the floor.</summary>
    private static readonly string[] Refused = ["TechDiskBluespaceBags", "SheetSteel1", "Crowbar"];

    [Test]
    public async Task SweepsAndHandsInAll()
    {
        var disks = new List<EntityUid>();
        var refused = new List<EntityUid>();
        var expected = 0;
        await Server.WaitPost(() =>
        {
            var floor = SEntMan.GetCoordinates(TargetCoords);
            foreach (var id in Disks)
            {
                var disk = SEntMan.SpawnAtPosition(id, floor);
                expected += SEntMan.GetComponent<ResearchDiskComponent>(disk).Points;
                disks.Add(disk);
            }

            foreach (var id in Refused)
            {
                refused.Add(SEntMan.SpawnAtPosition(id, floor));
            }
        });

        var diskCase = SEntMan.GetEntity(await PlaceInHands(Case));
        var held = SEntMan.GetComponent<StorageComponent>(diskCase).Container;

        // One click on the floor takes every disk there and nothing else.
        await Interact((NetEntity?) null, TargetCoords);
        Assert.That(held.ContainedEntities, Is.EquivalentTo(disks));

        // One click on the server uses them all up. A disk lying beside it isn't swept up in the same click.
        await SpawnTarget(RdServer);
        var loose = await SpawnEntity(Disks[0], SEntMan.GetCoordinates(TargetCoords));
        var before = Comp<ResearchServerComponent>().Points;
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var click = new InteractUsingEvent(CPlayer, CEntMan.GetEntity(SEntMan.GetNetEntity(diskCase)), CTarget!.Value,
                CEntMan.GetCoordinates(TargetCoords));
            CEntMan.EventBus.RaiseLocalEvent(CTarget.Value, click);
            Assert.That(click.Handled, Is.True, "The client would predict a sweep around the server.");
        });

        await Interact();
        Assert.Multiple(() =>
        {
            Assert.That(Comp<ResearchServerComponent>().Points - before, Is.EqualTo(expected));
            Assert.That(held.ContainedEntities, Is.Empty);
            Assert.That(disks.All(SEntMan.Deleted), Is.True, "A disk was left after being handed in.");
            Assert.That(SEntMan.EntityExists(loose), Is.True, "The disk beside the server was used up too.");
            Assert.That(refused.All(SEntMan.EntityExists), Is.True, "Something that isn't a point disk was used up.");
        });

        // With the case empty, the same click sweeps the floor around the server.
        await Interact();
        Assert.That(held.ContainedEntities, Is.EquivalentTo(new[] { loose }));
    }

    [Test]
    public async Task IsPrinted()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "Protolathe", "SalvageTechfabNF" })
            {
                Assert.That(ProtoMan.Index<EntityPrototype>(id).TryComp<LatheComponent>(out var lathe, Factory), Is.True);
                var recipes = lathe!.StaticPacks.SelectMany(pack => ProtoMan.Index<LatheRecipePackPrototype>(pack).Recipes);
                Assert.That(recipes.Select(recipe => recipe.Id), Does.Contain(Case), $"{id} doesn't print the case.");
            }
        });
    }
}
