using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Content.Client.Clickable;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

/// <summary>
/// Draws custom bodies. A body is fetched from the server once per hash, baked (composites, masks, clothing maps
/// and wound overlays, <see cref="BodyRigBaker"/>) once per set of parts still attached, and kept as RSIs in
/// <see cref="BodyRigResources"/>. Bodies whose data hasn't arrived yet are drawn when it does.
/// </summary>
public sealed partial class BodyRigSystem : EntitySystem
{
    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private IResourceManager _resManager = default!;
    [Dependency] private IClickMapManager _clickMaps = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>The stored RSI of identity maps that displacement layers load before they get a body's own.</summary>
    public const string PlaceholderMaps = "maps";

    /// <summary>Most baked variants kept, and the most bytes of art in them; the least recently used that nobody in sight wears goes first.</summary>
    private const int MaxVariants = 64;

    private const long MaxVariantBytes = 192 * 1024 * 1024;

    /// <summary>The most bytes of art in the variants of one body, past which its own go first, so that it can't push out others'.</summary>
    private const long MaxVariantShare = 64 * 1024 * 1024;

    /// <summary>How long an answer is waited for before the server is asked again: it answers nothing when it is asked for too much.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private const int MaxRequested = 16;

    private BodyRigResources _resources = default!;
    /// <summary>Wound textures that tile, brute then burn; null where they didn't load.</summary>
    private byte[]?[]? _woundTextures;

    private static readonly ResPath WoundsRsi = new("/Textures/_WG/BodyRig/wounds.rsi");

    private const int WoundSize = 64;

    private static readonly string[] WoundTypes = { "brute", "burn" };

    private readonly Dictionary<string, BodyRigData?> _bodies = new();

    /// <summary>Parts kept to add to bodies, by hash, which can't be worn as they are.</summary>
    private readonly Dictionary<string, BodyRigData> _loose = new();

    /// <summary>The bodies asked for, and when.</summary>
    private readonly Dictionary<string, TimeSpan> _requested = new();

    private readonly List<string> _toRequest = new();

    /// <summary>The bodies that came and are read now, off the main thread as large ones take a while. One that is let go of meanwhile isn't kept.</summary>
    private readonly Dictionary<string, object> _reading = new();

    /// <summary>Wearers whose body is baked in a later frame, as another was in this one.</summary>
    private readonly List<EntityUid> _waiting = new();

    /// <summary>Whether a body was baked since the screen was last drawn.</summary>
    private bool _bakedVariant;

    private long _variantBytes;
    private readonly Dictionary<(string Key, ulong Present, ulong Tint), BodyRigVariant> _variants = new();
    private int _localCount;
    private int _variantCount;
    private long _useClock;

    /// <summary>Raised when a body's data arrives, by hash.</summary>
    public event Action<string>? BodyLoaded;

    /// <summary>Raised when the server says that it has no body to show for a hash.</summary>
    public event Action<string>? BodyMissing;

    public override void Initialize()
    {
        base.Initialize();
        // Damage visuals show the species' wounds again in their appearance update; this hides them in the same frame.
        UpdatesAfter.Add(typeof(AppearanceSystem));
        // What moves is where it is drawn by then.
        UpdatesAfter.Add(typeof(TransformSystem));

        _resources = BodyRigResources.For(_resManager);
        StorePlaceholderMaps();
        SubscribeNetworkEvent<BodyRigArtEvent>(OnArt);
        InitializeSprite();
        InitializeClothing();
        InitializeMotion();
        InitializeFrames();
        InitializeTalk();
        InitializeLibrary();
        InitializeSevered();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ShutdownTalk();

        _reading.Clear();
        ShutdownFrames();
        // Click maps are kept for the whole run of the game, and would keep the bodies of this server with them.
        EvictAll();
        foreach (var look in _severedArt.Values)
        {
            Forget(look.Art);
        }

        foreach (var whole in _whole.Values)
        {
            Forget(whole?.Rsi);
        }
    }

    /// <summary>Keeps a body made in the builder under a key only this client knows, for the preview doll to wear.</summary>
    public string RegisterLocal(BodyRigData rig)
    {
        var key = $"local-{++_localCount}";
        _bodies[key] = rig.Clone();
        return key;
    }

