using System.Collections.Generic;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The behaviour editor's push: YAML uploaded the way <c>loadprototype</c> does it replaces a root's branches, and a
/// changed family root moves the family's live mobs onto it.
/// </summary>
[TestFixture]
[TestOf(typeof(NumobSystem))]
public sealed class NumobLiveEditTest
{
    private const string Livestock = "MobCow";
    private const string LivestockRoot = "WGNumobLivestockCompound";

    // A subtree every branch of which livestock can run, so the uploaded family passes the requirement check.
    private const string UploadedRoot = "WGNumobGlanceCompound";

    private const string RootUpload = @"
- type: htnCompound
  id: WGNumobLivestockCompound
  branches:
    - tasks:
        - !type:HTNCompoundTask
          task: WGNumobIdleCompound
";

    private const string FamilyUpload = @"
- type: mobFamily
  id: Livestock
  desc: Livestock with an uploaded root.
  priority: 50
  parents: [ MobChicken, MobCow, MobDuckMallard, MobGoat, MobGoose, MobPig ]
  roots: [ IdleCompound ]
  convert: true
  traits: [ Animal, Herd ]
  root: WGNumobGlanceCompound
";

    private static readonly string[] Files =
    {
        "/Prototypes/_WG/Numob/family_roots.yml",
        "/Prototypes/_WG/Numob/mob_families.yml",
    };

    [Test]
    public async Task UploadReplacesRootTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var prototypes = server.ProtoMan;
        var resources = server.ResolveDependency<IResourceManager>();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnAttachedTo(Livestock, map.GridCoords);
            server.EntMan.EnsureComponent<NumobComponent>(mob);
        });

        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(prototypes.Index<HTNCompoundPrototype>(LivestockRoot).Branches, Has.Count.GreaterThan(1));
                Upload(prototypes, RootUpload);
                Assert.That(prototypes.Index<HTNCompoundPrototype>(LivestockRoot).Branches, Has.Count.EqualTo(1),
                    "the upload did not replace the root's branches");
            });

            // The mob replans on the new root without errors.
            await server.WaitRunTicks(30);

            await server.WaitAssertion(() =>
            {
                Upload(prototypes, FamilyUpload);
                var ai = server.EntMan.GetComponent<NumobComponent>(mob);
                var htn = server.EntMan.GetComponent<HTNComponent>(mob);
                Assert.Multiple(() =>
                {
                    Assert.That(ai.ActiveRoot?.Id, Is.EqualTo(UploadedRoot), "the live mob kept the old family root");
                    Assert.That(htn.RootTask.Task, Is.EqualTo(UploadedRoot), "the HTN root was not swapped");
                });
            });

            await server.WaitRunTicks(30);
        }
        finally
        {
            await server.WaitPost(() =>
            {
                foreach (var file in Files)
                {
                    Upload(prototypes, resources.ContentFileReadAllText(new ResPath(file)));
                }
            });
        }

        await server.WaitAssertion(() =>
        {
            var htn = server.EntMan.GetComponent<HTNComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(htn.RootTask.Task, Is.EqualTo(LivestockRoot), "restoring the family did not restore the root");
                Assert.That(server.EntMan.System<NumobRequirementsSystem>().Validate(), Is.Empty);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Loads prototype YAML over the existing prototypes, as an admin's <c>loadprototype</c> upload does.</summary>
    private static void Upload(IPrototypeManager prototypes, string yaml)
    {
        var changed = new Dictionary<Type, HashSet<string>>();
        prototypes.LoadString(yaml, true, changed);
        prototypes.ReloadPrototypes(changed);
    }
}
