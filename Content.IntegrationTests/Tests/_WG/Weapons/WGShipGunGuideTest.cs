#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared._Crescent.Hardpoints;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>The guidebook's ship gun tables line up and give the hardpoint size each gun really needs.</summary>
[TestFixture]
public sealed class WGShipGunGuideTest
{
    private const string Pages = "/ServerInfo/_Mono/Guidebook/Specifications/";
    private static readonly Regex Columns = new(@"<Table Columns=""(\d+)"">");
    private static readonly Regex Cell = new(@"<Box[^>]*>\s*(.*?)\s*</Box>", RegexOptions.Singleline);

    /// <summary>Row name to gun, by page. A renamed row or a new one belongs here too.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Guns = new()
    {
        ["ballistics.md"] = new()
        {
            ["L85 14mm"] = "WeaponTurretL85Autocannon",
            ["20mm RAC-30 Draupnir"] = "WeaponTurretRAC30",
            ["57mm ADBP-7 \"Dravon\""] = "WeaponTurretDravon",
            ["40mm AK570"] = "WeaponTurretAK570",
            ["85mm L/65 \"Longbow\""] = "WeaponTurretLongbow",
            ["90mm ADBX-31 \"Tarnyx\""] = "WeaponTurretTarnyxReload",
            ["130mm CYREXA"] = "WeaponTurretCyrexa",
            ["203mm Bofors"] = "WeaponTurretBofors",
            ["280mm M381 \"Charon\""] = "WeaponTurretCharonReload",
            ["280mm (26.5 kg) THANATOS"] = "WeaponTurretThanatos",
            ["203mm HADES"] = "WeaponTurretHades",
            ["Adder Scattercannon"] = "WeaponTurretAdderScattercannon",
            ["Fang heavy 57mm autocannon"] = "WeaponTurretFang",
            ["Hydra 130mm"] = "WeaponTurretHydra",
            ["LEVIATHAN 380mm howitzer"] = "WeaponTurretLeviathan",
            ["\"Shard\" mass driver"] = "WeaponTurretShard",
            ["Pinhole-class railgun"] = "WeaponTurretPinhole",
        },
        ["energy.md"] = new()
        {
            ["Type-35 MARAUDER"] = "WeaponTurretType35",
            ["Type-54C Autopulser"] = "WeaponTurretType54",
            ["Curio-8640 \"Malice\""] = "WeaponTurretType241",
            ["M220 RUBICON"] = "WeaponTurretM220",
            ["ADEX-9 DYMERE"] = "WeaponTurretDymere",
            ["L-1 Phalanx"] = "WeaponLaserTurretL1Phalanx",
            ["L-20 Apollo"] = "WeaponLaserTurretApollo",
            ["TPC Prometheus Laser Cannon"] = "WeaponLaserTurretPrometheus",
            ["TPC Cerberus"] = "WeaponTurretCerberus",
        },
        ["missiles.md"] = new()
        {
            ["ASM-150 \"Vanyk\""] = "WeaponTurretVanyk",
            ["ADMP-50 VESPERA"] = "WeaponTurretVespera",
            ["ADMX-250 TOVEK"] = "WeaponTurretTovek",
            ["ASM-220 (HE TORP)"] = "WeaponTurretASM220",
            ["MLRS-382 \"Paladin\""] = "WeaponTurretPaladin",
            ["Serpent Torpedo Launcher"] = "WeaponTurretSerpentMissile",
            ["SRM-573 \"Vanquisher\""] = "WeaponTurretVanquisher",
        },
    };

    [Test]
    public async Task TablesGiveTheRealHardpointSizes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (page, guns) in Guns)
                {
                    using var reader = new StreamReader(resources.ContentFileRead(new ResPath(Pages + page)));
                    var text = reader.ReadToEnd();
                    var cells = Cell.Matches(text).Select(match => match.Groups[1].Value).ToList();
                    var width = cells.IndexOf("Size Class") + 1;
                    Assert.That(Columns.Match(text).Groups[1].Value, Is.EqualTo(width.ToString()),
                        $"{page} must have as many columns as its header, or every row slides out of line.");

                    var rows = cells.Chunk(width).Skip(1).ToList();
                    Assert.That(rows.Select(row => row[0]), Is.EquivalentTo(guns.Keys), page);
                    foreach (var row in rows)
                    {
                        if (!guns.TryGetValue(row[0], out var gun))
                            continue;

                        Assert.That(prototypes.Index<EntityPrototype>(gun).TryComp<HardpointAnchorableOnlyComponent>(out var mount,
                            server.EntMan.ComponentFactory), Is.True, gun);
                        Assert.That(row[^1].Replace(" ", ""), Is.EqualTo(mount!.CompatibleSizes.ToString()).IgnoreCase,
                            $"{page} gives the wrong hardpoint size for {row[0]}.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