    /// <summary>Forgets a body registered with <see cref="RegisterLocal"/>.</summary>
    public void ForgetLocal(string key)
    {
        _bodies.Remove(key);
        EvictAll(key);
    }

    /// <summary>Keeps a body or part the player just saved under its hash, so it shows without a trip to fetch it.</summary>
    public void Remember(string hash, BodyRigData rig)
    {
        if (!BodyRigRules.IsValidHash(hash) || _bodies.TryGetValue(hash, out var known) && known != null)
            return;

        var kept = rig.Clone();
        if (IsLoose(kept) is { } loose)
            Keep(hash, kept, loose);

        BodyLoaded?.Invoke(hash);
        RefreshWearers(hash);
    }

    /// <summary>A body by hash or local key if it is here. Otherwise asks the server for it, once.</summary>
    public bool TryGetBody(string key, [NotNullWhen(true)] out BodyRigData? rig)
    {
        if (_bodies.TryGetValue(key, out rig))
            return rig != null;

        if (!BodyRigRules.IsValidHash(key))
            return false;

        if (!_requested.ContainsKey(key) && !_reading.ContainsKey(key))
            Request(key);

        return false;
    }

    private void Request(string hash)
    {
        _requested[hash] = _timing.RealTime;
        _toRequest.Add(hash);
    }

    /// <summary>Asks again for the bodies that no answer came for.</summary>
    private void RequestAgain()
    {
        foreach (var (hash, asked) in _requested)
        {
            if (_timing.RealTime - asked >= RequestTimeout)
                Request(hash);
        }
    }

    /// <summary>Whether the server said that it has no body to show for a hash, nor a part.</summary>
    public bool IsMissing(string hash)
    {
        return _bodies.TryGetValue(hash, out var known) && known == null && !_loose.ContainsKey(hash);
    }

    /// <summary>A body or a part by hash, to add to another, if it is here. Otherwise asks the server for it, once.</summary>
    public bool TryGetLoose(string hash, [NotNullWhen(true)] out BodyRigData? rig)
    {
        return _loose.TryGetValue(hash, out rig) || TryGetBody(hash, out rig);
    }

    /// <summary>Files a body under its hash, or a part among those.</summary>
    private void Keep(string hash, BodyRigData rig, bool loose)
    {
        _bodies[hash] = loose ? null : rig;
        if (loose)
            _loose[hash] = rig;
    }

    /// <summary>Whether something is a body, or a part to add to one; null when it is neither.</summary>
    private static bool? IsLoose(BodyRigData rig)
    {
        var limits = BodyRigRules.Limits.Widest;
        if (BodyRigRules.Validate(rig, limits) == null)
            return false;

        return BodyRigRules.Validate(rig, limits with { Loose = true }) == null ? true : null;
    }

