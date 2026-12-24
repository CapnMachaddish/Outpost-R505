using System.Diagnostics.CodeAnalysis;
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

        _resources = BodyRigResources.For(_resManager);
        StorePlaceholderMaps();
        SubscribeNetworkEvent<BodyRigArtEvent>(OnArt);
        InitializeSprite();
        InitializeClothing();
        InitializeMotion();
        InitializeTalk();
        InitializeLibrary();
        InitializeSevered();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ShutdownTalk();

        // Click maps are kept for the whole run of the game, and would keep the bodies of this server with them.
        EvictAll();
        foreach (var look in _severedArt.Values)
        {
            Forget(look.Art);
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

        Keep(hash, rig.Clone());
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

        if (!_requested.ContainsKey(key))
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

    /// <summary>Files a body under its hash, or a part among those. False for one that is neither.</summary>
    private bool Keep(string hash, BodyRigData rig)
    {
        var limits = BodyRigRules.Limits.Widest;
        if (BodyRigRules.Validate(rig, limits) == null)
        {
            _bodies[hash] = rig;
            return true;
        }

        if (BodyRigRules.Validate(rig, limits with { Loose = true }) != null)
            return false;

        _bodies[hash] = null;
        _loose[hash] = rig;
        return true;
    }

    /// <summary>Lets go of bodies and parts that were only looked at; they are asked for again when needed.</summary>
    public void Drop(IEnumerable<string> hashes)
    {
        var gone = new HashSet<string>(hashes);
        foreach (var (key, _, _) in _variants.Keys)
        {
            gone.Remove(key);
        }

        foreach (var hash in gone)
        {
            _bodies.Remove(hash);
            _loose.Remove(hash);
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

        _bakedPose = false;
        _poseFull = false;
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
            _bodies[ev.Hash] = null;
            _loose.Remove(ev.Hash);
            EvictAll(ev.Hash);
            BodyMissing?.Invoke(ev.Hash);
            RefreshWearers(ev.Hash);
            RefreshSevered(ev.Hash);
            return;
        }

        if (!asked)
            return;

        if (BodyRigCodec.Decode(ev.Data, BodyRigPixels.Read) is not { } rig || !Keep(ev.Hash, rig))
        {
            _bodies[ev.Hash] = null;
            Log.Error($"Custom body {ev.Hash} didn't decode.");
            BodyMissing?.Invoke(ev.Hash);
            return;
        }

        BodyLoaded?.Invoke(ev.Hash);
        RefreshWearers(ev.Hash);
        RefreshSevered(ev.Hash);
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

        (made.Body, made.Maps, made.Bytes) = art;
        variant = made;

        // Nothing reads what was drawn again.
        KeepOwners(variant);
        Discard(baked);
        AddPoses(variant);
        _variants[(key, present, tint)] = variant;
        _variantBytes += variant.Bytes;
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
        variant.Owners = new byte[BodyRigRules.SheetBytes(canvas) / 4];
        foreach (var (part, mask) in variant.Baked.Masks)
        {
            variant.WoundParts.Add(part);
            for (var i = 0; i < variant.Owners.Length; i++)
            {
                if (mask[i * 4 + 3] != 0)
                    variant.Owners[i] = (byte) (part + 1);
            }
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

    /// <summary>The art of a part's wounds, made the first time it is hurt; null if it couldn't be.</summary>
    private RSI? WoundArt(BodyRigVariant variant, int part, int type)
    {
        if (variant.Wounds.TryGetValue((part, type), out var known))
            return known;

        if (GetWoundTextures()[type] is not { } texture)
            return variant.Wounds[(part, type)] = null;

        var state = BodyRigVariant.WoundState(part, type);
        var name = $"{variant.Name}-{state}";
        _resources.Store(name, variant.Canvas, new List<(string, byte[])> { (state, Wound(variant, part, texture)) }, true);
        return variant.Wounds[(part, type)] = LoadRsi(name, $"The wounds of custom body {variant.Key}");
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
            for (var i = 0; i < animation.Frames.Count; i++)
            {
                variant.Poses.Add(new BodyRigPosed
                {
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

    private static List<(string, byte[])> BodyStates(BodyRigBaked baked)
    {
        var states = new List<(string, byte[])>
        {
            (BodyRigVariant.BehindState, baked.Behind),
            (BodyRigVariant.BodyState, baked.Body),
            (BodyRigVariant.FrontState, baked.Front),
        };

        foreach (var slice in baked.Slices)
        {
            for (var step = 0; step < slice.Sheets.Count; step++)
            {
                states.Add((BodyRigVariant.SliceState(slice, step), slice.Sheets[step]));
            }
        }

        return states;
    }

    private static List<(string, byte[])> MapStates(BodyRigBaked baked)
    {
        var states = new List<(string, byte[])>();
        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            states.Add((BodyRigRules.WarpedSlots[s], baked.Maps[s]));
            if (baked.ShortMaps[s] is { } shortMap)
                states.Add((BodyRigVariant.ShortState(s), shortMap));
        }

        states.Add((BodyRigVariant.FireState, baked.Fire));

        return states;
    }

    /// <summary>Loads what a body was drawn out as, and keeps what its cloth is made from; null if it couldn't be loaded.</summary>
    /// <param name="what">What it is, for the log.</param>
    private (RSI Body, RSI Maps, long Bytes)? LoadBaked(string name, string what, BodyRigBaked baked, BodyRigCloth cloth)
    {
        var bodyStates = BodyStates(baked);
        var mapStates = MapStates(baked);
        _resources.Store($"{name}-body", baked.Canvas, bodyStates, true);
        _resources.Store($"{name}-maps", baked.Canvas, mapStates, false);
        var body = LoadRsi($"{name}-body", what);
        var maps = LoadRsi($"{name}-maps", what);
        if (body == null || maps == null)
        {
            Forget(body);
            Forget(maps);
            return null;
        }

        return (body, maps, (long) (bodyStates.Count + mapStates.Count) * BodyRigRules.SheetBytes(baked.Canvas) + KeepCloth(cloth, baked));
    }

    /// <summary>
    /// Loads a stored RSI and lets go of its files; null if it couldn't be loaded. It is loaded outside the resource
    /// cache, which can't drop RSIs, so an evicted variant is freed once nothing draws it.
    /// </summary>
    /// <param name="what">What it is, for the log.</param>
    private RSI? LoadRsi(string name, string what)
    {
        try
        {
            var resource = new RSIResource();
            resource.Load(IoCManager.Instance!, BodyRigResources.PathFor(name));
            return resource.RSI;
        }
        catch (Exception e)
        {
            Log.Error($"{what} didn't load: {e.Message}");
            return null;
        }
        finally
        {
            _resources.Remove(name);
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
    private static byte[] Wound(BodyRigVariant variant, int part, byte[] texture)
    {
        var canvas = variant.Canvas;
        var sheet = new byte[BodyRigRules.SheetBytes(canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    var at = BodyRigRules.PixelIndex(canvas, f, x, y);
                    if (variant.Owners[at / 4] != part + 1)
                        continue;

                    var tx = (x + f * 17) % WoundSize;
                    var ty = (y + f * 23) % WoundSize;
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

    /// <summary>Lets go of the variant that was used least recently. False when all are worn by somebody in sight.</summary>
    /// <param name="made">One just made, which nobody wears yet.</param>
    private bool EvictOldest(BodyRigVariant made)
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
            if (variant.LastUsed >= time || used.Contains(variant))
                continue;

            time = variant.LastUsed;
            oldest = key;
        }

        if (oldest is not { } evict)
            return false;

        Evict(evict);
        return true;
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
        DropOrgans(variant);
        foreach (var wound in variant.Wounds.Values)
        {
            Forget(wound);
        }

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

    /// <summary>The parts that show wounds of their own.</summary>
    public readonly List<int> WoundParts = new();

    /// <summary>Per pixel of a sheet, the part that shows there plus one; 0 for none.</summary>
    public byte[] Owners = Array.Empty<byte>();

    /// <summary>The art of the wounds that were shown, by part and type; null where it couldn't be made.</summary>
    public readonly Dictionary<(int Part, int Type), RSI?> Wounds = new();

    /// <summary>The anatomy drawn out for it.</summary>
    public readonly Dictionary<BodyRigOrganKey, RSI?> Organs = new();

    /// <summary>Where its anatomy sits.</summary>
    public readonly Dictionary<BodyRigAnchorSlot, BodyRigAnchor> Anchors = new();

    /// <summary>How far above its wearer's position the body reaches, in metres.</summary>
    public float Top;

    /// <summary>What is wrapped around its parts.</summary>
    public readonly BodyRigCloth Cloth = new();

    /// <summary>The size of its art.</summary>
    public long Bytes;

    /// <summary>Whether it was let go of. Whoever still wears it, as nobody in sight did, has it made again.</summary>
    public bool Evicted;

    /// <summary>The frames of its animations, one animation after another.</summary>
    public readonly List<BodyRigPosed> Poses = new();

    // WOLFGATE(RaceProtogen) START: worked out once for each frame
    /// <summary>The outline of its visor in each frame it was shown in, over parts in the color of the eyes or not.</summary>
    public readonly Dictionary<(BodyRigFrame? Frame, bool OverEyes), RaceProtogen.WGVisorCut?> Visors = new();
    // WOLFGATE END

    public long LastUsed;

    public int Canvas => Rig.Canvas;
}
