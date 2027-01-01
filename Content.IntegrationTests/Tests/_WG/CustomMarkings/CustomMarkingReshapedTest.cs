#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client.Lobby;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.LegStyle;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>
/// The canvas draws a body's reshaped layers through their shaders, as the game does: a leg marking on digitigrade
/// legs and underwear on a custom body keep the shape and size they have on the character.
/// </summary>
[TestOf(typeof(CustomMarkingCanvas))]
public sealed class CustomMarkingReshapedTest
{
    private const string LegMarking = "GauzeUpperLegLeft";
    private const string Leg = "GauzeUpperLegLeft-gauze_upperleg_l";
    private const string Underwear = "UndergarmentBottomBoxers";

    /// <summary>How many screen pixels an art pixel takes on the test's canvas.</summary>
    private const int Cell = 10;

    [Test]
    public async Task LegMarkingIsReshaped()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var sprites = entMan.System<SpriteSystem>();
            var doll = Doll(client.ResolveDependency<IUserInterfaceManager>(), LegStance.Digitigrade, LegMarking);
            var sprite = entMan.GetComponent<SpriteComponent>(doll);
            Assert.That(sprites.LayerMapTryGet((doll, sprite), $"{Leg}-displacement", out _, false), Is.True, "The game reshapes the marking.");
            Assert.That(sprites.LayerMapTryGet((doll, sprite), HumanoidVisualLayers.Head, out var head, false), Is.True);

            for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
            {
                var drawn = Draw(doll, facing);
                var marking = Find(drawn, sprites, (doll, sprite), Leg, facing);
                Assert.That(marking.Shader, Is.Not.Null, $"Facing {facing}: the marking is drawn in the shape it has on straight legs.");
                Assert.That(marking.Shader, Is.Not.SameAs(Layer(sprites, (doll, sprite), Leg).Shader),
                    "The canvas may show another facing than the doll, so it can't set the doll's own shader.");
                var face = CustomMarkingSystem.FrameOf((SpriteComponent.Layer) sprite[head], facing);
                Assert.That(drawn.Single(draw => draw.Texture == face).Shader, Is.Null, "A layer that isn't reshaped is drawn plainly.");
            }

            entMan.DeleteEntity(doll);

            // On straight legs there is nothing to reshape.
            doll = Doll(client.ResolveDependency<IUserInterfaceManager>(), LegStance.Plantigrade, LegMarking);
            sprite = entMan.GetComponent<SpriteComponent>(doll);
            Assert.That(Find(Draw(doll, 0), sprites, (doll, sprite), Leg, 0).Shader, Is.Null);
            entMan.DeleteEntity(doll);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The marking's shader gets the map and the outlines of its own leg and foot, in the facing shown.</summary>
    [Test]
    public async Task ShaderIsFedTheFacingShown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var sprites = entMan.System<SpriteSystem>();
            var system = entMan.System<CustomMarkingSystem>();
            var doll = Doll(client.ResolveDependency<IUserInterfaceManager>(), LegStance.Digitigrade, LegMarking);
            var body = new Entity<SpriteComponent?>(doll, entMan.GetComponent<SpriteComponent>(doll));
            Assert.That(sprites.LayerMapTryGet(body, Leg, out var index, false), Is.True);

            var feeds = new List<CustomMarkingShaderFeed>();
            for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
            {
                system.GetShaderFeeds(body, facing, feeds);
                var fed = feeds.Where(feed => feed.Layer == index).ToDictionary(feed => feed.Parameter);
                Assert.That(fed.Keys, Is.EquivalentTo(new[] { "displacementMap", "legMask", "footMask" }));
                foreach (var (parameter, key) in new[] { ("displacementMap", "displacement"), ("legMask", "legmask"), ("footMask", "footmask") })
                {
                    var frame = (AtlasTexture) CustomMarkingSystem.FrameOf(Layer(sprites, body, $"{Leg}-{key}"), facing)!;
                    var feed = fed[parameter];
                    var size = (Vector2) feed.Sheet.Size;
                    Assert.Multiple(() =>
                    {
                        Assert.That(feed.Sheet, Is.SameAs(frame.SourceTexture));
                        Assert.That(feed.UV.X * size.X, Is.EqualTo(frame.SubRegion.Left).Within(0.01f), "left");
                        Assert.That((1 - feed.UV.Y) * size.Y, Is.EqualTo(frame.SubRegion.Bottom).Within(0.01f), "bottom");
                        Assert.That(feed.UV.Z * size.X, Is.EqualTo(frame.SubRegion.Right).Within(0.01f), "right");
                        Assert.That((1 - feed.UV.W) * size.Y, Is.EqualTo(frame.SubRegion.Top).Within(0.01f), "top");
                        Assert.That(feed.UVParameter, Is.EqualTo(parameter == "displacementMap" ? "displacementUV" : $"{parameter}UV"));
                    });
                }
            }

