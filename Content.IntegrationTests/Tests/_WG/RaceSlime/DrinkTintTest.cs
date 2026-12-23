#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceSlime;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.RaceSlime;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.Chemistry.Components;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Traits;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceSlime;

/// <summary>A strong drink colours a Slime Person for a while, on the sprite only.</summary>
[TestFixture]
[TestOf(typeof(WGDrinkTintSystem))]
public sealed class DrinkTintTest : WolfmedGameTest
{
    private const string Grape = "JuiceGrape";

    /// <summary>The player is put in the slime's body, which another test shouldn't find.</summary>
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private EntityUid _slime;

    private WGDrinkTintComponent Tint => SEntMan.GetComponent<WGDrinkTintComponent>(_slime);

    private void Drink(string reagent, int amount)
    {
        var ev = new WGDrankEvent(_slime, new Solution(reagent, amount));
        SEntMan.EventBus.RaiseLocalEvent(_slime, ref ev);
    }

    private async Task Arrive()
    {
        var map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, map);
            _slime = SlimeTestKit.PlaceBody(SEntMan, map, "MobSlimePerson");
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _slime);
        });
        await RunSeconds(1);
    }

    [Test]
    public async Task TakesEnoughOfAStrongDrinkAndFades()
    {
        await Arrive();
        await Server.WaitAssertion(() =>
        {
            Drink("Water", 40);
            Drink("Milk", 40);
            Drink(Grape, 14);
            Assert.That(Tint.Tint, Is.Null, "too little, or too pale, coloured the body.");
            Drink(Grape, 1);
            Assert.That(Tint.Tint, Is.Not.Null, "15 units of grape juice left no colour.");
            Assert.That(Tint.Shift(SGameTiming.CurTime), Is.EqualTo(1f / 3f).Within(0.001f));
            Assert.That((Tint.EndsAt - SGameTiming.CurTime).TotalMinutes, Is.EqualTo(10).Within(0.1));
            Assert.That(SEntMan.System<ExamineSystemShared>().GetExamineText(_slime, _slime).ToString(), Does.Contain("grape"));

            Tint.EndsAt = SGameTiming.CurTime;
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() => Assert.That(Tint.Tint, Is.Null, "the colour never fades."));
    }

    [Test]
    public async Task OnlyTheSpriteChanges()
    {
        await Arrive();
        Color skin = default;
        await Server.WaitAssertion(() =>
        {
            skin = SEntMan.GetComponent<HumanoidAppearanceComponent>(_slime).SkinColor;
            Drink(Grape, 15);
        });
        await RunSeconds(1);

        await Client.WaitAssertion(() => Assert.That(DrawnChest().R, Is.LessThan(skin.R - 0.02f), "the body is drawn as before."));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(_slime).SkinColor, Is.EqualTo(skin), "the character changed.");
            Tint.EndsAt = SGameTiming.CurTime;
        });
        await RunSeconds(7);
        await Client.WaitAssertion(() => Assert.That(DrawnChest().WithAlpha(1f), Is.EqualTo(skin.WithAlpha(1f)), "the colour stayed on the sprite."));

        await Server.WaitPost(() => Drink(Grape, 15));
        await RunSeconds(1);
        await Server.WaitPost(() => SEntMan.RemoveComponent<WGDrinkTintComponent>(_slime));
        await RunSeconds(1);
        await Client.WaitAssertion(() => Assert.That(DrawnChest().WithAlpha(1f), Is.EqualTo(skin.WithAlpha(1f)),
            "the colour stayed when the component went."));
    }

    [Test]
    public async Task ATraitSwitchesItOff()
    {
        await Server.WaitAssertion(() =>
        {
            var trait = SProtoMan.Index<TraitPrototype>("WGClearThrough");
            Assert.That(trait.Cost, Is.EqualTo(0));
            Assert.That(trait.Effects.OfType<RemCompsEffect>().Single().Components, Does.Contain("WGDrinkTint"));
        });
    }

    private Color DrawnChest()
    {
        var uid = CEntMan.GetEntity(SEntMan.GetNetEntity(_slime));
        Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(uid, HumanoidVisualLayers.Chest, out var layer, false), Is.True);
        return layer!.Color;
    }
}
