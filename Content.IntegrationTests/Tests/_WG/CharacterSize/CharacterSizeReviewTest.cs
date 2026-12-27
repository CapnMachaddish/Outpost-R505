using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.BodyRig;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Preferences;
using Robust.Client.ResourceManagement;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>Size changes across cloning, appearance layers, equipment and live configuration.</summary>
public sealed class CharacterSizeReviewTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private void Resize(float scale)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
            profile.WithCharacterAppearance(profile.Appearance.WithWidth(scale).WithHeight(scale)));
    }

    [Test]
    public async Task StoredCloneKeepsSizeAndFlatBonuses()
    {
        await Server.WaitAssertion(() =>
        {
            var stamina = SEntMan.GetComponent<StaminaComponent>(SPlayer);
            var baseline = stamina.CritThreshold;
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.Height = humanoid.Width = 2f;
            SEntMan.System<BodyRigSystem>().FitStored(SPlayer, null);
            Assert.That(SEntMan.System<BodyRigShapeSystem>().Metrics(SPlayer).Height, Is.EqualTo(2f));
            var vigor = SEntMan.EnsureComponent<VigorComponent>(SPlayer);
            Assert.That(stamina.CritThreshold, Is.EqualTo(baseline * 1.2f + vigor.StaminaBonus).Within(0.001f));
            Resize(1f);
            Assert.That(stamina.CritThreshold, Is.EqualTo(baseline + vigor.StaminaBonus).Within(0.001f));
            Resize(2f);
            Resize(2f);
            Assert.That(stamina.CritThreshold, Is.EqualTo(baseline * 1.2f + vigor.StaminaBonus).Within(0.001f));
            SEntMan.RemoveComponent<VigorComponent>(SPlayer);
            var lethargy = SEntMan.EnsureComponent<LethargyComponent>(SPlayer);
            Resize(1f);
            Assert.That(stamina.CritThreshold, Is.EqualTo(baseline - lethargy.StaminaPenalty).Within(0.001f));
        });
    }

    [Test]
    public async Task ExertionCapsTheModifiedDamage()
    {
        await Server.WaitAssertion(() =>
        {
            var stamina = SEntMan.System<StaminaSystem>();
            SEntMan.EnsureComponent<WGHemophageComponent>(SPlayer).Dormant = true;
            stamina.TakeStaminaDamage(SPlayer, 2f, damageLimit: 4f);
            Assert.That(stamina.GetStaminaDamage(SPlayer), Is.EqualTo(3f));
            stamina.TakeStaminaDamage(SPlayer, 1f, damageLimit: 4f);
            Assert.That(stamina.GetStaminaDamage(SPlayer), Is.EqualTo(4f));
        });
    }

    [Test]
    public async Task SeatRejectionPreservesTheCurrentSeat()
    {
        EntityUid first = default;
        await Server.WaitAssertion(() =>
        {
            Resize(2f);
            first = SEntMan.SpawnAttachedTo("WGReinforcedChair", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(SPlayer, null, first), Is.True);
        });
        await RunTicks(30); // Let the unbuckle cooldown expire before either attempt.
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords);
            var fragile = SEntMan.SpawnAttachedTo("ChairWood", coords);
            var next = SEntMan.SpawnAttachedTo("WGReinforcedChair", coords);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            var seat = SEntMan.GetComponent<BuckleComponent>(SPlayer);
            Assert.That(buckle.TryBuckle(SPlayer, null, fragile), Is.False);
            Assert.That(seat.BuckledTo, Is.EqualTo(first));
            Assert.That(buckle.TryBuckle(SPlayer, null, next), Is.True);
            Assert.That(seat.BuckledTo, Is.EqualTo(next));
        });
    }

    [Test]
    public async Task LiveSettingsRefreshMovementAndPulling()
    {
        await Server.WaitAssertion(() =>
        {
            Resize(2f);
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer);
            var acceleration = speed.Acceleration;
            var weightless = speed.WeightlessAcceleration;
            var crate = SEntMan.SpawnAttachedTo("CrateGenericSteel", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(SPlayer, crate), Is.True);
            var walk = speed.CurrentWalkSpeed;
            var config = Server.CfgMan;
            var movement = config.GetCVar(CharacterSizeCVars.Movement);
            var handling = config.GetCVar(CharacterSizeCVars.Handling);
            try
            {
                config.SetCVar(CharacterSizeCVars.Movement, false);
                Assert.That(speed.Acceleration, Is.GreaterThan(acceleration));
                Assert.That(speed.WeightlessAcceleration, Is.GreaterThan(weightless));
                Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(walk).Within(0.001f), "Size alone never slows a body.");
                config.SetCVar(CharacterSizeCVars.Handling, false);
                Assert.That(speed.CurrentWalkSpeed, Is.LessThan(walk));
            }
            finally
            {
                config.SetCVar(CharacterSizeCVars.Movement, movement);
                config.SetCVar(CharacterSizeCVars.Handling, handling);
            }
        });
    }

    [Test]
    public async Task WideMarkingsLimitBothSliders()
    {
        await Server.WaitAssertion(() =>
        {
            var tail = new Marking("TailShadekinBigTwoColored", 4);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Shadekin");
            var appearance = profile.Appearance.WithMarkings(new List<Marking> { tail }).WithWidth(2f).WithHeight(2f);
            var valid = HumanoidCharacterAppearance.EnsureValid(appearance, profile.Species, profile.Sex);
            // The tail's sheet is 64 pixels wide, but it draws 46 of them: 64 / 46 wide, and a fifth more tall.
            Assert.That(valid.Width, Is.EqualTo(64f / 46f).Within(0.0001f));
            Assert.That(valid.Height, Is.EqualTo(64f / 46f / 0.8f).Within(0.0001f));
            Assert.That(CharacterFrame.For(new BodyRigData(), appearance), Is.EqualTo(new CharacterFrame(32, 32)));
            var shape = SEntMan.System<BodyRigShapeSystem>();
            Assert.That(shape.Measurements(SEntMan.SpawnAttachedTo("MobCarp", SEntMan.GetCoordinates(TargetCoords))),
                Does.Not.Contain(" cm"));
        });
    }

    /// <summary>
    /// Bounds of a state's non-transparent pixels over all its cells, in sheet pixels. A blank state is an empty box at
    /// the sheet's centre, as marking_art.py writes it.
    /// </summary>
    private static (int, int, int, int) Drawn(IResourceManager resources, SpriteSpecifier.Rsi rsi, CharacterFrame sheet)
    {
        var path = SpriteSpecifierSerializer.TextureRoot / rsi.RsiPath / $"{rsi.RsiState}.png";
        using var stream = resources.ContentFileRead(path);
        using var image = Image.Load<Rgba32>(stream);
        var (left, top, right, bottom) = (sheet.Width, sheet.Height, 0, 0);
        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
        {
            if (image[x, y].A == 0)
                continue;

            var (cx, cy) = (x % sheet.Width, y % sheet.Height);
            (left, top, right, bottom) = (Math.Min(left, cx), Math.Min(top, cy), Math.Max(right, cx + 1), Math.Max(bottom, cy + 1));
        }

        return right > left ? (left, top, right, bottom) : (sheet.Width / 2, sheet.Height / 2, sheet.Width / 2, sheet.Height / 2);
    }

    [Test]
    public async Task MarkingDimensionsMatchPackagedServerLimits()
    {
        await Client.WaitAssertion(() =>
        {
            var cache = Client.ResolveDependency<IResourceCache>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var sprites = prototypes.EnumeratePrototypes<MarkingPrototype>().SelectMany(p => p.Sprites)
                .Concat(prototypes.EnumeratePrototypes<HumanoidSpeciesSpriteLayer>().Select(p => p.BaseSprite));
            var resources = Client.ResolveDependency<IResourceManager>();
            var rsis = sprites.OfType<SpriteSpecifier.Rsi>().ToList();
            foreach (var path in rsis.Select(rsi => rsi.RsiPath).Distinct())
            {
                var size = cache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path).RSI.Size;
                var frame = CharacterFrame.Layer(path);
                Assert.That(frame.Width, Is.EqualTo(Math.Max(32, size.X)), path.ToString());
                Assert.That(frame.Height, Is.EqualTo(Math.Max(32, size.Y)), path.ToString());
            }

            // Oversized sheets count only what each state draws: the generated table must match the art.
            foreach (var rsi in rsis.Where(r => CharacterFrame.Layer(r.RsiPath) != CharacterFrame.Minimum).DistinctBy(r => (r.RsiPath, r.RsiState)))
            {
                var key = $"{rsi.RsiPath.CanonPath}/{rsi.RsiState}";
                Assert.That(MarkingArt.Bounds.TryGetValue(key, out var bounds), Is.True,
                    $"{key} is missing: run Tools/_WG/CharacterSize/marking_art.py");
                Assert.That(bounds, Is.EqualTo(Drawn(resources, rsi, CharacterFrame.Layer(rsi.RsiPath))), key);
            }
        });
    }
}
