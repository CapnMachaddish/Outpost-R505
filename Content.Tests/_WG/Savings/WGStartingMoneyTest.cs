using Content.Server._WG.Savings;
using Content.Shared.Preferences;
using NUnit.Framework;

namespace Content.Tests._WG.Savings;

/// <summary>Checks what a new character can move to savings, and when its mark comes off.</summary>
[TestFixture]
[TestOf(typeof(WGStartingMoney))]
public sealed class WGStartingMoneyTest
{
    private static HumanoidCharacterProfile With(params string[] flags)
    {
        return new HumanoidCharacterProfile().WithPersistentData(flags, [], []);
    }

    [TestCase(75_000, 0, TestName = "StartingMoneyStays")]
    [TestCase(20_000, 0, TestName = "WhatIsLeftOfItStays")]
    [TestCase(100_000, 25_000, TestName = "MoneyAboveItMoves")]
    public void ANewCharacter(int balance, int expected)
    {
        Assert.That(WGStartingMoney.Movable(With(WGStartingMoney.Mark()), balance), Is.EqualTo(expected));
    }

    [Test]
    public void ACharacterWithoutAMarkMovesEverything()
    {
        Assert.That(WGStartingMoney.Movable(With("Other"), 75_000), Is.EqualTo(75_000));
    }

    [Test]
    public void PlayTakesTheMarkOff()
    {
        var profile = With("Other", WGStartingMoney.Mark());

        profile = WGStartingMoney.Play(profile, WGStartingMoney.Minutes - 5);
        Assert.Multiple(() =>
        {
            Assert.That(WGStartingMoney.Left(profile), Is.EqualTo(5));
            Assert.That(WGStartingMoney.IsMarked(profile), Is.True);
            Assert.That(profile.Flags, Has.Count.EqualTo(2));
        });

        profile = WGStartingMoney.Play(profile, 5);
        Assert.Multiple(() =>
        {
            Assert.That(WGStartingMoney.Left(profile), Is.Zero);
            Assert.That(profile.Flags, Is.EqualTo(new[] { "Other" }));
        });
    }

    [Test]
    public void AMarkThatCantBeReadCountsFromTheStart()
    {
        Assert.That(WGStartingMoney.Left(With("WGStartingMoney:soon")), Is.EqualTo(WGStartingMoney.Minutes));
    }
}