    /// <summary>Lets go of bodies and parts that were only looked at; they are asked for again when needed.</summary>
    public void Drop(IEnumerable<string> hashes)
    {
        var gone = new HashSet<string>(hashes);
        foreach (var (key, _, _) in _variants.Keys)
        {
            gone.Remove(key);
        }

        // Somebody may be waiting for one that is still read.
        var wearers = AllEntityQuery<HumanoidAppearanceComponent>();
        while (wearers.MoveNext(out _, out var humanoid))
        {
            if (humanoid.BodyRig is { } worn)
                gone.Remove(worn);
        }

        foreach (var hash in gone)
        {
            _bodies.Remove(hash);
            _loose.Remove(hash);
            _reading.Remove(hash);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        RequestAgain();
        while (_toRequest.Count > 0)
        {
            var count = Math.Min(_toRequest.Count, MaxRequested);
            RaiseNetworkEvent(new BodyRigArtRequestEvent(_toRequest.GetRange(0, count)));
            _toRequest.RemoveRange(0, count);
        }

        LoadFrames();
        _bakedVariant = false;
        while (_waiting.Count > 0 && !_bakedVariant)
        {
            var uid = _waiting[0];
            _waiting.RemoveAt(0);
            if (!TerminatingOrDeleted(uid) && HasComp<HumanoidAppearanceComponent>(uid))
                Refresh(uid);
        }

        UpdateSprites(frameTime);
        UpdateSevered();
    }

    private void OnArt(BodyRigArtEvent ev)
    {
        if (!BodyRigRules.IsValidHash(ev.Hash))
            return;

        if (ev.Changed)
        {
            if (!IsMissing(ev.Hash))
                return;

            _bodies.Remove(ev.Hash);
            RefreshWearers(ev.Hash);
            RefreshSevered(ev.Hash);
            return;
        }

        var asked = _requested.Remove(ev.Hash);
        if (ev.Data == null)
        {
            // Also sent unasked when an admin blocks a body, so anything already here is dropped.
            _reading.Remove(ev.Hash);
            _bodies[ev.Hash] = null;
            _loose.Remove(ev.Hash);
            EvictAll(ev.Hash);
            BodyMissing?.Invoke(ev.Hash);
            RefreshWearers(ev.Hash);
            RefreshSevered(ev.Hash);
            return;
        }

        if (asked)
            Read(ev.Hash, ev.Data);
    }

    /// <summary>Reads and checks a body that came, and shows it.</summary>
    private async void Read(string hash, byte[] data)
    {
        var reading = _reading[hash] = new object();
        var (rig, loose) = await Task.Run(() => Decode(data));
        if (_reading.GetValueOrDefault(hash) != reading)
            return;

        _reading.Remove(hash);
        if (rig == null)
        {
            _bodies[hash] = null;
            Log.Error($"Custom body {hash} didn't decode.");
            BodyMissing?.Invoke(hash);
            return;
        }

        Keep(hash, rig, loose);
        BodyLoaded?.Invoke(hash);
        RefreshWearers(hash);
        RefreshSevered(hash);
    }

    /// <summary>What the server sent as a body, and whether it is only a part; null for what is neither.</summary>
    private static (BodyRigData? Rig, bool Loose) Decode(byte[] data)
    {
        try
        {
            return BodyRigCodec.Decode(data, BodyRigPixels.Read) is { } rig && IsLoose(rig) is { } loose ? (rig, loose) : default;
        }
        catch (Exception)
        {
            return default;
        }
    }

    /// <summary>The tiling wound textures, read once from the shipped wound sprites.</summary>
    private byte[]?[] GetWoundTextures()
    {
        if (_woundTextures != null)
            return _woundTextures;

        _woundTextures = new byte[]?[WoundTypes.Length];
        var art = ReadStates(WoundsRsi, WoundTypes);
        for (var i = 0; i < WoundTypes.Length; i++)
        {
            if (art.TryGetValue(WoundTypes[i], out var texture) && texture.Size == new Vector2i(WoundSize, WoundSize))
                _woundTextures[i] = BodyRigCodec.Tidy(texture.Facing(0));
        }

        return _woundTextures;
    }

    /// <summary>
    /// A body baked for a set of attached parts and the wearer's colours, loading it the first time; false while it
    /// isn't here.
    /// </summary>
    public bool TryGetVariant(string key, ulong present, Color skin, Color eyes, [NotNullWhen(true)] out BodyRigVariant? variant)
    {
        variant = null;
        if (!TryGetBody(key, out var rig) || GetHuman() is not { } human)
            return false;

        present &= BodyRigRules.AllPresent(rig);
        var tint = TintOf(rig, skin, eyes);
        if (_variants.TryGetValue((key, present, tint), out variant))
        {
            variant.LastUsed = ++_useClock;
            return true;
        }

        if (tint != 0 || BodyRigRules.Takes(rig, BodyRigTint.Custom))
            rig = BodyRigRules.Tint(rig, skin, eyes);

        var baked = BodyRigBaker.Bake(rig, human, present);
        _bakedVariant = true;
        var made = new BodyRigVariant
        {
            Name = $"v{++_variantCount}",
            Key = key,
            Present = present,
            Rig = rig,
            Baked = baked,
            LastUsed = ++_useClock,
        };

        if (LoadBaked(made.Name, $"Custom body {key}", baked, made.Cloth) is not { } art)
        {
            _bodies[key] = null;
            return false;
        }

        (made.Body, made.Maps, made.Prints, made.Bytes) = art;
        variant = made;

        // Nothing reads what was drawn again.
        KeepOwners(variant);
        Discard(baked);
        AddPoses(variant);
        _variants[(key, present, tint)] = variant;
        _variantBytes += variant.Bytes;
        while (BytesOf(key) > MaxVariantShare && EvictOldest(variant, key))
        {
        }

        while ((_variants.Count > MaxVariants || _variantBytes > MaxVariantBytes) && EvictOldest(variant))
        {
        }

        return true;
    }

    /// <summary>Whether a body has to be baked to be shown, which is put off when another was since the screen was last drawn.</summary>
    private bool MustWait(EntityUid uid, string key, ulong present, Color skin, Color eyes)
    {
        // A body that is made in the studio is shown at once.
        if (!_bakedVariant || !BodyRigRules.IsValidHash(key) || !TryGetBody(key, out var rig)
            || _variants.ContainsKey((key, present & BodyRigRules.AllPresent(rig), TintOf(rig, skin, eyes))))
        {
            return false;
        }

        if (!_waiting.Contains(uid))
            _waiting.Add(uid);

        return true;
    }

    /// <summary>The wearer's colours that some part takes, as only those tell variants apart: a part's own are in the key.</summary>
    private static ulong TintOf(BodyRigData rig, Color skin, Color eyes)
    {
        var tint = 0UL;
        if (BodyRigRules.Takes(rig, BodyRigTint.Skin))
            tint |= (uint) skin.ToArgb();

        if (BodyRigRules.Takes(rig, BodyRigTint.Eyes))
            tint |= (ulong) (uint) eyes.ToArgb() << 32;

        return tint;
    }

    /// <summary>Notes which part shows at each pixel, for wounds, and how high the body reaches.</summary>
    private static void KeepOwners(BodyRigVariant variant)
    {
        var canvas = variant.Canvas;
        variant.Owners = BodyRigBaker.Owners(variant.Rig, variant.Showing);
        variant.WoundParts.AddRange(variant.Baked.Masks.Keys);
        variant.PartReach = new UIBox2i?[variant.Rig.Parts.Count][];
        for (var part = 0; part < variant.PartReach.Length; part++)
        {
            variant.PartReach[part] = new UIBox2i?[BodyRigRules.Facings];
        }

        for (var i = 0; i < variant.Owners.Length; i++)
        {
            if (variant.Owners[i] is not (> 0 and var owner))
                continue;

            var (x, y) = (i % (canvas * 2), i / (canvas * 2));
            ref var reach = ref variant.PartReach[owner - 1][y / canvas * 2 + x / canvas];
            reach = BodyRigLoops.Union(reach, UIBox2i.FromDimensions(x % canvas, y % canvas, 1, 1));
        }

        var top = canvas;
        foreach (var sheet in new[] { variant.Baked.Behind, variant.Baked.Body, variant.Baked.Front })
        {
            for (var i = 0; i < variant.Owners.Length; i++)
            {
                if (sheet[i * 4 + 3] != 0 || variant.Owners[i] != 0)
                    top = Math.Min(top, i / (canvas * 2) % canvas);
            }
        }

        variant.Top = (canvas / 2f - top) / EyeManager.PixelsPerMeter + BodyOffset(variant.Rig).Y;
    }

    /// <summary>Lets go of what a body was drawn out as, which nothing reads again once it is loaded.</summary>
    private static void Discard(BodyRigBaked baked)
    {
        baked.Slices.ForEach(slice => slice.Sheets.Clear());
        baked.Masks.Clear();
        baked.Behind = Array.Empty<byte>();
        baked.Body = Array.Empty<byte>();
        baked.Front = Array.Empty<byte>();
        baked.Fire = Array.Empty<byte>();
        for (var s = 0; s < baked.Maps.Length; s++)
        {
            baked.Maps[s] = Array.Empty<byte>();
            baked.Tones[s] = null;
            // That there is one is still asked.
            if (baked.ShortMaps[s] != null)
                baked.ShortMaps[s] = Array.Empty<byte>();
        }
    }

    /// <summary>The most art of wounds kept for the frames that draw parts anew: all that a body can have, hurt both ways.</summary>
    private static readonly int MaxFrameWounds = BodyRigCaps.Raised.Redrawn * WoundTypes.Length;

    /// <summary>The art of a part's wounds, made the first time it is hurt; null if it couldn't be.</summary>
    /// <param name="drawn">The frame that draws the part anew, or null for the art it stands in.</param>
    private RSI? WoundArt(BodyRigVariant variant, BodyRigFrame? drawn, int part, int type)
    {
        return Make(drawn == null ? variant.Wounds : variant.FrameWounds, (drawn, part, type), drawn == null ? int.MaxValue : MaxFrameWounds, variant, null, "wound",
            () => GetWoundTextures()[type] is { } texture
                ? new Drawing(BodyRigVariant.WoundState(part, type), new List<byte[]> { Wound(variant, drawn, part, texture) }, new float[1])
                : null);
    }

    /// <summary>Which part shows at each pixel of a sheet, plus one, as the body stands or in a frame.</summary>
    private static byte[] OwnersIn(BodyRigVariant variant, BodyRigFrame? drawn)
    {
        if (drawn == null)
            return variant.Owners;

        if (!variant.FrameOwners.TryGetValue(drawn, out var owners))
            variant.FrameOwners[drawn] = owners = BodyRigBaker.Owners(BodyRigPose.Apply(variant.Rig, drawn), variant.Showing);

        return owners;
    }

    /// <summary>Lists a body's frames, each to be baked when it is first shown.</summary>
    private static void AddPoses(BodyRigVariant variant)
    {
        var numbers = new Dictionary<BodyRigTrigger, int>();
        foreach (var animation in variant.Rig.Animations)
        {
            // Loops are drawn with the standing body.
            if (animation.Trigger == BodyRigTrigger.Loop)
                continue;

            var number = numbers.GetValueOrDefault(animation.Trigger);
            numbers[animation.Trigger] = number + 1;
            if (animation.Trigger == BodyRigTrigger.Walk)
                number = BodyRigData.WalkOf(animation.Pose, animation.Gait);

            for (var i = 0; i < animation.Frames.Count; i++)
            {
                variant.Poses.Add(new BodyRigPosed
                {
                    Variant = variant,
                    Name = $"{variant.Name}-{variant.Poses.Count}",
                    Trigger = animation.Trigger,
                    Number = number,
                    Index = i,
                    Frame = animation.Frames[i],
                    Moves = BodyRigPose.Moves(variant.Rig, animation.Frames[i]),
                    Changes = variant.Baked.Looped.ConvertAll(looped => looped.IsChangedBy(animation.Frames[i])),
                });
            }
        }
    }

    private static List<BodyRigState> BodyStates(BodyRigBaked baked)
    {
        var states = new List<BodyRigState>
        {
            new(BodyRigVariant.BehindState, new[] { baked.Behind }),
            new(BodyRigVariant.BodyState, new[] { baked.Body }),
            new(BodyRigVariant.FrontState, new[] { baked.Front }),
        };

        foreach (var slice in baked.Slices)
        {
            for (var step = 0; step < slice.Sheets.Count; step++)
            {
                states.Add(new BodyRigState(BodyRigVariant.SliceState(slice, step), new[] { slice.Sheets[step] }));
            }
        }

        return states;
    }

    private static List<BodyRigState> MapStates(BodyRigBaked baked)
    {
        var states = new List<BodyRigState>();
        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            states.Add(new BodyRigState(BodyRigRules.WarpedSlots[s], new[] { baked.Maps[s] }));
            if (baked.ShortMaps[s] is { } shortMap)
                states.Add(new BodyRigState(BodyRigVariant.ShortState(s), new[] { shortMap }));
        }

        states.Add(new BodyRigState(BodyRigVariant.FireState, new[] { baked.Fire }));

        return states;
    }

