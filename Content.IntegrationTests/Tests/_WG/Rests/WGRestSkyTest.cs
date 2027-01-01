#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._FarHorizons.StarSystem;
using Content.Client._WG.Rests;
using Content.Client.Parallax;
using Content.Client.Parallax.Data;
using Content.Server._WG.Lattice;
using Content.Server._WG.Rests;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._WG.Rests;
using Robust.Client.Graphics;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Rests;

/// <summary>
/// A Rest knows its pocket from the start, each pocket's star circles the black hole, and the shattered planet's shader
/// takes what the planet overlay gives.
/// </summary>
[TestFixture]
public sealed class WGRestSkyTest
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>A rift is drawn with the sky, under ships and crew, and over the parallax behind it.</summary>
    [Test]
    public async Task RiftsAreDrawnBehindShips()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<WGRiftOverlay>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(overlay.Space, Is.EqualTo(OverlaySpace.WorldSpaceBelowWorld), "A rift is drawn over ships and crew.");
                Assert.That(overlay.ZIndex, Is.GreaterThan(ParallaxSystem.ParallaxZIndex), "The parallax covers the rift.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Rest's pocket is decided when it is placed and differs from its neighbour's.</summary>
    [Test]
    public async Task ARestKnowsItsPocketBeforeAnyoneHasBeen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var protos = server.ResolveDependency<IPrototypeManager>();
            var rests = em.System<WGRestSystem>();
            em.System<WGLatticeSystem>().Setup(map.MapUid);
            foreach (var (uid, _, _) in rests.RestsOn(map.MapUid))
            {
                em.DeleteEntity(uid);
            }

            var first = rests.PlaceAt(map.MapUid, new Vector2(95000f, 0f));
            var second = rests.PlaceAt(map.MapUid, new Vector2(0f, 95000f));
            var firstKind = em.GetComponent<WGRestComponent>(first).Kind;
            var secondKind = em.GetComponent<WGRestComponent>(second).Kind;
            Assert.That(firstKind, Is.Not.Null, "A Rest should know its pocket from the start.");
            Assert.That(secondKind, Is.Not.Null);
            Assert.That(secondKind, Is.Not.EqualTo(firstKind), "Two Rests of one map should open on different pockets.");

            // The pocket that opens is the one that was rolled.
            Assert.That(rests.EnsurePocket(first).Comp.Kind, Is.EqualTo(firstKind));

            // A pocket opened by name becomes the Rest's kind.
            var other = protos.EnumeratePrototypes<WGPocketPrototype>().First(k => k.ID != secondKind!.Value.Id);
            Assert.That(rests.EnsurePocket(second, other.ID).Comp.Kind?.Id, Is.EqualTo(other.ID));
            Assert.That(em.GetComponent<WGRestComponent>(second).Kind?.Id, Is.EqualTo(other.ID));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Every pocket's star has an orbit of its own, clear of the black hole's disc, and some star is in view from
    /// anywhere in the sector.
    /// </summary>
    [Test]
    public async Task PocketStarsCircleTheBlackHoleInSight()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var protos = pair.Server.ResolveDependency<IPrototypeManager>();
            var radii = new HashSet<float>();
            var orbits = new List<WGSectorStarOrbit>();
            foreach (var pocket in protos.EnumeratePrototypes<WGPocketPrototype>())
            {
                Assert.That(pocket.Orbit, Is.Not.Null, $"{pocket.ID} has no orbit, so its star is never seen.");
                var orbit = pocket.Orbit!;
                Assert.That(radii.Add(orbit.Radius), Is.True, $"{pocket.ID} shares its orbit with another star.");

                var start = WGSectorStars.PositionAt(orbit, Vector2.Zero, 0);
                Assert.That(start.Length(), Is.EqualTo(orbit.Radius * 1000f).Within(1f));
                var quarter = WGSectorStars.PositionAt(orbit, Vector2.Zero, orbit.Period * 60.0 / 4.0);
                Assert.That(Vector2.Dot(Vector2.Normalize(start), Vector2.Normalize(quarter)), Is.LessThan(0.01f),
                    $"{pocket.ID}'s star should be a quarter of the way round after a quarter of its period.");

                // From the middle it stands clear of the black hole's disc, but not far out of a zoomed-out view.
                var fromMiddle = WGSectorStars.SeenAt(Vector2.Zero, start).Length();
                Assert.That(fromMiddle, Is.InRange(24f, 60f), $"{pocket.ID}'s star is drawn {fromMiddle:0} m from the black hole.");
                orbits.Add(orbit);
            }

            // From anywhere in the sector, some star is near enough to the eye to be seen.
            for (var bearing = 0; bearing < 360; bearing += 30)
            {
                var eye = new Angle(bearing * System.Math.PI / 180).ToVec() * 140000f;
                var nearest = orbits.Min(o => (WGSectorStars.SeenAt(eye, WGSectorStars.PositionAt(o, Vector2.Zero, 0)) - eye).Length());
                Assert.That(nearest, Is.LessThan(30f), $"From {eye} the nearest star is drawn {nearest:0} m off.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Every pocket's star is drawn by a shader that takes what the sector star overlay sets.</summary>
    [Test]
    public async Task PocketStarsCanBeDrawnInTheSky()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var protos = pair.Client.ResolveDependency<IPrototypeManager>();
            foreach (var pocket in protos.EnumeratePrototypes<WGPocketPrototype>())
            {
                var star = protos.Index(protos.Index(pocket.System).Star);
                AssertUniforms(protos.Index<ShaderPrototype>(star.Shader),
                    ("starWorldPos", "Vec2"), ("starRadius", "Float"), ("starColor", "Vec3"), ("starLuminosity", "Float"),
                    ("rotationAngle", "Float"), ("viewportMin", "Vec2"), ("viewportSize", "Vec2"),
                    ("parallaxCenter", "Vec2"), ("parallaxFactor", "Float"), ("solarRadiusFactor", "Float"),
                    ("hasRings", "Bool"));
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A rift is drawn by the black hole's shader, which takes what the rift overlay sets, and has no sprite.</summary>
    [Test]
    public async Task ARiftIsDrawnByTheBlackHolesShader()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var protos = pair.Client.ResolveDependency<IPrototypeManager>();
            var factory = pair.Client.ResolveDependency<IComponentFactory>();
            AssertUniforms(protos.Index<ShaderPrototype>("WGRift"),
                ("starWorldPos", "Vec2"), ("starRadius", "Float"), ("starColor", "Vec3"), ("starLuminosity", "Float"),
                ("rotationAngle", "Float"), ("viewportMin", "Vec2"), ("viewportSize", "Vec2"),
                ("parallaxCenter", "Vec2"), ("parallaxFactor", "Float"), ("solarRadiusFactor", "Float"),
                ("effectRadius", "Float"), ("hasBackground", "Bool"), ("hasRings", "Bool"), ("unmooring", "Float"),
                ("swell", "Float"), ("riftLight", "Vec3"));

            var rift = protos.Index<EntityPrototype>("WGRift");
            Assert.That(rift.TryComp<WGRiftVisualsComponent>(out _, factory), Is.True, "The client finds rifts by this.");
            Assert.That(rift.Components.ContainsKey("Sprite"), Is.False, "A rift's sprite would be drawn under the overlay's.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Every pocket has a backdrop no other pocket has: a nebula, a star field and great stars, all its own.</summary>
    [Test]
    public async Task EveryPocketHasASkyOfItsOwn()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var protos = pair.Client.ResolveDependency<IPrototypeManager>();
            var resources = pair.Client.ResolveDependency<IResourceManager>();
            var skies = new HashSet<string>();
            var nebulae = new HashSet<string>();
            foreach (var pocket in protos.EnumeratePrototypes<WGPocketPrototype>())
            {
                Assert.That(skies.Add(pocket.Parallax), Is.True, $"{pocket.ID} shares its sky, {pocket.Parallax}, with another pocket.");
                Assert.That(protos.TryIndex<ParallaxPrototype>(pocket.Parallax, out var sky), Is.True, $"{pocket.ID} names no backdrop.");
                var own = sky!.Layers.Select(l => l.Texture).OfType<ImageParallaxTextureSource>()
                    .Select(t => t.Path).Where(path => path.ToString().StartsWith("/Textures/_WG/")).ToList();
                Assert.That(own, Has.Count.EqualTo(3), $"{pocket.Parallax} should have a nebula, a star field and great stars of its own.");
                foreach (var image in own)
                {
                    Assert.That(resources.ContentFileExists(image), Is.True, $"{pocket.Parallax} names missing {image}.");
                    Assert.That(nebulae.Add(image.ToString()), Is.True, $"{pocket.Parallax} borrows {image} from another pocket.");
                }

                // Only the even star field may tile: a nebula or a great star seen twice gives the tiling away.
                var tiled = sky.Layers.Where(l => l.Tiled && l.Texture is ImageParallaxTextureSource image
                    && image.Path.ToString().StartsWith("/Textures/_WG/")).ToList();
                Assert.That(tiled, Has.Count.EqualTo(1), $"{pocket.Parallax} should tile its star field and nothing else of its own.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Fracta's shader parses and takes the planet overlay's inputs, the rocky planet's terrain and its own three.</summary>
    [Test]
    public async Task TheShatteredPlanetShaderTakesAWorldsInputs()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Client.WaitAssertion(() =>
        {
            var protos = pair.Client.ResolveDependency<IPrototypeManager>();
            var type = protos.Index<PlanetTypePrototype>("WGPlanetFracta");
            Assert.That(type.Shader, Is.EqualTo("WGShatteredPlanet"));
            var shader = protos.Index<ShaderPrototype>(type.Shader);
            AssertUniforms(shader,
                ("planetPos", "Vec2"), ("planetRadius", "Float"), ("rotationAngle", "Float"),
                ("color1", "Vec3"), ("color2", "Vec3"), ("color3", "Vec3"), ("color4", "Vec3"),
                ("starPos", "Vec2"), ("starColor", "Vec3"), ("starLuminosity", "Float"),
                ("viewportMin", "Vec2"), ("viewportSize", "Vec2"), ("parallaxCenter", "Vec2"),
                ("parallaxFactor", "Float"), ("planetaryRadiusFactor", "Float"),
                ("liquidLevel", "Float"), ("riverThreshold", "Float"), ("liquidColor", "Vec3"),
                ("hasRings", "Bool"), ("ringsRadiusOuter", "Float"),
                ("terrainScale", "Float"), ("macroFrequency", "Float"), ("ridgeAmplitude", "Float"),
                ("shatterSpread", "Float"), ("coreSize", "Float"), ("coreGlow", "Float"));

            // Every float a planet type sets has somewhere to go.
            var uniforms = Uniforms(shader);
            foreach (var key in type.CustomData.Floats.Keys)
            {
                Assert.That(uniforms.Contains(key), Is.True, $"WGPlanetFracta sets {key}, which the shader does not take.");
            }

            var star = new Star(protos.Index<StarTypePrototype>("TypeKStar"), protos);
            var overlay = new PlanetOverlay(pair.Client.EntMan, protos);
            using var instance = overlay.SetupPlanetShader(new Planet(type, protos, new Vector2(7000f, 0f)), star);
            Assert.That(instance, Is.Not.Null);
            overlay.Dispose();
        });
        await pair.CleanReturnAsync();
    }

    private static IDictionary Uniforms(ShaderPrototype prototype)
    {
        var parsed = typeof(ShaderPrototype).GetProperty("_parsed", PrivateInstance)!.GetValue(prototype);
        Assert.That(parsed, Is.Not.Null, $"{prototype.ID} did not load its shader source.");
        return (IDictionary) parsed!.GetType().GetProperty("Uniforms")!.GetValue(parsed)!;
    }

    /// <summary>Checks parsed declarations, since a headless shader instance does not validate what is set on it.</summary>
    private static void AssertUniforms(ShaderPrototype prototype, params (string Name, string Type)[] expected)
    {
        var uniforms = Uniforms(prototype);
        foreach (var (name, type) in expected)
        {
            Assert.That(uniforms.Contains(name), Is.True, $"{prototype.ID} is missing uniform {name}.");
            var uniform = uniforms[name]!;
            var fullType = uniform.GetType().GetProperty("Type")!.GetValue(uniform)!;
            var actual = fullType.GetType().GetProperty("Type")!.GetValue(fullType)!.ToString();
            Assert.That(actual, Is.EqualTo(type), $"{prototype.ID}.{name} has the wrong parameter type.");
        }
    }
}
