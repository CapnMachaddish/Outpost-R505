using System.Collections.Generic;
using Content.Client._WG.CustomMarkings;
using Content.Client.Humanoid;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp.PixelFormats;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>
/// Markings on a custom body: the body's parts own the art, so a lost part takes the art on it along; the layers sit
/// around the body's composites by placement; and 64 art is only drawn on a 64 body.
/// </summary>
[TestFixture]
[TestOf(typeof(CustomMarkingSystem))]
public sealed class CustomMarkingBodyRigTest
{
    private const int Small = CustomMarkingRules.FrameSize;
    private const int Large = CustomMarkingRules.LargeFrameSize;

    /// <summary>Where the human frame sits in the 64 body.</summary>
    private const int FrameX = 16;

    private const int FrameY = 24;

    /// <summary>The template's left arm, which its left hand hangs from.</summary>
    private const int LeftArm = 3;

    private const int Torso = 0;

    // Art stays cached by hash on a pooled client, so no other fixture may use these.
    private const string SmallHash = "32b0d932b0d932b0d932b0d932b0d932b0d932b0d932b0d932b0d932b0d932b0";
    private const string LargeHash = "64b0d964b0d964b0d964b0d964b0d964b0d964b0d964b0d964b0d964b0d964b0";
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    [Test]
    public async Task LostPartTakesItsArtTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await SetReach(pair, true);

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var sprites = entMan.System<SpriteSystem>();
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            var bodyRig = entMan.System<ClientBodyRigSystem>();
            var resources = CustomMarkingResources.For(client.ResolveDependency<IResourceCache>());

            var human = bodyRig.Template("Human", Sex.Male);
            Assert.That(human, Is.Not.Null, "The client couldn't read the human art.");
            var rig = Enlarge(human!);
            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            var rigHash = ServerBodyRigSystem.Hash(rig);
            bodyRig.Remember(rigHash, rig);