    /// <summary>Loads what a body was drawn out as, and keeps what its cloth is made from; null if it couldn't be loaded.</summary>
    /// <param name="what">What it is, for the log.</param>
    private (RSI Body, RSI Maps, Dictionary<string, BodyRigPrint> Prints, long Bytes)? LoadBaked(string name, string what, BodyRigBaked baked, BodyRigCloth cloth)
    {
        var bodyArt = new BodyRigArt(baked.Canvas, BodyStates(baked), true);
        var mapArt = new BodyRigArt(baked.Canvas, MapStates(baked), false);
        var body = LoadRsi($"{name}-body", what, bodyArt);
        var maps = LoadRsi($"{name}-maps", what, mapArt);
        if (body == null || maps == null)
        {
            Forget(body);
            Forget(maps);
            return null;
        }

        var prints = new Dictionary<string, BodyRigPrint>(bodyArt.Prints);
        foreach (var (state, print) in mapArt.Prints)
        {
            prints[state] = print;
        }

        return (body, maps, prints, bodyArt.Bytes + mapArt.Bytes + KeepCloth(cloth, baked));
    }

    /// <summary>
    /// Loads what was drawn out as an RSI; null if it couldn't be. It is loaded outside the resource cache, which can't
    /// drop RSIs, so an evicted variant is freed once nothing draws it.
    /// </summary>
    /// <param name="what">What it is, for the log.</param>
    private RSI? LoadRsi(string name, string what, BodyRigArt art)
    {
        var path = BodyRigResources.PathFor(name);
        _resources.Store(name, art.Data);
        _resCache.OnRsiLoaded += Loaded;
        try
        {
            var resource = new RSIResource();
            resource.Load(IoCManager.Instance!, path);
            return resource.RSI;
        }
        catch (Exception e)
        {
            Log.Error($"{what} didn't load: {e.Message}");
            return null;
        }
        finally
        {
            _resCache.OnRsiLoaded -= Loaded;
            _resources.Remove(name);
        }

        // Puts every frame where its picture is, for the sprite and for clicks. The engine takes them to be one after another.
        void Loaded(RsiLoadedEventArgs args)
        {
            if (args.Path != path)
                return;

            var rsi = args.Resource.RSI;
            foreach (var (name, corners) in art.Corners)
            {
                if (!rsi.TryGetState(name, out var state) || !args.AtlasOffsets.TryGetValue(name, out var offsets))
                    continue;

                for (var f = 0; f < corners.Length; f++)
                {
                    for (var i = 0; i < Math.Min(corners[f].Length, state.Icons[f].Length); i++)
                    {
                        offsets[f][i] = corners[f][i];
                        state.Icons[f][i] = new AtlasTexture(state.Icons[f][i].SourceTexture, UIBox2.FromDimensions(corners[f][i], rsi.Size));
                    }
                }
            }
        }
    }

