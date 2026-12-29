#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Humanoid;
using Content.Client._WG.CustomMarkings;
using Content.Client.Clickable;
using Content.Client.Lobby;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.Genitals;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>Socks go over art on the feet and legs, and drawn underwear stays on the body, so clothes cover it.</summary>
[TestFixture]
[TestOf(typeof(CustomMarkingSystem))]
public sealed class CustomMarkingUnderwearTest
{
    private const int Frame = CustomMarkingRules.FrameSize;
    private const string Stockings = "WGUndergarmentStripedStockings";
    private const string StockingsLayer = "WGUndergarmentStripedStockings-Striped_Stockings";

    // Hashes no other fixture stores art under: a pooled client keeps what it cut from a hash.
    private static readonly string PawsHash = string.Concat(Enumerable.Repeat("28", CustomMarkingRules.HashLength / 2));
    private static readonly string SocksHash = string.Concat(Enumerable.Repeat("79", CustomMarkingRules.HashLength / 2));

    private static readonly HumanoidVisualLayers[] BodyParts =
    {
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LFoot,
    };

    private static readonly CustomMarkingPlacement[] Underwear =
    {
        CustomMarkingPlacement.UndergarmentTop,
        CustomMarkingPlacement.UndergarmentBottom,
        CustomMarkingPlacement.UndergarmentSocks,
    };

