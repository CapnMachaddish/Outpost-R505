using System;
using Content.Server._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Intimacy;
using Moq;
using NUnit.Framework;
using Robust.Shared.Log;

namespace Content.Tests._WG.Intimacy;

/// <summary>Profile persistence, defaults and stage boundaries.</summary>
[TestFixture]
public sealed class PregnancySettingsTest
{
    [Test]
    public void StoredSettings()
    {
        var log = new Mock<ISawmill>().Object;
        var old = GenitalProfileJson.Deserialize("{\"v\":1}", log, 1)!;
        Assert.That(old.Fertile, Is.False);
        Assert.That(old.Routes, Is.EqualTo(ConceptionRoute.None));
        Assert.That(old.PregnancyChance, Is.EqualTo(100));
        var profile = old.WithFertility(true, 36, ConceptionRoute.Oral | ConceptionRoute.Anal);
        var copy = profile.Clone().WithNsfwText("Test");
        var saved = GenitalProfileJson.Deserialize(GenitalProfileJson.Serialize(copy), log, 1)!;
        Assert.That(saved.MemberwiseEquals(copy), Is.True);
        Assert.That(saved.Routes, Is.EqualTo(ConceptionRoute.Oral | ConceptionRoute.Anal));
        Assert.That(saved.PregnancyChance, Is.EqualTo(36));
        Assert.That(saved.Fertile, Is.True);
        Assert.That(profile.MemberwiseEquals(old), Is.False);
        Assert.That(old.WithFertility(true, 101, (ConceptionRoute) 255).PregnancyChance, Is.EqualTo(100));
        Assert.That(old.WithFertility(true, -10, (ConceptionRoute) 128).Routes, Is.EqualTo(ConceptionRoute.None));
        var malformed = GenitalProfileJson.Deserialize("{\"v\":1,\"chance\":900,\"routes\":\"Unknown\"}", log, 1)!;
        Assert.That(malformed.LoadFailed, Is.True);
        Assert.That(malformed.PregnancyChance, Is.Zero);
        Assert.That(malformed.Routes, Is.EqualTo(ConceptionRoute.None));
    }

    [Test]
    public void ClutchAndFluidPreferences()
    {
        var log = new Mock<ISawmill>().Object;
        var legacy = GenitalProfileJson.Deserialize("{\"v\":1}", log, 1)!;
        Assert.That(legacy.LayEggs, Is.False);
        Assert.That(legacy.EggColor, Is.EqualTo(EggColor.White));
        Assert.That(legacy.WithEggColor(EggColor.Red).MemberwiseEquals(legacy), Is.False);
        Assert.That(legacy.WithEggColor((EggColor) 255).EggColor, Is.EqualTo(EggColor.White));
        Assert.That(legacy.Ejaculate, Is.EqualTo(EjaculateType.Cum));
        Assert.That(legacy is { EggsFrom: 3, EggsTo: 3, EggSize: EggSize.Medium }, Is.True);
        Assert.That(legacy.WithEggCount(9, 2) is { EggsFrom: 9, EggsTo: 9 }, Is.True);
        Assert.That(legacy.WithEggCount(0, 900) is { EggsFrom: 1, EggsTo: GenitalProfile.MostEggs }, Is.True);
        var profile = legacy.WithOviposition(true).WithEggCount(2, 7).WithEggSize(EggSize.Large).WithEggColor(EggColor.Blue).WithEjaculate(EjaculateType.Cum).Clone();
        Assert.That(profile.MemberwiseEquals(legacy), Is.False);
        var saved = GenitalProfileJson.Deserialize(GenitalProfileJson.Serialize(profile), log, 1)!;
        Assert.That(saved.MemberwiseEquals(profile), Is.True);
        Assert.That(saved.EggColor, Is.EqualTo(EggColor.Blue));
        Assert.That(saved.LoadFailed, Is.False);
        var invalid = GenitalProfileJson.Deserialize("{\"v\":1,\"ejaculate\":\"Water\",\"layEggs\":1,\"eggColor\":\"Plaid\"}", log, 1)!;
        Assert.That(invalid.LoadFailed, Is.True);
        Assert.That(invalid.LayEggs, Is.False);
        Assert.That(invalid.EggColor, Is.EqualTo(EggColor.White));
        Assert.That(invalid.Ejaculate, Is.EqualTo(EjaculateType.Cum));
        Assert.That(profile.WithEjaculate((EjaculateType) 255).Ejaculate, Is.EqualTo(EjaculateType.Cum));
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void KnotRoles(bool source, bool recipient)
    {
        var log = new Mock<ISawmill>().Object;
        var old = GenitalProfileJson.Deserialize("{\"v\":1}", log, 1)!;
        Assert.That(old.CanKnot || old.CanBeKnotted, Is.False);
        var profile = old.WithKnotting(source, recipient).Clone().WithWomb(false);
        Assert.That(profile.MemberwiseEquals(old), Is.False);
        var saved = GenitalProfileJson.Deserialize(GenitalProfileJson.Serialize(profile), log, 1)!;
        Assert.That(saved.CanKnot, Is.EqualTo(source));
        Assert.That(saved.CanBeKnotted, Is.EqualTo(recipient));
        var malformed = GenitalProfileJson.Deserialize("{\"v\":1,\"canKnot\":1,\"canBeKnotted\":\"true\"}", log, 1)!;
        Assert.That(malformed.LoadFailed, Is.True);
        Assert.That(malformed.CanKnot || malformed.CanBeKnotted, Is.False);
    }

    [TestCase(0, 1, 1.0f, 1.0f, 1.0f, 1.0f)]
    [TestCase(15, 2, 1.1f, 1.05f, 1.0f, 0.95f)]
    [TestCase(30, 3, 1.2f, 1.1f, 0.97f, 0.9f)]
    [TestCase(45, 4, 1.3f, 1.15f, 0.94f, 0.85f)]
    [TestCase(120, 4, 1.3f, 1.15f, 0.94f, 0.85f)]
    public void StageEffects(int minutes, int stage, float hunger, float thirst, float speed, float recovery)
    {
        var current = ReproductionSystem.StageAt(TimeSpan.FromMinutes(minutes), 15);
        Assert.That(current, Is.EqualTo(stage));
        var state = new PregnancyStageComponent { Stage = current, Effects = true };
        Assert.That(state.Hunger, Is.EqualTo(hunger).Within(0.001f));
        Assert.That(state.Thirst, Is.EqualTo(thirst).Within(0.001f));
        Assert.That(state.Speed, Is.EqualTo(speed).Within(0.001f));
        Assert.That(state.Recovery, Is.EqualTo(recovery).Within(0.001f));
        state.Effects = false;
        Assert.That(state.Hunger * state.Thirst * state.Speed * state.Recovery, Is.EqualTo(1f));
    }
}