            entMan.DeleteEntity(doll);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Underwear refitted to a custom body is drawn refitted, and at the size its layer has.</summary>
    [Test]
    public async Task UnderwearIsRefitted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var bodies = client.System<ClientBodyRigSystem>();
        var sprites = client.System<SpriteSystem>();
        EntityUid doll = default;
        var hash = string.Empty;
        await client.WaitPost(() =>
        {
            doll = Doll(client.ResolveDependency<IUserInterfaceManager>(), LegStance.Plantigrade, Underwear);
            var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(doll);
            humanoid.BodyRig = hash = bodies.RegisterLocal(bodies.Template("Human", humanoid.Sex)!);
            humanoid.BodyRigUnderwear = true;
            bodies.Refresh(doll);
        });
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var body = new Entity<SpriteComponent?>(doll, entMan.GetComponent<SpriteComponent>(doll));
            var state = ((Robust.Shared.Utility.SpriteSpecifier.Rsi) client.ResolveDependency<MarkingManager>().Markings[Underwear].Sprites[0]).RsiState;
            var key = $"{Underwear}-{state}";
            Assert.That(sprites.LayerMapTryGet(body, $"{key}-displacement", out _, false), Is.True, "The game refits the underwear.");

            var before = Find(Draw(doll, 0), sprites, body, key, 0);
            Assert.That(before.Shader, Is.Not.Null, "The underwear is drawn as on the species.");

            // As on a body with a large canvas.
            Assert.That(sprites.LayerMapTryGet(body, key, out var index, false), Is.True);
            sprites.LayerSetScale(body, index, new Vector2(2, 2));
            var after = Find(Draw(doll, 0), sprites, body, key, 0);
            Assert.That(after.Box.Width, Is.EqualTo(before.Box.Width * 2).Within(0.01f), "The layer's scale is left out.");
            Assert.That(after.Box.Center.X, Is.EqualTo(before.Box.Center.X).Within(0.01f));

            entMan.DeleteEntity(doll);
            bodies.ForgetLocal(hash);
        });
        await pair.CleanReturnAsync();
    }

    private static EntityUid Doll(IUserInterfaceManager ui, LegStance stance, string marking)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        profile = profile
            .WithCharacterAppearance(profile.Appearance.WithMarkings(new List<Marking> { new(marking, 1) }))
            .WithLegStance(stance);
        return ui.GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
    }

    private static SpriteComponent.Layer Layer(SpriteSystem sprites, Entity<SpriteComponent?> body, string key)
    {
        Assert.That(sprites.LayerMapTryGet(body, key, out var index, false), Is.True, $"There is a {key} layer.");
        return (SpriteComponent.Layer) body.Comp![index];
    }

    /// <summary>How the canvas drew a layer.</summary>
    private static Drawn Find(List<Drawn> drawn, SpriteSystem sprites, Entity<SpriteComponent?> body, string key, int facing)
    {
        var frame = CustomMarkingSystem.FrameOf(Layer(sprites, body, key), facing);
        return drawn.Single(draw => draw.Texture == frame);
    }

    /// <summary>The textures a canvas draws of a body in a facing.</summary>
    private static List<Drawn> Draw(EntityUid body, int facing)
    {
        var canvas = new CustomMarkingCanvas(Cell, false) { Body = body, Facing = facing };
        var size = new Vector2(CustomMarkingRules.FrameSize * Cell);
        canvas.Measure(size);
        canvas.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
        var handle = new RecordingHandle();
        typeof(CustomMarkingCanvas).GetMethod("Draw", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(DrawingHandleScreen) })!
            .Invoke(canvas, new object[] { handle });
        return handle.Drawn;
    }

    private sealed record Drawn(Texture Texture, UIBox2 Box, ShaderInstance? Shader);

    /// <summary>Notes each texture drawn and the shader in use, as the test client draws nothing.</summary>
    private sealed class RecordingHandle : DrawingHandleScreen
    {
        public readonly List<Drawn> Drawn = new();
        private ShaderInstance? _shader;
        private Matrix3x2 _transform = Matrix3x2.Identity;

        public RecordingHandle() : base(Texture.White)
        {
        }

        public override void DrawTextureRectRegion(Texture texture, UIBox2 rect, UIBox2? subRegion = null, Color? modulate = null)
        {
            Drawn.Add(new Drawn(texture, rect, _shader));
        }

        public override void UseShader(ShaderInstance? shader)
        {
            _shader = shader;
        }

        public override ShaderInstance? GetShader()
        {
            return _shader;
        }

        public override void SetTransform(in Matrix3x2 matrix)
        {
            _transform = matrix;
        }

        public override Matrix3x2 GetTransform()
        {
            return _transform;
        }

        public override void DrawRect(UIBox2 rect, Color color, bool filled = true)
        {
        }

        public override void DrawLine(Vector2 from, Vector2 to, Color color)
        {
        }

        public override void DrawPrimitives(DrawPrimitiveTopology primitiveTopology, Texture texture, ReadOnlySpan<DrawVertexUV2DColor> vertices)
        {
        }

        public override void DrawPrimitives(DrawPrimitiveTopology primitiveTopology, Texture texture, ReadOnlySpan<ushort> indices, ReadOnlySpan<DrawVertexUV2DColor> vertices)
        {
        }

        public override void RenderInRenderTarget(IRenderTarget target, Action a, Color? clearColor)
        {
        }

        public override void DrawEntity(EntityUid entity, Vector2 position, Vector2 scale, Angle? worldRot, Angle eyeRotation = default,
            Direction? overrideDirection = null, SpriteComponent? sprite = null, TransformComponent? xform = null,
            SharedTransformSystem? xformSystem = null, IReadOnlyList<SpriteComponent.PostShaderEntry>? postShaders = null)
        {
        }
    }
}
