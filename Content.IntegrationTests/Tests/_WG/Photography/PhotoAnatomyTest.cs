#nullable enable
using System.Collections.Generic;
using Content.Client._WG.Genitals;
using Content.Client._WG.Photography;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Photography;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Photography;

/// <summary>A photo shows a body as a viewer with Adult content off sees it, whatever the photographer's setting is.</summary>
[TestFixture]
[TestOf(typeof(PhotoCaptureSystem))]
public sealed class PhotoAnatomyTest
{
    private const string Boxers = "UndergarmentBottomBoxers";
    private const string BoxersLayer = "UndergarmentBottomBoxers-boxers";
    private const string AnatomyPrefix = "wg-gen-";

    private static readonly string[] AnatomyLayers =
    {
        AnatomyPrefix + "under-testicles",
        AnatomyPrefix + "under-breasts",
        AnatomyPrefix + "behind-testicles",
    };

    [Test]
    public async Task PhotoShowsNoAnatomy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);

        // Boxers taken off: a viewer with Adult content off still sees them on.
        await server.WaitPost(() =>
        {
            var profile = MakeProfile().WithGenitals(FullProfile());
            server.EntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(player.Body,
                profile.WithCharacterAppearance(profile.Appearance.WithMarkings(new List<Marking> { new(Boxers, 1) })));
            var genitals = server.EntMan.GetComponent<GenitalsComponent>(player.Body);
            genitals.Undergarments = UndergarmentFlags.BottomRemoved;
            server.EntMan.Dirty(player.Body, genitals);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var body = pair.ToClientUid(player.Body);
            var sprites = client.System<SpriteSystem>();
            var photos = client.System<PhotoCaptureSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(body);
            var map = client.Transform(body).MapID;
            var square = new PhotoSquare(EntityUid.Invalid, client.System<TransformSystem>().GetWorldPosition(body), Angle.Zero, 3);

            bool Drawn(string key)
            {
                return sprites.TryGetLayer((body, sprite), key, out var layer, false) && layer.Visible;
            }

            void AssertOwnView(string when)
            {
                Assert.Multiple(() =>
                {
                    foreach (var key in AnatomyLayers)
                    {
                        Assert.That(Drawn(key), Is.True, $"{key} {when}");
                    }

                    Assert.That(Drawn(BoxersLayer), Is.False, $"The removed boxers {when}");
                });
            }

            void AssertPlain()
            {
                Assert.Multiple(() =>
                {
                    foreach (var key in AnatomyLayers)
                    {
                        Assert.That(Drawn(key), Is.False, $"{key} is in the photo.");
                    }

                    Assert.That(Drawn(BoxersLayer), Is.True, "The photo shows that the boxers are off.");
                });
            }

            AssertOwnView("before the photo");

            var drawn = false;
            photos.WithPhotoView(square, map, [], [], () =>
            {
                drawn = true;
                AssertPlain();
            });
            Assert.That(drawn, Is.True);
            AssertOwnView("right after the photo");

            Assert.Throws<InvalidOperationException>(() =>
                photos.WithPhotoView(square, map, [], [], () => throw new InvalidOperationException()));
            AssertOwnView("after a photo that failed");

            // A photo taken while something else holds the view leaves it held.
            var visuals = client.System<GenitalsVisualizerSystem>();
            visuals.HoldPlainView();
            photos.WithPhotoView(square, map, [], [], AssertPlain);
            AssertPlain();
            visuals.ReleasePlainView();
            AssertOwnView("once the last hold is gone");
        });

        await pair.CleanReturnAsync();
    }
}
