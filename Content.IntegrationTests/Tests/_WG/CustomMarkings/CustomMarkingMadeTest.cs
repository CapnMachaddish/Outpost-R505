using System.Collections;
using System.Linq;
using System.Reflection;
using Content.Client._WG.CustomMarkings;
using Content.Client.Clickable;
using Content.Shared._WG.CustomMarkings;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>Sprites made from markings go again: with the draft they are made from, or when there are too many.</summary>
[TestFixture]
[TestOf(typeof(CustomMarkingSystem))]
public sealed class CustomMarkingMadeTest
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    // Art stays cached by hash on a pooled client, so no other fixture may use it.
    private const string Marking = "7d20c4117d20c4117d20c4117d20c4117d20c4117d20c4117d20c4117d20c411";

    private static CustomMarkingArt Art(int number)
    {
        var art = new CustomMarkingArt();
        art.SetPixel(0, 0, 4, 4, new Rgba32((byte) number, (byte) (number / 256), 1, 255));
        return art;
    }

    private static RSI Made(CustomMarkingSystem markings, string hash, int number)
    {
        return (RSI) typeof(CustomMarkingSystem).GetMethod("Derived", Private)!.Invoke(markings, new object[] { hash, Art(number) })!;
    }

    /// <summary>How many sprites of a hash or a draft the click map, which keeps all it knows, holds on to.</summary>
    private static int Known(IClickMapManager clicks, string hash)
    {
        var maps = (IDictionary) clicks.GetType().GetField("_madeStates", Private)!.GetValue(clicks)!;
        return maps.Keys.Cast<RSI>().Count(rsi => rsi.Path.ToString().Contains($"/{hash}"));
    }

    [Test]
    public async Task DraftsAreForgotten()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var markings = client.System<CustomMarkingSystem>();
            var clicks = client.ResolveDependency<IClickMapManager>();
            var key = markings.RegisterDraft(Art(1))!;
            var made = Made(markings, key, 2);
            Assert.That(made, Is.Not.Null);
            Assert.That(Known(clicks, key), Is.EqualTo(2));
            Assert.That(Made(markings, key, 2), Is.SameAs(made));

            markings.ForgetDraft(key);
            Assert.That(Known(clicks, key), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TooManyAreForgotten()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var markings = client.System<CustomMarkingSystem>();
        var clicks = client.ResolveDependency<IClickMapManager>();
        RSI latest = default!;
        await client.WaitPost(() =>
        {
            CustomMarkingResources.For(client.ResolveDependency<IResourceCache>()).Store(Marking, Art(0).ToPng());
            for (var i = 1; i <= CustomMarkingSystem.MaxMade + 100; i++)
            {
                latest = Made(markings, Marking, i);
            }
        });
        await client.WaitRunTicks(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(Known(clicks, Marking), Is.InRange(1, CustomMarkingSystem.MaxMade));
            Assert.That(Made(markings, Marking, CustomMarkingSystem.MaxMade + 100), Is.SameAs(latest), "The latest stay.");
            Assert.That(Made(markings, Marking, 1), Is.Not.Null, "What went is made again.");
        });
        await pair.CleanReturnAsync();
    }
}
