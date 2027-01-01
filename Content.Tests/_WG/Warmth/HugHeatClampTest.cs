using Content.Server._Mono.Temperature.Systems;
using Content.Server.Temperature.Components;
using NUnit.Framework;

namespace Content.Tests._WG.Warmth;

/// <summary>A hug shares warmth but never warms a body enough to show an overheating alert.</summary>
[TestFixture]
[TestOf(typeof(ExchangeHeatOnInteractionSystem))]
public sealed class HugHeatClampTest
{
    [Test]
    public void ClampsBelowTheHeatAlert()
    {
        var body = new TemperatureComponent { HeatDamageThreshold = 325f };
        Assert.Multiple(() =>
        {
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 310f, 300f, 312f), Is.EqualTo(312f), "A safe warming was cut.");
            // The heat alert starts a third of the way from 310 to 325.
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 310f, 310f, 400f), Is.EqualTo(314.5f).Within(0.01f), "A hug overheated the body.");
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 310f, 340f, 360f), Is.EqualTo(340f), "A hot body got hotter.");
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 310f, 400f, 350f), Is.EqualTo(350f), "Cooling was held back.");
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, null, 280f, 400f), Is.EqualTo(302.25f).Within(0.01f), "A body that regulates nothing overheated.");
        });
    }
}
