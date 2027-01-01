using System.Text.Json;
using Content.Server.Database;
using Content.Shared._WG.LogInvestigator;
using NUnit.Framework;

namespace Content.Tests._WG.LogInvestigator;

/// <summary>Reading the entities out of a log's JSON, including values that only look like entities.</summary>
[TestFixture]
[TestOf(typeof(ServerDbBase))]
public sealed class LogRefsTest
{
    [Test]
    public void ReadsEntityWithPosition()
    {
        using var json = JsonDocument.Parse(
            """{"user":{"id":12,"name":"Amelia","prototype":"MobHuman"},"wgPos":{"user":{"map":3,"grid":40,"x":1.5,"y":-2}}}""");

        var refs = ServerDbBase.LogRefs(json);

        Assert.That(refs, Has.Length.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(refs[0].Id, Is.EqualTo(12));
            Assert.That(refs[0].Name, Is.EqualTo("Amelia"));
            Assert.That(refs[0].Map, Is.EqualTo(3));
            Assert.That(refs[0].Grid, Is.EqualTo(40));
            Assert.That(refs[0].X, Is.EqualTo(1.5f));
            Assert.That(refs[0].Y, Is.EqualTo(-2f));
        });
    }

    [Test]
    public void SkipsPrototypeIdThatLooksLikeAnEntity()
    {
        // A logged ProtoId serialises as {"id":"SomeProto"}.
        using var json = JsonDocument.Parse(
            """{"proto":{"id":"WeaponRifleAk"},"ratio":{"id":1.5},"none":{"id":null},"user":{"id":7}}""");

        LogRef[] refs = null!;
        Assert.DoesNotThrow(() => refs = ServerDbBase.LogRefs(json));
        Assert.That(refs, Has.Length.EqualTo(1));
        Assert.That(refs[0].Id, Is.EqualTo(7));
    }

    [Test]
    public void IgnoresMalformedPosition()
    {
        using var json = JsonDocument.Parse(
            """{"user":{"id":7},"wgPos":{"user":{"map":"nullspace","grid":null,"x":"1","y":2}}}""");

        LogRef[] refs = null!;
        Assert.DoesNotThrow(() => refs = ServerDbBase.LogRefs(json));
        Assert.Multiple(() =>
        {
            Assert.That(refs[0].Map, Is.Null);
            Assert.That(refs[0].Grid, Is.Null);
            Assert.That(refs[0].X, Is.Null);
            Assert.That(refs[0].Y, Is.EqualTo(2f));
        });
    }
}
