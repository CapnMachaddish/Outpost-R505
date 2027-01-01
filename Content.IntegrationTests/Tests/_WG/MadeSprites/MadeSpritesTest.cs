#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.MadeSprites;
using Content.Client._WG.RaceProtogen;
using Content.Client.Clickable;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.MadeSprites;

/// <summary>Sprites made from a picture in memory are drawn, played and clicked like any other.</summary>
[TestFixture]
[TestOf(typeof(WGMadeSprites))]
public sealed class MadeSpritesTest
{
    private const int Size = 64;

    /// <summary>A sheet of frames side by side, facing by facing, with an 8 by 8 block in the top left of each frame.</summary>
    private static Image<Rgba32> Sheet(int frames)
    {
        var sheet = new Image<Rgba32>(Size * frames, Size * 4);
        for (var y = 0; y < sheet.Height; y++)
        for (var x = 0; x < sheet.Width; x++)
        {
            if (x % Size is >= 4 and < 12 && y % Size is >= 4 and < 12)
                sheet[x, y] = new Rgba32(255, 0, 0);
        }

        return sheet;
    }

    private static RSI Make(WGMadeSprites maker, string state, int frames, IReadOnlyList<float>? delays = null)
    {
        using var sheet = Sheet(frames);
        var corners = WGMadeSprites.InRows(new Vector2i(sheet.Width, sheet.Height), new Vector2i(Size, Size), frames);
        return maker.Make(new ResPath("/WGTest/made.rsi"), new Vector2i(Size, Size), sheet, new[] { new WGMadeState(state, corners, delays) });
    }

    [Test]
    public async Task ShowsItsPictures()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var maker = client.ResolveDependency<WGMadeSprites>();
            var clicks = client.ResolveDependency<IClickMapManager>();
            var rsi = Make(maker, "art", 3, new[] { 0.5f, 0.25f, 2f });
            var other = Make(maker, "art", 3);
            Assert.That(rsi.TryGetState("art", out var state), Is.True);
            Assert.That(other.TryGetState("art", out var another), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(rsi.Size, Is.EqualTo(new Vector2i(Size, Size)));
                Assert.That(another, Is.Not.SameAs(state), "Two sprites share a state.");
                Assert.That(state!.RsiDirections, Is.EqualTo(RsiDirectionType.Dir4));
                Assert.That(state.GetDelays(), Is.EqualTo(new[] { 0.5f, 0.25f, 2f }));
                Assert.That(state.TotalDelay, Is.EqualTo(2.75f));
                for (var facing = 0; facing < 4; facing++)
                {
                    for (var frame = 0; frame < 3; frame++)
                    {
                        Assert.That(state.Icons[facing][frame].SubRegion, Is.EqualTo(UIBox2.FromDimensions(frame * Size, facing * Size, Size, Size)));
                        Assert.That(clicks.IsOpaque(rsi, "art", (RsiDirection) facing, frame, new Vector2i(4, 4)), Is.True);
                        Assert.That(clicks.IsOpaque(rsi, "art", (RsiDirection) facing, frame, new Vector2i(12, 12)), Is.False);
                        Assert.That(clicks.HasOpaquePixels(rsi, "art", (RsiDirection) facing, frame), Is.True);
                    }
                }
            });

            // Forgetting one leaves the other alone.
            maker.Forget(rsi);
            Assert.That(clicks.IsOpaque(rsi, "art", RsiDirection.South, 0, new Vector2i(4, 4)), Is.False);
            Assert.That(clicks.IsOpaque(other, "art", RsiDirection.South, 0, new Vector2i(4, 4)), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A click lands where the picture is. A made state keeps the size of the blank it came from, so what goes by that
    /// would look half a frame off.
    /// </summary>
    [Test]
    public async Task IsClickedWhereItIs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var ents = client.EntMan;
            var uid = ents.Spawn(null, new MapCoordinates(new Vector2(3, 3), map.MapId));
            var sprite = ents.AddComponent<SpriteComponent>(uid);
            ents.AddComponent<ClickableComponent>(uid);
            client.System<SpriteSystem>().AddRsiLayer((uid, sprite), "art", Make(client.ResolveDependency<WGMadeSprites>(), "art", 1));
            var eye = new FixedEye { Position = new MapCoordinates(new Vector2(3, 3), map.MapId) };

            // The block is 24 pixels to the left of the middle and 24 above it, at 32 pixels a metre.
            bool Hits(float x, float y) => client.System<ClickableSystem>().CheckClick((uid, null, sprite, null), new Vector2(3 + x, 3 + y), eye, out _, out _, out _);
            Assert.Multiple(() =>
            {
                Assert.That(Hits(-0.75f, 0.75f), Is.True, "On the picture.");
                Assert.That(Hits(0, 0), Is.False, "In the middle, where there is nothing.");
                Assert.That(Hits(0.25f, -0.25f), Is.False);
                Assert.That(Hits(0.75f, -0.75f), Is.False);
            });
            ents.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>There is a blank state for every name and length a sprite is made with, and a longer one is shown shorter.</summary>
    [Test]
    public async Task EveryStateHasABlank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var maker = client.ResolveDependency<WGMadeSprites>();
            var slots = BodyRigRules.WarpedSlots;
            var still = new List<string> { BodyRigVariant.BehindState, BodyRigVariant.BodyState, BodyRigVariant.FrontState, BodyRigVariant.FireState, BodyRigVariant.WoundState };
            still.AddRange(slots);
            still.AddRange(Enumerable.Range(0, slots.Length).Select(BodyRigVariant.ShortState));
            foreach (var depth in Enum.GetValues<BodyRigDepth>())
            {
                // A run for each part and one between each two, and every step of a loop with the one at rest.
                still.Add(BodyRigVariant.SliceState(new BodyRigSlice { Depth = depth, Index = 0 }, 0));
                still.Add(BodyRigVariant.SliceState(new BodyRigSlice { Depth = depth, Index = BodyRigRules.MaxPartsCap * 2 }, BodyRigRules.MaxLoopFrames));
            }

            var animated = new List<string> { CustomMarkingResources.State, WGVisorSprites.State, "organ", "drape", "whole", "slant" };
            animated.AddRange(slots);
            foreach (var name in still.Concat(animated))
            {
                Assert.That(Make(maker, name, 1).TryGetState(name, out _), Is.True, name);
            }

            foreach (var name in animated)
            {
                foreach (var frames in new[] { 2, 17, WGMadeSprites.MaxFrames })
                {
                    Assert.That(Make(maker, name, frames).TryGetState(name, out var state), Is.True, $"{name} with {frames} frames");
                    Assert.That(state!.DelayCount, Is.EqualTo(frames));
                }
            }

            Assert.That(Make(maker, "art", 50, Enumerable.Repeat(0.1f, 50).ToArray()).TryGetState("art", out var thinned), Is.True);
            Assert.That(thinned!.DelayCount, Is.EqualTo(WGMadeSprites.MaxFrames));
            Assert.That(thinned.TotalDelay, Is.EqualTo(5f).Within(0.01f), "It plays as long as before.");
            Assert.That(thinned.Icons[0][0].SubRegion.Left, Is.EqualTo(0));
            Assert.That(thinned.Icons[0][^1].SubRegion.Left, Is.GreaterThan(47 * Size));
        });
        await pair.CleanReturnAsync();
    }
}