    /// <summary>Stores the stand-in map that displacement layers load by path before they get a body's own maps.</summary>
    private void StorePlaceholderMaps()
    {
        var sheet = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)];
        for (var i = 0; i < sheet.Length; i += 4)
        {
            sheet[i] = 128;
            sheet[i + 1] = 128;
            sheet[i + 3] = 255;
        }

        var states = new List<(string, byte[])>();
        foreach (var slot in BodyRigRules.WarpedSlots)
        {
            states.Add((slot, sheet));
        }

        _resources.Store(PlaceholderMaps, BodyRigRules.FrameSize, states, false);
    }

    /// <summary>A tiling texture cut to where a part shows, every facing taking a different part of the tile.</summary>
    private static byte[] Wound(BodyRigVariant variant, BodyRigFrame? drawn, int part, byte[] texture)
    {
        var canvas = variant.Canvas;
        var owners = OwnersIn(variant, drawn);
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            // The tile goes along with the art, or the wounds would run over a part that walks.
            var by = drawn?.Get(part)?.Pixels is { } art ? MiddleOf(art, canvas, f) - MiddleOf(variant.Rig.Parts[part].Pixels, canvas, f) : Vector2i.Zero;
            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    var at = BodyRigRules.PixelIndex(canvas, f, x, y);
                    if (owners[at / 4] != part + 1)
                        continue;

                    var tx = MathHelper.Mod(x - by.X + f * 17, WoundSize);
                    var ty = MathHelper.Mod(y - by.Y + f * 23, WoundSize);
                    var from = (ty * WoundSize + tx) * 4;
                    for (var c = 0; c < 4; c++)
                    {
                        sheet[at + c] = texture[from + c];
                    }
                }
            }
        }

        return sheet;
    }

    /// <summary>The middle of what a sheet shows in a facing, in whole pixels.</summary>
    private static Vector2i MiddleOf(byte[] sheet, int canvas, int facing)
    {
        int x = 0, y = 0, count = 0;
        for (var i = 0; i < canvas * canvas; i++)
        {
            if (sheet[BodyRigRules.PixelIndex(canvas, facing, i % canvas, i / canvas) + 3] == 0)
                continue;

            (x, y, count) = (x + i % canvas, y + i / canvas, count + 1);
        }

        return count == 0 ? Vector2i.Zero : new Vector2i((int) MathF.Round(x / (float) count), (int) MathF.Round(y / (float) count));
    }

    /// <summary>Lets go of the variant that was used least recently. False when all are worn by somebody in sight.</summary>
    /// <param name="made">One just made, which nobody wears yet.</param>
    /// <param name="body">The body it has to be of, or any for null.</param>
    private bool EvictOldest(BodyRigVariant made, string? body = null)
    {
        var used = new HashSet<BodyRigVariant> { made };
        foreach (var (uid, worn) in _worn)
        {
            if (IsInSight(uid))
                used.Add(worn.Variant);
        }

        (string, ulong, ulong)? oldest = null;
        long time = long.MaxValue;
        foreach (var (key, variant) in _variants)
        {
            if (variant.LastUsed >= time || used.Contains(variant) || body != null && variant.Key != body)
                continue;

            time = variant.LastUsed;
            oldest = key;
        }

        if (oldest is not { } evict)
            return false;

        Evict(evict);
        return true;
    }

    /// <summary>The bytes of art in the variants of a body.</summary>
    private long BytesOf(string body)
    {
        var bytes = 0L;
        foreach (var variant in _variants.Values)
        {
            if (variant.Key == body)
                bytes += variant.Bytes;
        }

        return bytes;
    }

    /// <summary>Whether the server tells this client about an entity now, or it is one of the client's own.</summary>
    private bool IsInSight(EntityUid uid)
    {
        return TryComp(uid, out MetaDataComponent? meta) && (meta.Flags & MetaDataFlags.Detached) == 0;
    }

    /// <summary>Lets go of all variants of a body, or of every body.</summary>
    private void EvictAll(string? body = null)
    {
        foreach (var key in _variants.Keys)
        {
            if (body == null || key.Key == body)
                Evict(key);
        }
    }

    private void Evict((string, ulong, ulong) key)
    {
        if (!_variants.Remove(key, out var variant))
            return;

        variant.Evicted = true;
        _variantBytes -= variant.Bytes;
        Forget(variant.Body);
        Forget(variant.Maps);
        DropCloth(variant.Cloth);
        DropMasks(variant);
        DropOrgans(variant);
        Drop(variant.FrameWounds);
        Drop(variant.Wounds);
        foreach (var cut in variant.Cuts.Values)
        {
            Forget(cut?.Body);
        }

        variant.Cuts.Clear();
        foreach (var posed in variant.Poses)
        {
            DropPose(posed);
        }
    }

    /// <summary>Lets go of an RSI's click maps, which would keep it.</summary>
    private void Forget(RSI? rsi)
    {
        if (rsi != null && _clickMaps is ClickMapManager clickMaps)
            clickMaps.Forget(rsi);
    }

    private void RefreshWearers(string key)
    {
        // Those on paused maps too, as nothing else has them drawn again.
        var query = AllEntityQuery<HumanoidAppearanceComponent>();
        while (query.MoveNext(out var uid, out var humanoid))
        {
            if (humanoid.BodyRig == key)
                Refresh(uid);
        }
    }
}

