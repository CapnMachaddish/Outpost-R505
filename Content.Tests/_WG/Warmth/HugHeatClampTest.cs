using Content.Server._Mono.Temperature.Systems;
using Content.Server.Temperature.Components;
using NUnit.Framework;

namespace Content.Tests._WG.Warmth;

/// <summary>A hug shares warmth but never takes a body past its own heat-damage threshold.</summary>
[TestFixture]
[TestOf(typeof(ExchangeHeatOnInteractionSystem))]
public sealed class HugHeatClampTest
{
    [Test]
    public void ClampsAtThreshold()
    {
        var body = new TemperatureComponent { HeatDamageThreshold = 325f };
        Assert.Multiple(() =>
        {
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 310f, 315f), Is.EqualTo(315f), "A safe warming was cut.");
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 310f, 400f), Is.EqualTo(325f), "A hug burned the body.");
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 340f, 360f), Is.EqualTo(340f), "A hot body got hotter.");
            Assert.That(ExchangeHeatOnInteractionSystem.WGClamp(body, 400f, 350f), Is.EqualTo(350f), "Cooling was held back.");
        });
    }
}