            resources.Store(SmallHash, Covering(Small).ToPng());
            resources.Store(LargeHash, Covering(Large).ToPng());

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var species = client.ResolveDependency<IPrototypeManager>().Index<SpeciesPrototype>(profile.Species);
            var doll = entMan.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);
            var sprite = new Entity<SpriteComponent>(doll, entMan.GetComponent<SpriteComponent>(doll));
            var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(doll);

            Wear(new CustomMarking(SmallHash, CustomMarkingPlacement.Skin));
            Assert.That(bodyRig.IsWorn(doll), Is.True, "The client doesn't draw the custom body.");

            // A pixel only the torso covers, and one only the left arm does, in the frame the 32 art is drawn in.
            var torso = OnlyOn(rig, Torso);
            var arm = OnlyOn(rig, LeftArm);
            var whole = Read(Shown());
            Assert.Multiple(() =>
            {
                Assert.That(whole.Size, Is.EqualTo(Small));
                Assert.That(whole.GetPixel(0, CustomMarkingArt.South, torso.X - FrameX, torso.Y - FrameY), Is.EqualTo(Red));
                Assert.That(whole.GetPixel(0, CustomMarkingArt.South, arm.X - FrameX, arm.Y - FrameY), Is.EqualTo(Red));
                Assert.That(whole.GetPixel(0, CustomMarkingArt.South, 0, 0).A, Is.Zero, "the body's outline holds the art");
                Assert.That(Shown().Offset, Is.EqualTo(System.Numerics.Vector2.Zero), "32 art is drawn in the frame");
            });

            // Over the body composite, under the jumpsuit.
            Assert.That(sprites.LayerMapTryGet((doll, sprite.Comp), ClientBodyRigSystem.BodyKey, out var bodyLayer, false), Is.True);
            Assert.That(Index(), Is.GreaterThan(bodyLayer));
            Assert.That(sprites.LayerMapTryGet((doll, sprite.Comp), "jumpsuit", out var jumpsuit, false), Is.True);
            Assert.That(Index(), Is.LessThan(jumpsuit));

            // The arm is lost: the art on it goes, and the art on the torso stays.
            humanoid.BodyRigPresent &= ~(1UL << LeftArm);
            NextFrame();
            bodyRig.Refresh(doll);
            var cut = Read(Shown());
            Assert.Multiple(() =>
            {
                Assert.That(cut.GetPixel(0, CustomMarkingArt.South, arm.X - FrameX, arm.Y - FrameY).A, Is.Zero,
                    "a marking pixel on a lost part is hidden");
                Assert.That(cut.GetPixel(0, CustomMarkingArt.South, torso.X - FrameX, torso.Y - FrameY), Is.EqualTo(Red));
            });

            // Behind goes under the behind composite.
            humanoid.BodyRigPresent = ulong.MaxValue;
            Wear(new CustomMarking(SmallHash, CustomMarkingPlacement.Behind));
            Assert.That(sprites.LayerMapTryGet((doll, sprite.Comp), ClientBodyRigSystem.BehindKey, out var behind, false), Is.True);
            Assert.That(Index(), Is.LessThan(behind));

            // 64 art lies on the body's canvas, offset as the composites are, and loses a lost part's pixels too.
            Wear(new CustomMarking(LargeHash, CustomMarkingPlacement.Front));
            var large = Read(Shown());
            Assert.That(sprites.LayerMapTryGet((doll, sprite.Comp), ClientBodyRigSystem.FrontKey, out var front, false), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(large.Size, Is.EqualTo(Large));
                Assert.That(large.GetPixel(0, CustomMarkingArt.South, arm.X, arm.Y), Is.EqualTo(Red));
                Assert.That(Index(), Is.GreaterThan(front));
                Assert.That(Shown().Offset, Is.EqualTo(ClientBodyRigSystem.BodyOffset(rig)));
            });

            humanoid.BodyRigPresent &= ~(1UL << LeftArm);
            NextFrame();
            bodyRig.Refresh(doll);
            Assert.That(Read(Shown()).GetPixel(0, CustomMarkingArt.South, arm.X, arm.Y).A, Is.Zero);

            entMan.DeleteEntity(doll);
            return;

            // One body is baked a frame.
            void NextFrame()
            {
                bodyRig.FrameUpdate(0f);
            }

            void Wear(CustomMarking marking)
            {
                humanoids.LoadProfile(doll, profile.WithCustomMarkings(new List<CustomMarking> { marking }));
                humanoid.BodyRig = rigHash;
                humanoid.BodyRigPresent = ulong.MaxValue;
                NextFrame();
                bodyRig.Refresh(doll);
            }

            int Index()
            {
                Assert.That(sprites.LayerMapTryGet((doll, sprite.Comp), CustomMarkingSystem.LayerKey(0), out var index, false), Is.True);
                return index;
            }

            SpriteComponent.Layer Shown()
            {
                return (SpriteComponent.Layer) sprite.Comp[Index()];
            }

            CustomMarkingArt Read(SpriteComponent.Layer layer)
            {
                Assert.That(layer.ActualRsi, Is.Not.Null);
                Assert.That(resources.TryGetPng(layer.ActualRsi!.Path.FilenameWithoutExtension, out var png), Is.True);
                var read = CustomMarkingPng.Read(png, CustomMarkingPng.CanvasOf(png));
                Assert.That(read, Is.Not.Null);
                return read!;
            }
        });

        await SetReach(pair, false);
        await pair.CleanReturnAsync();
    }

    /// <summary>64 art is left off a character without a 64 custom body: a species body, or a 32 custom body.</summary>
    [Test]
    public async Task LargeArtNeedsLargeBodyTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var sprites = entMan.System<SpriteSystem>();
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            var system = entMan.System<CustomMarkingSystem>();
            var bodyRig = entMan.System<ClientBodyRigSystem>();
            var resources = CustomMarkingResources.For(client.ResolveDependency<IResourceCache>());

            var human = bodyRig.Template("Human", Sex.Male)!;
            var smallHash = ServerBodyRigSystem.Hash(human);
            bodyRig.Remember(smallHash, human);
            resources.Store(LargeHash, Covering(Large).ToPng());
            resources.Store(SmallHash, Covering(Small).ToPng());

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var species = client.ResolveDependency<IPrototypeManager>().Index<SpeciesPrototype>(profile.Species);
            var doll = entMan.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);
            var sprite = entMan.GetComponent<SpriteComponent>(doll);
            var worn = new List<CustomMarking>
            {
                new(LargeHash, CustomMarkingPlacement.Skin),
                new(SmallHash, CustomMarkingPlacement.Skin),
            };

            humanoids.LoadProfile(doll, profile.WithCustomMarkings(worn));
            Assert.That(system.TryGetArt(LargeHash, out _), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(system.CanWear(doll, Large), Is.False);
                Assert.That(sprites.LayerMapTryGet((doll, sprite), CustomMarkingSystem.LayerKey(0), out _, false), Is.False,
                    "64 art isn't drawn on a species body");
                Assert.That(sprites.LayerMapTryGet((doll, sprite), CustomMarkingSystem.LayerKey(1), out _, false), Is.True,
                    "32 art beside it is");
            });

            var humanoid = entMan.GetComponent<HumanoidAppearanceComponent>(doll);
            humanoid.BodyRig = smallHash;
            bodyRig.Refresh(doll);
            Assert.That(bodyRig.IsWorn(doll), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(system.CanWear(doll, Large), Is.False);
                Assert.That(sprites.LayerMapTryGet((doll, sprite), CustomMarkingSystem.LayerKey(0), out _, false), Is.False,
                    "64 art isn't drawn on a 32 custom body");
                Assert.That(sprites.LayerMapTryGet((doll, sprite), CustomMarkingSystem.LayerKey(1), out _, false), Is.True);
            });

            entMan.DeleteEntity(doll);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The 32 human template moved into a 64 canvas, its frame at <see cref="FrameX"/>, <see cref="FrameY"/>.</summary>
    private static BodyRigData Enlarge(BodyRigData small)
    {
        var rig = small.Clone();
        rig.Canvas = Large;
        rig.FrameX = FrameX;
        rig.FrameY = FrameY;
        foreach (var part in rig.Parts)
        {
            var pixels = new byte[BodyRigRules.SheetBytes(Large)];
            for (var facing = 0; facing < BodyRigRules.Facings; facing++)
            {
                for (var y = 0; y < Small; y++)
                {
                    for (var x = 0; x < Small; x++)
                    {
                        var from = BodyRigRules.PixelIndex(Small, facing, x, y);
                        var to = BodyRigRules.PixelIndex(Large, facing, x + FrameX, y + FrameY);
                        part.Pixels.AsSpan(from, 4).CopyTo(pixels.AsSpan(to, 4));
                    }
                }
            }

            part.Pixels = pixels;
        }

        return rig;
    }

    /// <summary>Art that covers every pixel of every facing, so whatever is cut out shows.</summary>
    internal static CustomMarkingArt Covering(int size = Small)
    {
        var art = new CustomMarkingArt(size);
        for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
        {
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    art.SetPixel(0, facing, x, y, Red);
                }
            }
        }

        return art;
    }

    /// <summary>A pixel of the south facing, on the body's canvas, that one part covers and no other does.</summary>
    private static Vector2i OnlyOn(BodyRigData rig, int part)
    {
        for (var y = 0; y < rig.Canvas; y++)
        {
            for (var x = 0; x < rig.Canvas; x++)
            {
                if (!BodyRigRules.Opaque(rig.Parts[part], rig.Canvas, CustomMarkingArt.South, x, y))
                    continue;

                var alone = true;
                for (var other = 0; other < rig.Parts.Count && alone; other++)
                {
                    alone = other == part || !BodyRigRules.Opaque(rig.Parts[other], rig.Canvas, CustomMarkingArt.South, x, y);
                }

                if (alone)
                    return new Vector2i(x, y);
            }
        }

        Assert.Fail($"Part {part} has no pixel of its own.");
        return default;
    }

    /// <summary>Turns the server's limit on how far art may reach past the body on or off, and waits for the client.</summary>
    private static async Task SetReach(Pair.TestPair pair, bool reach)
    {
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(CustomMarkingCVars.BodyReach, reach));
        await pair.RunTicksSync(5);
    }
}
