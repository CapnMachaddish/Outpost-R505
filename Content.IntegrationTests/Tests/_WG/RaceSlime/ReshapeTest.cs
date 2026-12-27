#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Cloning;
using Content.Server._WG.RaceSlime;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Preferences;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceSlime;

/// <summary>A Slime Person changes its hairstyle and a little of its height, slowly, and nothing else about itself.</summary>
[TestFixture]
[TestOf(typeof(WGReshapeSystem))]
public sealed class ReshapeTest : WolfmedGameTest
{
    private const string Before = "HumanHairAfro";
    private const string After = "HumanHairBob";

    public override PoolSettings PoolSettings => PsDisconnected;

    private TestMapData _map = default!;
    private EntityUid _slime;

    private Entity<WGReshapeComponent> Body => (_slime, SEntMan.GetComponent<WGReshapeComponent>(_slime));
    private HumanoidAppearanceComponent Look => SEntMan.GetComponent<HumanoidAppearanceComponent>(_slime);
    private WGReshapeSystem Reshape => SEntMan.System<WGReshapeSystem>();
    private Marking Hair => Look.MarkingSet.Markings[MarkingCategories.Hair].Single();

    private float Hunger() =>
        SEntMan.System<HungerSystem>().GetHunger(SEntMan.GetComponent<HungerComponent>(_slime));

    private async Task Arrive()
    {
        _map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, _map);
            _slime = SlimeTestKit.PlaceBody(SEntMan, _map, "MobSlimePerson");
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("SlimePerson");
            profile = profile.WithCharacterAppearance(profile.Appearance.WithHairStyleName(Before).WithHairColor(Color.Teal));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(_slime, profile);
            Assert.That(Hair.MarkingId, Is.EqualTo(Before), "Precondition: no hair.");
            SEntMan.System<HungerSystem>().SetHunger(_slime, 150f);
        });
        await RunSeconds(1);
    }

    [Test]
    public async Task HairTakesTimeAndKeepsItsColour()
    {
        await Arrive();
        var skin = Color.White;
        var name = string.Empty;
        await Server.WaitAssertion(() =>
        {
            skin = Look.SkinColor;
            name = SEntMan.GetComponent<MetaDataComponent>(_slime).EntityName;
            Assert.That(Reshape.TryStartHair(Body, "HumanFacialHairFullbeard"), Is.False, "a beard passed for a hairstyle.");
            Assert.That(Reshape.TryStartHair(Body, After), Is.True);
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() => Assert.That(Hair.MarkingId, Is.EqualTo(Before), "it changed early."));
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Hair.MarkingId, Is.EqualTo(After));
            Assert.That(Hair.MarkingColors[0], Is.EqualTo(Color.Teal), "the hair changed colour.");
            Assert.That(Look.SkinColor, Is.EqualTo(skin));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(_slime).EntityName, Is.EqualTo(name));
            Assert.That(Hunger(), Is.LessThan(141f), "it cost nothing.");
        }));
    }

    [Test]
    public async Task HeightStaysWithinTenPercent()
    {
        await Arrive();
        var own = 0f;
        await Server.WaitAssertion(() =>
        {
            own = Look.Height;
            Assert.That(Reshape.TryStartHeight(Body, 11), Is.False, "it stretches past the limit.");
            Assert.That(Reshape.TryStartHeight(Body, -11), Is.False);
            Assert.That(Reshape.TryStartHeight(Body, 10), Is.True);
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Look.Height, Is.EqualTo(own * 1.1f).Within(0.001f));
            // The limit counts from the height it came with, not from the last change.
            Assert.That(Reshape.Range(Body, Look).Highest, Is.LessThanOrEqualTo(10));
            Assert.That(Reshape.TryStartHeight(Body, 0), Is.True);
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() => Assert.That(Look.Height, Is.EqualTo(own).Within(0.001f), "it can't go back."));
    }

    /// <summary>A clone made from a scan or from the body itself counts the limit from the same height.</summary>
    [Test]
    public async Task ACloneCountsFromTheSameHeight()
    {
        await Arrive();
        var own = 0f;
        await Server.WaitAssertion(() =>
        {
            own = Look.Height;
            Assert.That(Reshape.TryStartHeight(Body, 10), Is.True);
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var humanoids = SEntMan.System<SharedHumanoidAppearanceSystem>();
            var templates = SEntMan.System<WGCloneTemplateSystem>();
            var copied = SlimeTestKit.PlaceBody(SEntMan, _map, "MobSlimePerson", 0.8f);
            humanoids.CloneAppearance(_slime, copied);
            Assert.That(SEntMan.GetComponent<WGReshapeComponent>(copied).OwnHeight, Is.EqualTo(own).Within(0.001f), "the copy grows on.");

            var scanned = SlimeTestKit.PlaceBody(SEntMan, _map, "MobSlimePerson", -0.8f);
            templates.ApplyBody(scanned, templates.Capture(_slime));
            Assert.That(SEntMan.GetComponent<WGReshapeComponent>(scanned).OwnHeight, Is.EqualTo(own).Within(0.001f), "the scan forgets it.");
        });
    }

    [Test]
    public async Task NeedsFoodAndABareHead()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var hat = SEntMan.SpawnAttachedTo("ClothingHeadHatWelding", _map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(_slime, hat, "head", silent: true, force: true), Is.True);
            Assert.That(Reshape.TryStartHair(Body, After), Is.False, "hair changed under a mask.");
            SEntMan.DeleteEntity(hat);

            SEntMan.System<HungerSystem>().SetHunger(_slime, 20f);
            Assert.That(Reshape.TryStartHair(Body, After), Is.False, "a starving slime had something to spare.");
        });
    }

    [Test]
    public async Task NobodyElseOpensTheWindow()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            var other = SlimeTestKit.PlaceBody(SEntMan, _map, "MobHuman", 0.8f);
            var ui = SEntMan.System<UserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(_slime, WGReshapeUiKey.Key, other), Is.False);
            Assert.That(ui.TryOpenUi(_slime, WGReshapeUiKey.Key, _slime), Is.True);
        });
    }
}
