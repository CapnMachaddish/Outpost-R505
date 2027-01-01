using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Augments.UI;
using Content.Server.Database;
using Content.Server.Traits;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>The limbs a trait puts in are drawn in the style picked for them, which is saved and goes with the trait.</summary>
[TestFixture]
[TestOf(typeof(WGAugmentRules))]
public sealed class AugmentTraitStyleTest
{
    private static readonly ProtoId<TraitPrototype> Trait = "PrybarProsthetics";
    private static readonly ProtoId<WGAugmentStylePrototype> Style = "WGAugmentStyleCyborg";
    private static readonly ProtoId<WGAugmentStylePrototype> HandStyle = "WGAugmentStyleEEZengHu";

    private static HumanoidCharacterProfile Styled(IPrototypeManager proto)
    {
        return HumanoidCharacterProfile.DefaultWithSpecies("Human")
            .WithTraitPreference(Trait, proto)
            .WithAugmentTraitStyles(new Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>> { [WGAugmentSlot.LeftArm] = Style });
    }

    private static string Sprite(IPrototypeManager proto, ProtoId<WGAugmentStylePrototype> style, HumanoidVisualLayers layer)
    {
        return proto.Index(style).Sprites[layer];
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }

    [Test]
    public async Task BodyWearsPickedStyle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // A hand picked on its own keeps its own style on the trait's arm.
            var profile = Styled(proto).WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [WGAugmentSlot.LeftHand] = new("WGAugmentDexLeftHand", HandStyle),
            });
            var body = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
            server.System<TraitSystem>().WgApplyProfileTraits(body, pair.Player, profile);

            var layers = entities.GetComponent<HumanoidAppearanceComponent>(body).CustomBaseLayers;
            var arm = server.System<SharedBodySystem>()
                .GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.Multiple(() =>
            {
                Assert.That(layers[HumanoidVisualLayers.LArm].Id?.Id, Is.EqualTo(Sprite(proto, Style, HumanoidVisualLayers.LArm)),
                    "The trait's arm isn't drawn in the picked style.");
                Assert.That(layers[HumanoidVisualLayers.LHand].Id?.Id, Is.EqualTo(Sprite(proto, HandStyle, HumanoidVisualLayers.LHand)),
                    "The hand picked for the trait's arm lost its own style.");
                Assert.That(layers[HumanoidVisualLayers.RArm].Id?.Id,
                    Is.EqualTo(Sprite(proto, WGAugmentRules.TraitLimbStyle, HumanoidVisualLayers.RArm)),
                    "An arm with no style picked changed its look.");
                Assert.That(entities.GetComponent<BodyPartAppearanceComponent>(arm).ID?.Id,
                    Is.EqualTo(Sprite(proto, Style, HumanoidVisualLayers.LArm)), "Cut off, the arm would lose its style.");
            });
            entities.DeleteEntity(body);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StyleIsSavedAndGoesWithTheTrait()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        HumanoidCharacterProfile profile = default!;

        await server.WaitAssertion(() =>
        {
            profile = WGAugmentRules.Fit(Styled(proto), proto, factory);
            Assert.Multiple(() =>
            {
                Assert.That(profile.AugmentTraitStyles, Has.Count.EqualTo(1), "Validation dropped the style.");
                Assert.That(WGAugmentRules.Due(profile, proto), Is.Zero, "A style costs money.");
                Assert.That(profile.MemberwiseEquals(Styled(proto).WithAugmentTraitStyles(
                    new Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>())), Is.False, "A new style isn't seen as a change.");
                Assert.That(WGAugmentRules.Fit(profile.WithoutTraitPreference(Trait, proto), proto, factory).AugmentTraitStyles,
                    Is.Empty, "The style outlived its trait.");
            });
        });

        var user = new NetUserId(Guid.NewGuid());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var db = new ServerDbSqlite(() => options, true, server.ResolveDependency<IConfigurationManager>(), true,
            server.ResolveDependency<ILogManager>().GetSawmill("db.ops"));
        await db.InitPrefsAsync(user, profile);
        var loaded = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user))!.Characters.Single().Value;
        Assert.That(loaded.AugmentTraitStyles, Is.EquivalentTo(profile.AugmentTraitStyles), "The style wasn't saved.");
        Assert.That(loaded.Augments, Is.Empty);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TabPicksStyle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var proto = client.ResolveDependency<IPrototypeManager>();
        var entities = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var profile = Styled(proto);
            var editor = new WGAugmentEditor();
            editor.SetProfile(profile);
            Descendants(editor).OfType<WGAugmentDoll>().Single().Selected = (WGAugmentPlace) WGAugmentSlot.LeftArm;
            editor.SetProfile(profile);
            Assert.That(Descendants(editor).OfType<WGAugmentStylePicker>().Count(), Is.EqualTo(1), "A trait's arm has no style row.");

            var doll = entities.Spawn("MobHumanDummy", MapCoordinates.Nullspace);
            entities.System<SharedHumanoidAppearanceSystem>().LoadProfile(doll, profile);
            var layers = entities.GetComponent<HumanoidAppearanceComponent>(doll).BaseLayers;
            Assert.That(layers[HumanoidVisualLayers.LArm].ID, Is.EqualTo(Sprite(proto, Style, HumanoidVisualLayers.LArm)),
                "The creator's doll doesn't show the style.");
            entities.DeleteEntity(doll);
        });
        await pair.CleanReturnAsync();
    }
}
