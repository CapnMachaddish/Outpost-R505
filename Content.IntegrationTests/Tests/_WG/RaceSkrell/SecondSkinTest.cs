#nullable enable
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.RaceSkrell.SecondSkin;
using Content.Server._WG.RaceVulpkanin;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceSkrell.SecondSkin;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A coat of mucus takes a set amount of blows, slips out of hands and leaves an arrest possible.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellSecondSkinSystem))]
public sealed class SecondSkinTest
{
    private const string Ask = "WGSecondSkinAsk";

    [Test]
    public async Task AFriendAgreesAndIsCoated()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var skins = entMan.System<WGSkrellSecondSkinSystem>();

        EntityUid skrell = default, human = default;
        await server.WaitAssertion(() =>
        {
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            server.PlayerMan.SetAttachedEntity(pair.Player, human);
            SkrellTestKit.SetWater(entMan, skrell, 600f);

            Assert.That(skins.TryOffer((skrell, entMan.GetComponent<WGSkrellMucusComponent>(skrell)), human), Is.True);
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(human, Ask), Is.True);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGSkrellSecondSkinComponent>(human), Is.False, "it took less than 4 seconds"));
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellSecondSkinComponent>(human), Is.True, "no coat");
            Assert.That(entMan.HasComponent<WGSkrellSecondSkinComponent>(skrell), Is.False);
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(480f).Within(2f));
            Assert.That(entMan.System<WGSkrellMindSystem>().CanUse(skrell, WGSkrellPower.SecondSkin, out _, out _), Is.False, "a second coat at once");
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheCoatTakesBlowsUntilItIsUsedUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            entMan.System<WGSkrellSecondSkinSystem>().Coat(human, new WGSkrellMucusComponent());

            Assert.That(Taken("Blunt", 40), Is.EqualTo(30f).Within(0.05f));
            Assert.That(Taken("Slash", 40), Is.EqualTo(30f).Within(0.05f));
            Assert.That(Taken("Piercing", 40), Is.EqualTo(40f));
            Assert.That(Taken("Heat", 40), Is.EqualTo(40f));
            Assert.That(Taken("Shock", 10), Is.EqualTo(15f).Within(0.05f));

            // 20 are gone, so 40 are left, however hard the blow.
            Assert.That(Taken("Blunt", 400), Is.EqualTo(360f).Within(0.05f));
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGSkrellSecondSkinComponent>(human), Is.False, "it holds for ever"));
        await pair.CleanReturnAsync();
        return;

        float Taken(string type, int amount)
        {
            var ev = new DamageModifyEvent(new DamageSpecifier { DamageDict = { [type] = amount } });
            entMan.EventBus.RaiseLocalEvent(human, ev);
            return ev.Damage.DamageDict[type].Float();
        }
    }

    [Test]
    public async Task HandsSlideOffUntilTheyAreCuffed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid human = default, puller = default;
        await server.WaitAssertion(() =>
        {
            var pulling = entMan.System<PullingSystem>();
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            puller = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 1, 1);
            Assert.That(pulling.TryStartPull(puller, human), Is.True);

            entMan.System<WGSkrellSecondSkinSystem>().Coat(human, new WGSkrellMucusComponent());
            Assert.That(entMan.GetComponent<PullableComponent>(human).Puller, Is.Null, "the old grip held");
            Assert.That(pulling.TryStartPull(puller, human), Is.False, "a hand held on to it");
            Assert.That(entMan.GetComponent<WGCoatingComponent>(human).Visible.Finish, Is.EqualTo(WGFinish.Water), "nothing shows");

            SkrellTestKit.Cuff(entMan, map, human);
            Assert.That(pulling.TryStartPull(puller, human), Is.True, "a prisoner can't be led away");
            pulling.TryStopPull(human, entMan.GetComponent<PullableComponent>(human));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArmorAndWaterTakeItOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        EntityUid armored = default, washed = default;
        await server.WaitAssertion(() =>
        {
            var skins = entMan.System<WGSkrellSecondSkinSystem>();
            armored = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            washed = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 4, 1);
            skins.Coat(armored, new WGSkrellMucusComponent());
            skins.Coat(washed, new WGSkrellMucusComponent());

            var vest = SkrellTestKit.Place(entMan, map, "ClothingOuterArmorBasic", 2, 1);
            Assert.That(entMan.System<InventorySystem>().TryEquip(armored, vest, "outerClothing", force: true), Is.True);
            var ev = new WGScentWashedEvent();
            entMan.EventBus.RaiseLocalEvent(washed, ref ev);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellSecondSkinComponent>(armored), Is.False, "it stays under armor");
            Assert.That(entMan.HasComponent<WGSkrellSecondSkinComponent>(washed), Is.False, "it stays after a wash");
        });
        await pair.CleanReturnAsync();
    }
}
