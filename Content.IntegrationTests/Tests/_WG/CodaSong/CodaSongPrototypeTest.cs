#nullable enable
using System.Linq;
using Content.Shared._WG.CodaSong;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CodaSong;

/// <summary>Every piece's stems exist and run as long as the piece says, since its closing fade is timed by it.</summary>
[TestFixture]
[TestOf(typeof(WGCodaSongPrototype))]
public sealed class CodaSongPrototypeTest
{
    [Test]
    public async Task StemsExistAndMatchTheirPiece()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var res = server.ResolveDependency<IResourceManager>();
            var audio = server.EntMan.System<SharedAudioSystem>();
            Assert.Multiple(() =>
            {
                foreach (var song in server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGCodaSongPrototype>())
                {
                    Assert.That(song.Loops, Is.GreaterThanOrEqualTo(1), $"{song.ID} never plays.");
                    TimeSpan? first = null;
                    foreach (var stem in song.Stems.Values.Concat(song.Turned.Values))
                    {
                        if (!res.ContentFileExists(stem))
                        {
                            Assert.Fail($"{song.ID}: {stem} doesn't exist.");
                            continue;
                        }

                        var length = audio.GetAudioLength(new ResolvedPathSpecifier(stem));
                        // Looping stems of different lengths would drift apart on the second round.
                        first ??= length;
                        if (song.Loops > 1)
                            Assert.That(length, Is.EqualTo(first), $"{song.ID}: {stem} loops out of step with the others.");
                        Assert.That(length.TotalSeconds, Is.EqualTo(song.Seconds).Within(0.5), $"{song.ID}: {stem} isn't as long as the piece.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