    /// <summary>Drawn socks cover art on the feet, whichever was put on first, and the art stays over the hands.</summary>
    [Test]
    public async Task DrawnSocksGoOverFootArt([Values] bool custom, [Values] bool socksFirst)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await SetReach(pair);
        await pair.Client.WaitAssertion(() =>
        {
            using var doll = new Doll(pair, custom);
            var paws = new CustomMarking(PawsHash, CustomMarkingPlacement.Hands);
            var socks = new CustomMarking(SocksHash, CustomMarkingPlacement.UndergarmentSocks);
            doll.Wear(socksFirst ? new[] { socks, paws } : new[] { paws, socks });

            var (foot, hand) = (doll.PixelOn(HumanoidVisualLayers.LFoot, BodyRigKind.Foot), doll.PixelOn(HumanoidVisualLayers.LHand, BodyRigKind.Hand));
            var socksAt = socksFirst ? 0 : 1;
            Assert.Multiple(() =>
            {
                Assert.That(doll.TopMarkingAt(foot), Is.EqualTo(socksAt), "The art on the feet covers the socks.");
                Assert.That(doll.MarkingsAt(hand), Does.Contain(1 - socksAt), "The art on the hands is gone.");
                // A custom body has its hands under the uniform too, so there the marking put on last is on top.
                if (!custom)
                    Assert.That(doll.TopMarkingAt(hand), Is.EqualTo(1 - socksAt), "The art on the hands went under the socks.");
                Assert.That(doll.MarkingsAt(foot), Does.Contain(1 - socksAt), "The art on the feet is still there, under the socks.");
            });

            // Taken off, there is nothing for the art to go under.
            var worn = doll.LayerCount;
            doll.Hide(socks);
            Assert.That(doll.TopMarkingAt(foot), Is.EqualTo(1 - socksAt));
            Assert.That(doll.LayerCount, Is.LessThan(worn), "The art on the feet is one layer with the rest again.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The ready-made socks cover art on the feet too.</summary>
    [Test]
    public async Task ReadyMadeSocksGoOverFootArt([Values] bool custom)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await SetReach(pair);
        await pair.Client.WaitAssertion(() =>
        {
            using var doll = new Doll(pair, custom, Stockings);
            doll.Wear(new CustomMarking(PawsHash, CustomMarkingPlacement.Hands));

            var foot = doll.PixelOn(HumanoidVisualLayers.LFoot, BodyRigKind.Foot);
            var hand = doll.PixelOn(HumanoidVisualLayers.LHand, BodyRigKind.Hand);
            Assert.Multiple(() =>
            {
                Assert.That(doll.IndexAt(foot), Is.LessThan(doll.Index(StockingsLayer)), "The art on the feet covers the stockings.");
                Assert.That(doll.IndexAt(hand), Is.GreaterThan(doll.Index(custom ? StockingsLayer : "jumpsuit")), "The art on the hands went down with that on the feet.");
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>With art covering the whole canvas, only what is on the body shows of underwear, on every side.</summary>
    [Test]
    public async Task DrawnUnderwearStaysOnTheBody([Values] bool custom)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await SetReach(pair);
        await pair.Client.WaitAssertion(() =>
        {
            using var doll = new Doll(pair, custom);
            foreach (var placement in Underwear)
            {
                doll.Wear(new CustomMarking(SocksHash, placement));
                var past = 0;
                var missing = 0;
                for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
                {
                    for (var y = 0; y < Frame; y++)
                    {
                        for (var x = 0; x < Frame; x++)
                        {
                            var shows = doll.MarkingsAt((facing, x, y)).Count > 0;
                            var body = doll.OnBody(facing, x, y);
                            past += shows && !body ? 1 : 0;
                            missing += body && !shows ? 1 : 0;
                        }
                    }
                }

                Assert.That(past, Is.Zero, $"{placement}: pixels show past the body, where clothes don't cover them.");
                Assert.That(missing, Is.Zero, $"{placement}: pixels on the body are gone.");
            }

            // Other placements still reach past it.
            doll.Wear(new CustomMarking(SocksHash, CustomMarkingPlacement.Skin));
            Assert.That(doll.MarkingsAt((CustomMarkingArt.South, 0, 0)), Is.Not.Empty);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Anatomy shown under the clothes can reach past the body, so underwear drawn to cover it isn't cut then.</summary>
    [Test]
    public async Task UnderwearOverShownAnatomyIsWhole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await SetReach(pair);
        await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle);
        var client = pair.Client;
        var corner = (CustomMarkingArt.South, 0, 0);
        Doll doll = default!;
        await client.WaitPost(() =>
        {
            doll = new Doll(pair, false);
            doll.Wear(new CustomMarking(SocksHash, CustomMarkingPlacement.UndergarmentTop));
        });

        foreach (var under in new[] { false, true, false })
        {
            await client.WaitPost(() => doll.ShowAnatomy(under ? GenitalVisibility.ShowUnderClothing : GenitalVisibility.Normal));
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() => Assert.That(doll.MarkingsAt(corner).Count, Is.EqualTo(under ? 1 : 0)));
        }

        await client.WaitPost(() => doll.Dispose());
        await pair.CleanReturnAsync();
    }

    /// <summary>These are tests of the default, where art may reach past the body.</summary>
    private static async Task SetReach(Pair.TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(CustomMarkingCVars.BodyReach, false));
        await pair.RunTicksSync(5);
    }

    /// <summary>A human doll, with its species' body or a custom one of the same shape, that wears drawn markings.</summary>
    private sealed class Doll : IDisposable
    {
        private readonly IEntityManager _entMan;
        private readonly SpriteSystem _sprites;
        private readonly CustomMarkingSystem _markings;
        private readonly ClientBodyRigSystem _bodies;
        private readonly IClickMapManager _clicks;
        private readonly CustomMarkingResources _resources;
        private readonly Entity<HumanoidAppearanceComponent, SpriteComponent> _doll;
        private readonly BodyRigData? _rig;
        private readonly string? _key;

        public Doll(Pair.TestPair pair, bool custom, string? marking = null)
        {
            var client = pair.Client;
            _entMan = client.EntMan;
            _sprites = client.System<SpriteSystem>();
            _markings = client.System<CustomMarkingSystem>();
            _bodies = client.System<ClientBodyRigSystem>();
            _clicks = client.ResolveDependency<IClickMapManager>();
            _resources = CustomMarkingResources.For(client.ResolveDependency<IResourceCache>());
            foreach (var hash in new[] { PawsHash, SocksHash })
            {
                _resources.Store(hash, CustomMarkingBodyRigTest.Covering().ToPng());
            }

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            if (marking != null)
                profile = profile.WithCharacterAppearance(profile.Appearance.WithMarkings(new List<Marking> { new(marking, new List<Color> { Color.Red }) }));

            var uid = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
            _doll = (uid, _entMan.GetComponent<HumanoidAppearanceComponent>(uid), _entMan.GetComponent<SpriteComponent>(uid));
            if (!custom)
                return;

            _rig = _bodies.Template("Human", profile.Sex)!;
            _key = _bodies.RegisterLocal(_rig);
            _doll.Comp1.BodyRig = _key;
            _doll.Comp1.BodyRigUnderwear = true;
            _bodies.Refresh(uid);
            Assert.That(_bodies.IsWorn(uid), Is.True, "The doll doesn't wear the custom body.");
        }

        /// <summary>Loads the character with breasts that show as given, keeping the drawn markings.</summary>
        public void ShowAnatomy(GenitalVisibility visibility)
        {
            var anatomy = FullProfile();
            var profile = MakeProfile().WithGenitals(anatomy.WithBreasts(anatomy.Breasts!.With(visibility: visibility)))
                .WithCustomMarkings(_doll.Comp1.CustomMarkings.ToList());
            _entMan.System<HumanoidAppearanceSystem>().LoadProfile(_doll, profile);
        }

        public int LayerCount => _doll.Comp1.ClientCustomMarkingLayers.Count;

        public void Wear(params CustomMarking[] markings)
        {
            _doll.Comp1.CustomMarkings = markings.ToList();
            _doll.Comp1.HiddenCustomMarkings.Clear();
            _markings.Refresh((_doll.Owner, _doll.Comp1));
        }

        public void Hide(CustomMarking marking)
        {
            _doll.Comp1.HiddenCustomMarkings.Add(marking);
            _markings.Refresh((_doll.Owner, _doll.Comp1));
        }

        /// <summary>A pixel on a body part from the front, on no other.</summary>
        public (int Facing, int X, int Y) PixelOn(HumanoidVisualLayers layer, BodyRigKind kind)
        {
            for (var y = 0; y < Frame; y++)
            {
                for (var x = 0; x < Frame; x++)
                {
                    var on = _rig == null
                        ? BodyParts.Where(part => Opaque(part, CustomMarkingArt.South, x, y)).All(part => part == layer)
                        : Kinds(CustomMarkingArt.South, x, y).All(part => part == kind);
                    if (on && OnBody(CustomMarkingArt.South, x, y))
                        return (CustomMarkingArt.South, x, y);
                }
            }

            Assert.Fail($"The body has no pixel that is only on the {layer}.");
            return default;
        }

        public bool OnBody(int facing, int x, int y)
        {
            return _rig == null ? BodyParts.Any(part => Opaque(part, facing, x, y)) : Kinds(facing, x, y).Any();
        }

        /// <summary>Which worn markings draw something at a pixel, by position in the list, lowest drawn first.</summary>
        public List<int> MarkingsAt((int Facing, int X, int Y) at)
        {
            return Drawn(at).Select(layer => layer.Marking).ToList();
        }

        public int TopMarkingAt((int Facing, int X, int Y) at)
        {
            return MarkingsAt(at).Last();
        }

        /// <summary>The layer that draws the only marking at a pixel.</summary>
        public int IndexAt((int Facing, int X, int Y) at)
        {
            return Drawn(at).Single().Index;
        }

        public int Index(string key)
        {
            Assert.That(_sprites.LayerMapTryGet((_doll.Owner, _doll.Comp2), key, out var index, false), Is.True, $"The doll has no {key} layer.");
            return index;
        }

        private List<(int Index, int Marking)> Drawn((int Facing, int X, int Y) at)
        {
            var drawn = new List<(int Index, int Marking)>();
            foreach (var key in _doll.Comp1.ClientCustomMarkingLayers)
            {
                var index = Index(key);
                var rsi = ((SpriteComponent.Layer) _doll.Comp2[index]).ActualRsi!;
                if (Read(rsi).GetPixel(0, at.Facing, at.X, at.Y).A == 0)
                    continue;

                var marking = Enumerable.Range(0, _doll.Comp1.CustomMarkings.Count)
                    .Single(i => key == CustomMarkingSystem.LayerKey(i) || key.StartsWith($"{CustomMarkingSystem.LayerKey(i)}-", StringComparison.Ordinal));
                drawn.Add((index, marking));
            }

            drawn.Sort();
            return drawn;
        }

        private readonly Dictionary<string, CustomMarkingArt> _read = new();

        private CustomMarkingArt Read(RSI rsi)
        {
            var name = rsi.Path.FilenameWithoutExtension;
            if (_read.TryGetValue(name, out var known))
                return known;

            Assert.That(_resources.TryGetPng(name, out var png), Is.True);
            return _read[name] = CustomMarkingPng.Read(png!)!;
        }

        private bool Opaque(HumanoidVisualLayers part, int facing, int x, int y)
        {
            if (!_sprites.LayerMapTryGet((_doll.Owner, _doll.Comp2), part, out var index, false)
                || _doll.Comp2[index] is not SpriteComponent.Layer { ActualRsi: { } rsi } layer
                || !rsi.TryGetState(layer.State, out var state))
                return false;

            var direction = state.RsiDirections == RsiDirectionType.Dir1 ? RsiDirection.South : (RsiDirection) facing;
            return _clicks.IsOpaque(rsi, layer.State, direction, 0, new Vector2i(x, y));
        }

        private IEnumerable<BodyRigKind> Kinds(int facing, int x, int y)
        {
            return _rig!.Parts.Where(part => BodyRigRules.Opaque(part, _rig.Canvas, facing, x, y)).Select(part => part.Kind);
        }

        public void Dispose()
        {
            _entMan.DeleteEntity(_doll);
            if (_key != null)
                _bodies.ForgetLocal(_key);
        }
    }
}