/// <summary>A custom body baked for one set of attached parts, as RSIs a sprite can draw.</summary>
public sealed class BodyRigVariant
{
    public const string BehindState = "behind";
    public const string BodyState = "body";
    public const string FrontState = "front";

    /// <summary>The map of the flames, among those of clothing.</summary>
    public const string FireState = "fire";

    public static string WoundState(int part, int type)
    {
        return $"wound-{part}-{type}";
    }

    /// <summary>What a run of parts over a depth's composite shows in a step of what loops in it; 0 for rest.</summary>
    public static string SliceState(BodyRigSlice slice, int step)
    {
        return $"{slice.Depth}-{slice.Index}-{step}";
    }

    /// <summary>The map of a warped slot for garments too short to wrap around parts.</summary>
    public static string ShortState(int slot)
    {
        return $"{BodyRigRules.WarpedSlots[slot]}-short";
    }

    public string Name = "";
    public string Key = "";
    public ulong Present;
    public BodyRigData Rig = default!;
    public BodyRigBaked Baked = default!;
    public RSI Body = default!;
    public RSI Maps = default!;

    /// <summary>What the states of both show, for its frames to share those that are the same.</summary>
    public Dictionary<string, BodyRigPrint> Prints = new();

    /// <summary>What its frames need for what those in sight wear on it.</summary>
    public BodyRigDrawn Worn = BodyRigDrawn.Body;

