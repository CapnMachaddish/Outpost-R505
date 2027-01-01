#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Holiday.Christmas;
using Content.Shared.Explosion.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Gifts;

/// <summary>Random presents hold no test, admin or debug entity and nothing that can wreck a station.</summary>
[TestFixture]
[TestOf(typeof(RandomGiftSystem))]
public sealed class RandomGiftTest
{
    /// <summary>A folder or file name with a word that marks it as staff or test content.</summary>
    private static readonly Regex StaffFile =
        new(@"(^|[/_.])(debug\w*|tests?|testing|sandbox|admin)(?=[/_.]|$)", RegexOptions.IgnoreCase);

    private static readonly Regex EntityId = new(@"^- type: entity\s*$(?:\r?\n(?!- ).*)*?\r?\n  id: (?<id>\w+)", RegexOptions.Multiline);

    private static readonly string[] Banned =
    {
        "NukeTestingProjectile", "NuclearGrenade", "HolyHandGrenade", "ClothingNeckNukeCollar", "SandboxNuclearMissile",
        "WeaponOmnigun", "MeleeDebugGib", "AdminHypo", "HandTeleporterAdmeme", "UniversalIDCard", "NukeDisk",
        "WeaponLauncherAdmemeMeteorLarge",
        // These start with an all-access card in their slot.
        "NavyCaptainPDA", "NavyOfficerPDA", "SpecialOperationsOfficerPDA", "DiplomatPDA", "ChronoPDA",
        // These get all access from the job their card is preset to.
        "CentcomIDCard", "CentcomPDA", "ERTLeaderIDCard", "ERTLeaderPDA", "DeathsquadPDA", "CBURNPDA", "GmanPDA",
    };

    private static readonly string[] BannedInsane = { "Singularity", "NuclearBomb", "MeteorLarge", "ScuttleDeviceWyvern" };

    /// <summary>Things whose names only look like a marker, or whose small bang is part of the joke.</summary>
    private static readonly string[] Kept = { "Crowbar", "PlushieLizard", "SyndieMiniBomb", "WGPurityTester", "ContractorPDA" };

    [Test]
    public async Task PresentsHoldNothingForStaffOrTesting()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var gifts = server.System<RandomGiftSystem>();
            var items = gifts.WgGiftPool(false).ToHashSet();
            var anything = gifts.WgGiftPool(true).ToHashSet();

            var staff = new HashSet<string>();
            foreach (var path in resources.ContentFindFiles(new ResPath("/Prototypes/")))
            {
                if (path.Extension != "yml" || !StaffFile.IsMatch(path.ToString()))
                    continue;

                using var reader = new StreamReader(resources.ContentFileRead(path));
                foreach (Match match in EntityId.Matches(reader.ReadToEnd()))
                    staff.Add(match.Groups["id"].Value);
            }

            Assert.That(staff, Does.Contain("NukeTestingProjectile"), "The search of the test files found nothing.");

            Assert.Multiple(() =>
            {
                Assert.That(items.Intersect(staff), Is.Empty,
                    "A present can hold an item from a debug, test, sandbox or admin file; give it categories: [ Debug ].");
                Assert.That(items.Intersect(Banned), Is.Empty);
                Assert.That(anything.Intersect(Banned.Concat(BannedInsane)), Is.Empty);
                Assert.That(Kept.Except(items), Is.Empty, "The rule must leave ordinary items in.");

                foreach (var id in anything)
                {
                    if (prototypes.Index<EntityPrototype>(id).TryComp<ExplosiveComponent>(out var explosive, server.EntMan.ComponentFactory))
                        Assert.That(explosive.TotalIntensity, Is.LessThanOrEqualTo(500f), $"{id} explodes too hard for a present.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
