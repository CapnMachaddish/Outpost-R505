#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceSlime;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Examine;
using Content.Shared.Kitchen.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceSlime;

/// <summary>Food sets in a Slime Person's jelly for what the jelly is worth, and says who made it.</summary>
[TestFixture]
[TestOf(typeof(WGJellySystem))]
public sealed class JellyTest : WolfmedGameTest
{
    private const string Maker = "Test Gelatine";

    public override PoolSettings PoolSettings => new() { Connected = true };

    private TestMapData _map = default!;
    private EntityUid _slime;
    private EntityUid _apple;

    private Entity<WGJellyMakerComponent> Body => (_slime, SEntMan.GetComponent<WGJellyMakerComponent>(_slime));
    private WGJellySystem Jelly => SEntMan.System<WGJellySystem>();

    private float Slime(EntityUid food) => SlimeTestKit.Contents(SEntMan, food, "food").GetTotalPrototypeQuantity("Slime").Float();

    private bool Insert() => SEntMan.System<SharedStorageSystem>().Insert(_slime, _apple, out _, playSound: false);

    private async Task Arrive()
    {
        _map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, _map);
            _slime = SlimeTestKit.PlaceBody(SEntMan, _map, "MobSlimePerson");
            SEntMan.System<MetaDataSystem>().SetEntityName(_slime, Maker);
            SEntMan.System<HungerSystem>().SetHunger(_slime, 150f);
            Body.Comp.SetTime = TimeSpan.FromSeconds(5);
            _apple = SEntMan.SpawnAttachedTo("FoodApple", _map.GridCoords);
            Assert.That(Jelly.TryStart(Body, _apple), Is.False, "food on the floor sets.");
            Assert.That(Insert(), Is.True);
        });
        await RunSeconds(1);
    }

    [Test]
    public async Task SetsInsideForItsPrice()
    {
        await Arrive();
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            before = SlimeTestKit.Contents(SEntMan, _apple, "food").Volume.Float();
            Assert.That(new WGJellyMakerComponent().SetTime.TotalMinutes, Is.EqualTo(4));
            Assert.That(Jelly.TryStart(Body, _apple), Is.True);
            Assert.That(SEntMan.HasComponent<WGJelliedComponent>(_apple), Is.False);
        });
        await RunSeconds(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGJelliedComponent>(_apple), Is.True, "it never set.");
            var hunger = SEntMan.System<HungerSystem>().GetHunger(SEntMan.GetComponent<HungerComponent>(_slime));
            Assert.Multiple(() =>
            {
                Assert.That(Slime(_apple), Is.EqualTo(5f).Within(0.01f));
                Assert.That(SlimeTestKit.Contents(SEntMan, _apple, "food").Volume.Float(), Is.EqualTo(before + 5f).Within(0.01f),
                    "the food itself changed.");
                Assert.That(hunger, Is.LessThanOrEqualTo(145f), "the maker didn't go hungry for it.");
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(_apple).EntityName, Does.Contain("jellied"));
                Assert.That(SEntMan.System<ExamineSystemShared>().GetExamineText(_apple, _slime).ToString(), Does.Contain(Maker));
                Assert.That(Jelly.CanSet(Body, _apple), Is.False, "it sets twice.");
                Assert.That(SEntMan.HasComponent<FoodSequenceElementComponent>(_apple), Is.False, "it goes in a burger without its name.");
                Assert.That(SEntMan.HasComponent<ExtractableComponent>(_apple), Is.False, "it can be ground.");
                Assert.That(SEntMan.System<WGCookingSystem>().ChopOptions(_apple), Is.Empty, "it can be cut up.");
            });
        });
    }

    [Test]
    public async Task TakingItOutStartsOver()
    {
        await Arrive();
        await Server.WaitAssertion(() => Assert.That(Jelly.TryStart(Body, _apple), Is.True));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Remove(_apple, SEntMan.GetComponent<StorageComponent>(_slime).Container), Is.True);
            Assert.That(SEntMan.HasComponent<WGSettingInJellyComponent>(_apple), Is.False);
            Assert.That(Insert(), Is.True);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<WGJelliedComponent>(_apple), Is.False, "it set without being asked again."));
    }

    [Test]
    public async Task OnlySomeFoodSets()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            bool Sets(string prototype) => Jelly.CanSet(Body, SEntMan.SpawnAttachedTo(prototype, _map.GridCoords));
            Assert.Multiple(() =>
            {
                Assert.That(Sets("FoodBreadPlainSlice"), Is.True);
                Assert.That(Sets("FoodMeatCutletCooked"), Is.True);
                Assert.That(Sets("FoodMeatCutlet"), Is.False, "raw meat sets.");
                Assert.That(Sets("FoodBreadPlain"), Is.False, "a whole loaf sets, and its slices would hide the maker.");
                Assert.That(Sets("Wrench"), Is.False);
            });

            SEntMan.System<HungerSystem>().SetHunger(_slime, 20f);
            Assert.That(Jelly.TryStart(Body, _apple), Is.False, "a starving slime had something to spare.");
        });
    }

    [Test]
    public async Task TheClientDrawsTheJelly()
    {
        await Arrive();
        await Server.WaitPost(() =>
        {
            var jelly = SEntMan.EnsureComponent<WGJelliedComponent>(_apple);
            jelly.Color = Color.Lime;
            SEntMan.System<SharedContainerSystem>().Remove(_apple, SEntMan.GetComponent<StorageComponent>(_slime).Container);
            SEntMan.Dirty(_apple, jelly);
        });
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            var apple = CEntMan.GetEntity(SEntMan.GetNetEntity(_apple));
            Assert.That(CEntMan.GetComponent<SpriteComponent>(apple).Color.R, Is.LessThan(0.9f));
        });
    }
}