    /// <summary>About how much a frame of it takes, by the last one made; 0 before.</summary>
    public long FrameBytes;

    /// <summary>The parts that show wounds of their own.</summary>
    public readonly List<int> WoundParts = new();

    /// <summary>Per pixel of a sheet, the part that shows there plus one; 0 for none.</summary>
    public byte[] Owners = Array.Empty<byte>();

    /// <summary>What shows of each part as the body stands, by facing.</summary>
    public UIBox2i?[][] PartReach = Array.Empty<UIBox2i?[]>();

    /// <summary>The steps of looping parts that stick out of the canvas in a frame, cut there, by the place of the part among those that loop. Null for one that couldn't be made.</summary>
    public readonly Dictionary<(BodyRigPosed Posed, int Looped, int Step), BodyRigPosed?> Cuts = new();

    /// <summary>Its looping parts as they are where nothing of them shows, once that was asked for.</summary>
    public readonly Dictionary<int, BodyRigPosed> Nothing = new();

    private byte[]? _blank;

    /// <summary>A sheet with nothing on it.</summary>
    public byte[] Blank => _blank ??= new byte[BodyRigRules.SheetBytes(Rig.Canvas)];

    /// <summary>The same in the frames that draw a part anew on which wounds or the like were shown.</summary>
    public readonly Dictionary<BodyRigFrame, byte[]> FrameOwners = new();

