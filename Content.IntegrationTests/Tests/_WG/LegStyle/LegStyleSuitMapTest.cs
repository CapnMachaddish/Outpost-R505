#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.LegStyle;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.LegStyle;

/// <summary>
/// The maps that fit suits and uniforms to digitigrade legs draw nothing between the feet from the side (playtest of
/// 2026-12-11: a hardsuit's boots smeared across the gap into one long foot).
/// </summary>
[TestFixture]
[TestOf(typeof(LegStylePrototype))]
public sealed class LegStyleSuitMapTest
{
    private const string Maps = "_WG/LegStyle/displacement.rsi";

    /// <summary>The first row of the feet (port.py's FOOT_ROW).</summary>
    private const int FootRow = 29;

    private static readonly HumanoidVisualLayers[] Legs =
    {
        HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot,
    };

    [Test]
    public async Task SuitsLeaveTheGapBetweenTheFeetTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            var read = 0;
            Assert.Multiple(() =>
            {
                foreach (var style in proto.EnumeratePrototypes<LegStylePrototype>())
                {
                    if (style.Stance != LegStance.Digitigrade || !Legs.All(style.Sprites.ContainsKey))
                        continue;

                    var legs = Legs
                        .Select(part => proto.Index<HumanoidSpeciesSpriteLayer>(style.Sprites[part]).BaseSprite as SpriteSpecifier.Rsi)
                        .Select(art => Load(resources, art!.RsiPath.ToString(), art.RsiState))
                        .ToList();

                    foreach (var (slot, data) in style.Displacements.Concat(style.FemaleDisplacements))
                    {
                        if (slot == "shoes" || !data.SizeMaps.TryGetValue(32, out var map) || map.RsiPath?.EndsWith(Maps) != true)
                            continue;

                        read++;
                        using var sheet = Load(resources, map.RsiPath, map.State!);
                        // The facings lie two by two: south and north above, east and west below.
                        foreach (var (facing, left) in new[] { ("east", 0), ("west", 32) })
                        {
                            for (var y = FootRow; y < 32; y++)
                            {
                                var foot = Enumerable.Range(0, 32).Where(x => legs.Any(art => art[left + x, 32 + y].A > 0)).ToHashSet();
                                var smeared = Enumerable.Range(foot.Min(), foot.Max() - foot.Min())
                                    .Where(x => !foot.Contains(x) && sheet[left + x, 32 + y].A > 0)
                                    .ToList();
                                Assert.That(smeared, Is.Empty, $"{style.ID} {slot} ({map.State}) draws between the feet facing {facing}, row {y}.");
                            }
                        }
                    }

                    legs.ForEach(art => art.Dispose());
                }

                Assert.That(read, Is.GreaterThan(10), "The leg styles' suit maps weren't found.");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static Image<Rgba32> Load(IResourceManager resources, string rsi, string state)
    {
        var path = new ResPath("/Textures") / new ResPath(rsi.Replace("/Textures/", string.Empty)) / (state + ".png");
        using var stream = resources.ContentFileRead(path);
        return Image.Load<Rgba32>(stream);
    }
}
