using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Genitals;
using Content.Client._WG.MadeSprites;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.Genitals.Events;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;

namespace Content.Client._WG.CustomMarkings;

/// <summary>
/// Draws the custom markings a humanoid wears. Art is fetched from the server once per hash and kept as an RSI in
/// <see cref="CustomMarkingResources"/>; bodies whose art hasn't arrived yet get it when it does.
/// </summary>
public sealed partial class CustomMarkingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private WGMadeSprites _maker = default!;
    [Dependency] private GenitalsVisualizerSystem _genitalsVisuals = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>Layer keys are numbered, so this is also the most markings one body can show.</summary>
    private const int MaxLayers = CustomMarkingRules.MaxWornCap;

    /// <summary>The layers hair, frills and ears are drawn on.</summary>
    private static readonly HumanoidVisualLayers[] HeadLayers =
    {
        HumanoidVisualLayers.FacialHair,
        HumanoidVisualLayers.Hair,
        HumanoidVisualLayers.HeadSide,
        HumanoidVisualLayers.HeadTop,
    };

    /// <summary>What one species or another draws next, over those.</summary>
    private static readonly HumanoidVisualLayers[] OverHeadLayers =
    {
        HumanoidVisualLayers.Wings,
        HumanoidVisualLayers.TailOversuit,
        HumanoidVisualLayers.Tail,
    };

    private static readonly string[] OverHeadSlots = { "suitstorage", "balaclava", "maskalt", "mask", "head", "helmetcover" };

    private CustomMarkingResources _resources = default!;

    private readonly Dictionary<string, RSI> _art = new();

    /// <summary>Hashes the server has no art for, so they aren't asked for again.</summary>
    private readonly HashSet<string> _unavailable = new();

    /// <summary>Hashes asked for and not yet answered.</summary>
    private readonly HashSet<string> _requested = new();

    private readonly List<string> _toRequest = new();

    /// <summary>Raised when the art for a hash becomes drawable.</summary>
    public event Action<string>? ArtLoaded;

    public override void Initialize()
    {
        base.Initialize();

        _resources = CustomMarkingResources.For(_resCache);

        SubscribeNetworkEvent<CustomMarkingArtEvent>(OnArt);
        // GenitalsVisualizerSystem owns (GenitalsComponent, HumanoidMarkingsAppliedEvent); this pair is ours alone.
        SubscribeLocalEvent<HumanoidAppearanceComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        Subs.CVar(_cfg, CustomMarkingCVars.EraseBody, _ => RefreshAll());
        Subs.CVar(_cfg, CustomMarkingCVars.BodyReach, _ =>
        {
            _cut.Clear();
            RefreshAll();
        });
        Subs.CVar(_cfg, CustomMarkingCVars.Glow, _ =>
        {
            _cut.Clear();
            RefreshAll();
        });

        InitializeLibrary();
    }

    /// <summary>Whether the server lets marking pixels glow; off, every marking is drawn lit.</summary>
    public bool GlowEnabled => _cfg.GetCVar(CustomMarkingCVars.Glow);

    /// <summary>The art for a hash if it is here already. Otherwise asks the server for it, once.</summary>
    public bool TryGetArt(string hash, [NotNullWhen(true)] out RSI? rsi)
    {
        if (_art.TryGetValue(hash, out rsi))
            return true;

        if (!CustomMarkingRules.IsValidHash(hash) || _unavailable.Contains(hash))
            return false;

        // Fetched before a reconnect: the art outlives this system.
        if (_resources.Has(hash))
            return Load(hash, out rsi);

        if (_requested.Add(hash))
            _toRequest.Add(hash);

        return false;
    }

    /// <summary>
    /// Keeps art the player just saved under the hash the server gave it, so it shows without a trip to fetch it.
    /// </summary>
    public void Remember(string hash, CustomMarkingArt art)
    {
        if (!CustomMarkingRules.IsValidHash(hash) || _art.ContainsKey(hash))
            return;

        _unavailable.Remove(hash);
        Store(hash, art.ToPng(), art.GetFrameTimes(), art.Erase, art.PingPongs, art.HasGlow() ? art.Glow : null);
        if (Load(hash, out _))
            ArtLoaded?.Invoke(hash);
    }

    /// <summary>The PNG sheet for a hash that <see cref="TryGetArt"/> has returned.</summary>
    public bool TryGetPng(string hash, [NotNullWhen(true)] out byte[]? png)
    {
        return _resources.TryGetPng(hash, out png);
    }

    /// <summary>
    /// The art for a hash that <see cref="TryGetArt"/> has returned, read back whole for the editor: its frames,
    /// how long each shows, its erase mask and what glows.
    /// </summary>
    public bool TryReadArt(string hash, [NotNullWhen(true)] out CustomMarkingArt? art)
    {
        art = null;
        if (!_resources.TryGetPng(hash, out var png) || CustomMarkingPng.Read(png, CustomMarkingPng.CanvasOf(png)) is not { } read)
            return false;

        if (_resources.GetFrameTimes(hash) is { } times && times.Length == read.Frames)
        {
            for (var frame = 0; frame < times.Length; frame++)
            {
                read.SetFrameTime(frame, times[frame]);
            }
        }

        if (_resources.TryGetErase(hash, out var erase) && erase.Length == read.Erase.Length)
            erase.CopyTo(read.Erase, 0);

        read.PingPong = _resources.GetPingPong(hash);
        if (_resources.TryGetGlow(hash, out var glow))
            read.SetGlowMask(glow);

        art = read;
        return true;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        CheckMade();

        while (_toRequest.Count > 0)
        {
            var count = Math.Min(_toRequest.Count, CustomMarkingRules.MaxRequestedArt);
            RaiseNetworkEvent(new CustomMarkingArtRequestEvent(_toRequest.GetRange(0, count)));
            _toRequest.RemoveRange(0, count);
        }
    }

    private void OnArt(CustomMarkingArtEvent ev)
    {
        if (!CustomMarkingRules.IsValidHash(ev.Hash))
            return;

        var asked = _requested.Remove(ev.Hash);
        if (ev.Png == null)
        {
            // Also sent unasked when an admin blocks art, so anything already fetched is dropped.
            _unavailable.Add(ev.Hash);
            _resources.Remove(ev.Hash);
            _eraseMasks.Remove(ev.Hash);
            _decoded.Remove(ev.Hash);
            if (_art.Remove(ev.Hash))
                RefreshWearers(ev.Hash);

            ForgetMade(ev.Hash);
            return;
        }

        if (!asked)
            return;

        // The sheet has to be for the canvas it says it is.
        if (CustomMarkingPng.CanvasOf(ev.Png) != ev.Canvas)
        {
            Log.Error($"Custom marking art {ev.Hash} came with a sheet that isn't for a {ev.Canvas} canvas.");
            _unavailable.Add(ev.Hash);
            return;
        }

        Store(ev.Hash, ev.Png, ev.FrameTimes, ev.Erase, ev.PingPong, ev.Glow);
        if (!Load(ev.Hash, out _))
            return;

        RefreshWearers(ev.Hash);
        ArtLoaded?.Invoke(ev.Hash);
    }

    private void Store(string hash, byte[] png, int[]? frameTimes, byte[]? erase, bool pingPong, byte[]? glow)
    {
        _eraseMasks.Remove(hash);
        _resources.Store(hash, png, frameTimes, erase, pingPong: pingPong, glow: glow);
    }

    private void RefreshWearers(string hash)
    {
        var query = EntityQueryEnumerator<HumanoidAppearanceComponent>();
        while (query.MoveNext(out var uid, out var humanoid))
        {
            foreach (var marking in humanoid.CustomMarkings)
            {
                if (marking.Hash != hash)
                    continue;

                Refresh((uid, humanoid));
                break;
            }
        }
    }

    private void RefreshAll()
    {
        var query = EntityQueryEnumerator<HumanoidAppearanceComponent>();
        while (query.MoveNext(out var uid, out var humanoid))
        {
            if (humanoid.CustomMarkings.Count > 0)
                Refresh((uid, humanoid));
        }
    }

    private bool Load(string hash, [NotNullWhen(true)] out RSI? rsi)
    {
        try
        {
            rsi = _resources.Load(hash, _maker);
        }
        catch (Exception e)
        {
            Log.Error($"Custom marking art {hash} didn't load: {e.Message}");
            _unavailable.Add(hash);
            rsi = null;
            return false;
        }

        _art[hash] = rsi;
        return true;
    }

    private void OnMarkingsApplied(Entity<HumanoidAppearanceComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        Refresh(ent);
    }

    /// <summary>Rebuilds a body's custom marking layers from the list on its humanoid component.</summary>
    public void Refresh(Entity<HumanoidAppearanceComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var spriteComp))
            return;

        var sprite = new Entity<SpriteComponent?>(ent, spriteComp);
        RemoveErase(sprite);
        _standing.Remove(ent);
        foreach (var key in ent.Comp.ClientCustomMarkingLayers)
        {
            _bodyRig.ReleaseLayer(ent, key);
            _sprite.RemoveLayer(sprite, key, false);
        }

        ent.Comp.ClientCustomMarkingLayers.Clear();

        // On a custom body the body's parts own the art, and erase masks don't apply.
        var rig = RigOf(ent);
        var erase = new byte[CustomMarkingRules.EraseBytes];
        var covered = new byte[CustomMarkingRules.EraseBytes];
        var worn = ent.Comp.CustomMarkings;
        for (var i = 0; i < worn.Count && i < MaxLayers; i++)
        {
            var marking = worn[i];
            // Hidden for now by its wearer (MarkingToggles).
            if (ent.Comp.HiddenCustomMarkings.Contains(marking) || !TryGetArt(marking.Hash, out var rsi))
                continue;

            // Hidden from other viewers: the undergarment was removed and the viewer can't see anatomy.
            if (marking.Placement is CustomMarkingPlacement.UndergarmentTop or CustomMarkingPlacement.UndergarmentBottom)
            {
                var category = marking.Placement == CustomMarkingPlacement.UndergarmentTop
                    ? MarkingCategories.UndergarmentTop
                    : MarkingCategories.UndergarmentBottom;
                if (_genitalsVisuals.IsUndergarmentHidden(ent.Owner, category))
                    continue;
            }

            var canvas = rsi.Size.X;
            if (!CanWear(ent, canvas))
                continue;

            foreach (var (placement, facings) in CustomMarkingSides.Groups(marking))
            {
                Draw(i, new CustomMarking(marking.Hash, placement), facings, rsi, canvas);
            }
        }

        ApplyErase(sprite, erase, covered);
        return;

        // Adds the facings of a marking that share a placement, in layers of their own.
        void Draw(int number, CustomMarking marking, int facings, RSI rsi, int canvas)
        {
            // Art on the feet and legs goes under socks, and the rest of it over the hands.
            if (GetLegsIndex(sprite, marking.Placement) is { } under)
            {
                DrawShare(number, marking, facings, rsi, canvas, Share.Legs, under);
                DrawShare(number, marking, facings, rsi, canvas, Share.Rest, GetLayerIndex(sprite, marking.Placement));
                return;
            }

            DrawShare(number, marking, facings, rsi, canvas, Share.All, GetLayerIndex(sprite, marking.Placement));
        }

        void DrawShare(int number, CustomMarking marking, int facings, RSI rsi, int canvas, Share share, int? depth)
        {
            // The map of what the art lies on is the same for both shares.
            var over = share == Share.Legs ? GetLayerIndex(sprite, marking.Placement) : depth;

            // Clothing that hides part of the body hides the art on that part, which ArtFor has cut out already;
            // the rest of the marking stays, under or over the clothing as its placement has it. Art on the hair
            // is the exception: it is there to change the hair, so all of it goes whenever the hair is hidden.
            var visible = marking.Placement != CustomMarkingPlacement.Hair
                          || !ent.Comp.HiddenLayers.ContainsKey(HumanoidVisualLayers.Hair)
                          && !ent.Comp.PermanentlyHidden.Contains(HumanoidVisualLayers.Hair);

            foreach (var piece in PiecesOf(rig, marking.Placement, canvas))
            {
                // Art on the body goes without the pixels that lay on a hidden body part.
                var cut = rig != null
                    ? ArtForRig(sprite, marking, rsi, rig, canvas, piece, facings: facings, share: share)
                    : ArtFor(sprite, marking, rsi, over, facings, share);
                if (cut is not { } shown)
                    continue;

                var poses = rig == null ? null : PosesOf(sprite, marking, rsi, rig, canvas, piece, facings, share);
                AddLayer(OnLegs(OnSide(LayerKey(number), facings), share), shown.Rsi, posed => posed.Rsi);
                // The glowing pixels go just over the lit ones, drawn unshaded.
                if (AddLayer(OnLegs(OnSide(GlowKey(number), facings), share), shown.Glow, posed => posed.Glow) is { } glow)
                    spriteComp.LayerSetShader(glow, SpriteSystem.UnshadedId.Id);

                if (rig != null)
                    continue;

                if (TryGetErase(marking.Hash, out var mask))
                    CustomMarkingErase.Add(erase, mask);

                if (visible)
                    CustomMarkingErase.Add(covered, shown.Solid);

                int? AddLayer(string name, RSI? art, Func<Shown, RSI?> artOf)
                {
                    if (art == null)
                        return null;

                    var key = OnLoop(name, piece);
                    var layer = _sprite.AddRsiLayer(sprite, CustomMarkingResources.State, art, depth);
                    NoteStanding(ent, art);
                    _sprite.LayerMapSet(sprite, key, layer);
                    ent.Comp.ClientCustomMarkingLayers.Add(key);
                    _sprite.LayerSetVisible(sprite, layer, visible);
                    if (poses != null)
                        PlaceOnRig(sprite, marking, canvas, key, layer, art, poses, artOf, piece, visible);

                    depth = layer + 1;
                    return layer;
                }
            }
        }
    }

    /// <summary>The key of the layer drawing a body's custom marking at this position in its list.</summary>
    public static string LayerKey(int index)
    {
        return $"wg-custom-marking-{index}";
    }

    /// <summary>The key of a marking's layer for some facings: its own for those that go with the front.</summary>
    public static string OnSide(string key, int facings)
    {
        return (facings & 1) != 0 ? key : $"{key}-side-{facings}";
    }

    /// <summary>The key of the layer drawing what of a marking lies on the legs, while socks go over it.</summary>
    public static string LegsKey(string key)
    {
        return $"{key}-legs";
    }

    private static string OnLegs(string key, Share share)
    {
        return share == Share.Legs ? LegsKey(key) : key;
    }

    /// <summary>The key of the layer drawing the glowing pixels of a body's custom marking at this position in its list.</summary>
    public static string GlowKey(int index)
    {
        return $"wg-custom-marking-glow-{index}";
    }

    /// <summary>The index of the lowest layer of the underwear drawn as custom markings on a body, or null for none.</summary>
    public int? UnderwearIndex(Entity<SpriteComponent?> sprite)
    {
        if (!TryComp<HumanoidAppearanceComponent>(sprite, out var humanoid))
            return null;

        int? lowest = null;
        for (var i = 0; i < humanoid.CustomMarkings.Count && i < MaxLayers; i++)
        {
            if (CustomMarkingSides.CanVary(humanoid.CustomMarkings[i].Placement))
                continue;

            if (LowestLayer(sprite, humanoid, i) is { } index && (lowest == null || index < lowest))
                lowest = index;
        }

        return lowest;
    }

    /// <summary>The index of the lowest layer drawing a body's custom marking at a position in its list, or null for none.</summary>
    private int? LowestLayer(Entity<SpriteComponent?> sprite, HumanoidAppearanceComponent humanoid, int number)
    {
        int? lowest = null;
        foreach (var key in humanoid.ClientCustomMarkingLayers)
        {
            // The pieces of a marking on looping parts are keyed after it.
            var own = key == LayerKey(number) || key == GlowKey(number)
                      || key.StartsWith($"{LayerKey(number)}-", StringComparison.Ordinal)
                      || key.StartsWith($"{GlowKey(number)}-", StringComparison.Ordinal);
            if (own && _sprite.LayerMapTryGet(sprite, key, out var index, false) && (lowest == null || index < lowest))
                lowest = index;
        }

        return lowest;
    }

    /// <summary>
    /// Where a placement's layer goes: just under the first layer that draws over it, which puts it above the
    /// body part's own markings and above custom markings added before it. Null, for the top, when the sprite has
    /// no such layer. On a custom body, the layer sits by its placement around the body's composites.
    /// </summary>
    public int? GetLayerIndex(Entity<SpriteComponent?> sprite, CustomMarkingPlacement placement)
    {
        if (RigOf(sprite.Owner) != null)
            return GetRigLayerIndex(sprite, placement);

        int index;
        switch (placement)
        {
            case CustomMarkingPlacement.Behind:
                return _sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.Chest, out index, false) ? index : 0;
            case CustomMarkingPlacement.Skin:
                if (_sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.Genital, out index, false)
                    || _sprite.LayerMapTryGet(sprite, "jumpsuit", out index, false))
                    return index;

                break;
            case CustomMarkingPlacement.Hands:
                if (_sprite.LayerMapTryGet(sprite, "gloves", out index, false))
                    return index;

                break;
            case CustomMarkingPlacement.Hair:
                return GetIndexOverHead(sprite);
            case CustomMarkingPlacement.Front:
                return GetIndexOverHats(sprite);
            case CustomMarkingPlacement.UndergarmentTop:
                if (_sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.UndergarmentTop, out index, false))
                    return index;

                break;
            case CustomMarkingPlacement.UndergarmentSocks:
                if (_sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.UndergarmentSocks, out index, false))
                    return index;

                break;
            case CustomMarkingPlacement.UndergarmentBottom:
                if (_sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.UndergarmentBottom, out index, false))
                    return index;

                break;
        }

        return null;
    }

    /// <summary>
    /// Where art on top of clothing goes: just under the helmet cover's layer, or under the pockets on a sprite that
    /// draws that layer below the hat or the tail, as preview dolls, harpies and IPCs do. Null, for the top, when
    /// neither is above them or the sprite has no helmet cover layer.
    /// </summary>
    private int? GetIndexOverHats(Entity<SpriteComponent?> sprite)
    {
        if (!_sprite.LayerMapTryGet(sprite, "helmetcover", out var cover, false))
            return null;

        var hats = -1;
        if (_sprite.LayerMapTryGet(sprite, "head", out var head, false))
            hats = head;

        if (_sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.Tail, out var tail, false))
            hats = Math.Max(hats, tail);

        if (cover > hats)
            return cover;

        return _sprite.LayerMapTryGet(sprite, "pocket1", out var pocket, false) && pocket > hats ? pocket : null;
    }

    /// <summary>
    /// Where art on the hair goes: over the hair, the frills and the ears with their markings, so those can be
    /// drawn on, and under masks and hats. Species order what follows differently, so that is under the lowest
    /// layer above them. Null, for the top, when the sprite has no such layers.
    /// </summary>
    private int? GetIndexOverHead(Entity<SpriteComponent?> sprite)
    {
        var top = -1;
        foreach (var layer in HeadLayers)
        {
            if (_sprite.LayerMapTryGet(sprite, layer, out var index, false))
                top = Math.Max(top, index);
        }

        if (top < 0)
            return null;

        int? over = null;
        foreach (var layer in OverHeadLayers)
        {
            if (_sprite.LayerMapTryGet(sprite, layer, out var index, false) && index > top && (over == null || index < over))
                over = index;
        }

        foreach (var slot in OverHeadSlots)
        {
            if (_sprite.LayerMapTryGet(sprite, slot, out var index, false) && index > top && (over == null || index < over))
                over = index;
        }

        return over;
    }
}