    /// <summary>The art of the wounds that were shown, by part and type; null where it couldn't be made.</summary>
    public readonly Dictionary<(BodyRigFrame? Drawn, int Part, int Type), (RSI? Art, long Bytes)> Wounds = new();

    /// <summary>The same in the frames that draw the part anew.</summary>
    public readonly Dictionary<(BodyRigFrame? Drawn, int Part, int Type), (RSI? Art, long Bytes)> FrameWounds = new();

    /// <summary>The anatomy drawn out for it.</summary>
    public readonly Dictionary<BodyRigOrganKey, RSI?> Organs = new();

    /// <summary>Where its anatomy sits.</summary>
    public readonly Dictionary<BodyRigAnchorSlot, BodyRigAnchor> Anchors = new();

    /// <summary>How far above its wearer's position the body reaches, in metres.</summary>
    public float Top;

    /// <summary>What the parts over items hide of them, by facing, order, part, frame and the steps of the loops over them, and the masks made of that.</summary>
    public readonly Dictionary<(int Facing, BodyRigOrder Order, int Beside, BodyRigPosed? Posed, string Steps), byte[]?> Covers = new();

    /// <summary>The covers that differ, by their hash.</summary>
    public readonly Dictionary<int, List<byte[]>> Shapes = new();

    public readonly Dictionary<BodyRigMaskKey, OwnedTexture> Masks = new();

    /// <summary>Which looping parts have something over an item, by facing, its order and the part it is beside.</summary>
    public readonly Dictionary<(int Facing, BodyRigOrder Order, int Beside), List<int>> LoopsOver = new();

    /// <summary>What is wrapped around its parts.</summary>
    public readonly BodyRigCloth Cloth = new();

    /// <summary>The size of its art.</summary>
    public long Bytes;

    /// <summary>Whether it was let go of. Whoever still wears it, as nobody in sight did, has it made again.</summary>
    public bool Evicted;

    /// <summary>The size of the art of its frames that are baked.</summary>
    public long PoseBytes;

    private List<BodyRigNode>? _nodes;

    /// <summary>What the ways between its poses go by.</summary>
    public List<BodyRigNode> Nodes => _nodes ??= Rig.Nodes();

    /// <summary>The frames of its animations, one animation after another.</summary>
    public readonly List<BodyRigPosed> Poses = new();

    // WOLFGATE(RaceProtogen) START: worked out once for each frame
    /// <summary>The outline of its visor in each frame it was shown in, over parts in the color of the eyes or not.</summary>
    public readonly Dictionary<(BodyRigFrame? Frame, bool OverEyes), RaceProtogen.WGVisorCut?> Visors = new();
    // WOLFGATE END

    public long LastUsed;

    public int Canvas => Rig.Canvas;

    private bool[]? _showing;

    /// <summary>The parts that show.</summary>
    public bool[] Showing => _showing ??= BodyRigRules.Showing(Rig, Present);
}
