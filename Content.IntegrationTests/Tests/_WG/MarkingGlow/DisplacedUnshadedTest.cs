#nullable enable
using System.Collections.Generic;
using Content.Client.DisplacementMap;
using Content.Client.Inventory;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared._WG.LegStyle;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.MarkingGlow;

/// <summary>
/// Clothing on a wearer whose legs displace it keeps its unshaded layers unshaded and its lit layers lit, and a
/// wearer without displacement draws both as written.
/// </summary>
[TestFixture]
[TestOf(typeof(DisplacementMapSystem))]
public sealed class DisplacedUnshadedTest : InteractionTest
{
    private const string Suit = "WGAsfClothingUniformStarfleetJumpskirt";
    private const string Accent = "equipped-INNERCLOTHING-accent";

    [TestCase(LegStance.Digitigrade, "WGMarkingGlowDisplaced", "DisplacedDraw")]
    [TestCase(LegStance.Plantigrade, "unshaded", null)]
    public async Task UnshadedClothingLayerStaysUnshadedTest(LegStance stance, string accentShader, string? baseShader)
    {
        var target = await SpawnTarget("MobHuman");
        await Server.WaitAssertion(() =>
        {
            var mob = ToServer(target);
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(mob,
                HumanoidCharacterProfile.DefaultWithSpecies("Human").WithSex(Sex.Male).WithLegStance(stance));
            var suit = SEntMan.SpawnAttachedTo(Suit, SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(mob, suit, "jumpsuit", force: true), Is.True);
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(target);
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var shaders = new Dictionary<string, string?>();

            foreach (var key in CEntMan.GetComponent<InventorySlotsComponent>(uid).VisualLayerKeys["jumpsuit"])
            {
                if (sprites.LayerMapTryGet((uid, sprite), key, out var index, false)
                    && sprite[index] is SpriteComponent.Layer { CopyToShaderParameters: null, State.Name: { } state } layer)
                {
                    shaders[state] = layer.ShaderPrototype?.Id;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(shaders.GetValueOrDefault(Accent), Is.EqualTo(accentShader), "the unshaded layer");
                Assert.That(shaders, Does.ContainKey("equipped-INNERCLOTHING"));
                Assert.That(shaders.GetValueOrDefault("equipped-INNERCLOTHING"), Is.EqualTo(baseShader), "the lit layer");
            });
        });
    }
}
