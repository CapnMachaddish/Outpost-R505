using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Linq;
using Content.Client.Atmos.EntitySystems;
using Content.Client.Clothing;
using Content.Client.Damage;
using Content.Client.Hands.Systems;
using Content.Client.Humanoid;
using Content.Client.Inventory;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Wolfmed.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

// The body's layers on a humanoid sprite: the species' own body, its markings and the overlays drawn on it are
// hidden, and the baked composites take their place. Rigid clothing, hair and held items sit at the body's anchors,
// which differ by facing, so their offsets follow the facing shown.
public sealed partial class BodyRigSystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private DamageVisualsSystem _damageVisuals = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private ClientClothingSystem _clothing = default!;
    [Dependency] private HandsSystem _handVisuals = default!;
    [Dependency] private MarkingManager _markings = default!;

    public const string BehindKey = "wg-body-rig-behind";
    public const string BodyKey = "wg-body-rig-body";
    public const string FrontKey = "wg-body-rig-front";

    /// <summary>Alpha of a wound overlay at each tier above none.</summary>
    private static readonly float[] WoundAlpha = { 0.45f, 0.75f, 1f };

    /// <summary>Keeps a turned layer's edge from drawing the next frame in its sheet.</summary>
    private const string InsetShader = "WGBodyRigInset";

    /// <summary>The wound type drawn in the wearer's blood colour; burns keep the colours they are drawn in.</summary>
    private const int BruteType = 0;

    /// <summary>Layers every custom body hides when the sprite has them.</summary>
    private static readonly List<object> HiddenKeys = BuildHiddenKeys();

    /// <summary>What places the item being placed; kept so that none is made for each item and frame.</summary>
    private readonly List<BodyRigAnchor?> _anchors = new();

    private readonly Dictionary<EntityUid, Worn> _worn = new();

    /// <summary>How a layer is drawn without its anchor.</summary>
    private readonly record struct Rest(Vector2 Offset, Angle Rotation, Vector2 Scale)
    {
        public static Rest Of(SpriteComponent.Layer layer)
        {
            return new Rest(layer.Offset, layer.Rotation, layer.Scale);
        }
    }

    /// <summary>A humanoid drawn with a custom body.</summary>
    private sealed class Worn
    {
        public BodyRigVariant Variant = default!;
        public int Facing;

        /// <summary>Layers placed at an anchor: how they are without it, and the anchor.</summary>
        public readonly Dictionary<string, (Rest Base, BodyRigAnchor Anchor)> Anchored = new();

        /// <summary>Garment layers keyed by the layer name used by the humanoid renderer.</summary>
        public Dictionary<string, BodyRigAnchorSlot> Underwear = new();

        /// <summary>Layers of anatomy, each with the art it was given.</summary>
        public readonly Dictionary<string, Organ> Anatomy = new();

        /// <summary>Layers this body hides beyond <see cref="HiddenKeys"/>: species markings, and slots anchored hidden.</summary>
        public readonly HashSet<string> Hidden = new();

        /// <summary>
        /// Layers their anchor hides in the facing or the frame shown, made to copy to shaders, which isn't drawn. Other
        /// systems hide and show the same layers as they please, so their visibility is left alone.
        /// </summary>
        public readonly Dictionary<string, SpriteComponent.CopyToShaderParameters> Veiled = new();

        /// <summary>All layers of the sprite when <see cref="Covered"/> was last looked up.</summary>
        public readonly List<ISpriteLayer> Layers = new();

        /// <summary>Those of them that are under <see cref="HiddenKeys"/>.</summary>
        public readonly List<int> Covered = new();

        /// <summary>Hands whose part wasn't known when what they hold was drawn, and the frames it is still looked for.</summary>
        public readonly HashSet<string> Unplaced = new();

        public int UnplacedFrames;

        /// <summary>Layers of wounds, each with the part it is on and whether it shows where that is drawn over clothing, or where it isn't.</summary>
        public readonly Dictionary<string, (int Part, bool Front)> Wounds = new();

        /// <summary>Layers refitted to the body. What they are clicked by is where a human has them, so it isn't asked.</summary>
        public readonly HashSet<ISpriteLayer> Refitted = new();

        /// <summary>Layers that mark where gear worn on mounts is drawn, keyed by the mount's slot, each with the mount's part.</summary>
        public readonly Dictionary<string, int> Bookmarks = new();

        /// <summary>Layers of gear worn on mounts, each shown in the facings that draw the part at its depth.</summary>
        public readonly Dictionary<string, (int Part, BodyRigDepth Depth, bool Hidden)> Gear = new();

        /// <summary>The displacement layers of what is refitted to the body, each with its map.</summary>
        public readonly Dictionary<string, Warp> Warped = new();

        /// <summary>The refitted layers of flames: how they are without it.</summary>
        public readonly Dictionary<Enum, (Vector2 Scale, Vector2 Offset)> Flames = new();

        /// <summary>The frame shown, or null while the body stands.</summary>
        public BodyRigPosed? Posed;

        /// <summary>Where the animation is, and how long the frame there has shown, in seconds.</summary>
        public int Step;

        public float Elapsed;

        /// <summary>The runs of parts over the composites, each with its layer.</summary>
        public readonly List<(BodyRigSlice Slice, string Key)> Slices = new();

        /// <summary>How long each of the body's loops has played, in milliseconds; <see cref="Resting"/> for one that doesn't.</summary>
        public float[] LoopTimes = Array.Empty<float>();

        /// <summary>The step each looping part shows, 0 at rest.</summary>
        public int[] Steps = Array.Empty<int>();

        /// <summary>What other systems do to layers of theirs on a looping part when its step or its place changes.</summary>
        public readonly Dictionary<string, (int Looped, Action<BodyRigStep> Change)> LoopFollowers = new();

        /// <summary>What other systems do to layers of theirs when the frame changes.</summary>
        public readonly Dictionary<string, Action<BodyRigPosed?>> Followers = new();
    }

    private static List<object> BuildHiddenKeys()
    {
        var keys = new List<object>();
        var groups = new[] { "Brute", "Burn" };
        foreach (var layer in Enum.GetValues<HumanoidVisualLayers>())
        {
            if (!BodyRigRules.HidesLayer(layer))
                continue;

            keys.Add(layer);
            keys.Add($"{layer}trackDamage");
            keys.Add($"WolfmedDegradation{layer}");
            keys.Add($"WolfmedTreatment{layer}");
            keys.Add($"WolfmedRot{layer}");
            keys.Add($"WolfmedWound{layer}");
            foreach (var group in groups)
            {
                keys.Add($"{layer}{group}");
                keys.Add($"WolfmedDetached{layer}{group}");
            }
        }

        foreach (var layer in Enum.GetValues<GenitalVisualLayers>())
        {
            keys.Add(layer);
        }

        foreach (var site in Enum.GetValues<WolfmedArterySite>())
        {
            foreach (var kind in new[] { "Stump", "StumpBone", "StumpBleed", "Artery" })
            {
                keys.Add($"Wolfmed{kind}{site}");
            }
        }

        keys.Add("clownedon");
        return keys;
    }

    private void InitializeSprite()
    {
        SubscribeLocalEvent<BodyRigWoundsComponent, AfterAutoHandleStateEvent>(OnWoundsState);
    }

    /// <summary>Whether a humanoid is drawn with a custom body now.</summary>
    public bool IsWorn(EntityUid uid)
    {
        return _worn.ContainsKey(uid);
    }

    /// <summary>The baked body a humanoid is drawn with now; false while it is drawn as its species.</summary>
    public bool TryGetWorn(EntityUid uid, [NotNullWhen(true)] out BodyRigVariant? variant)
    {
        variant = _worn.TryGetValue(uid, out var worn) ? worn.Variant : null;
        return variant != null;
    }

    /// <summary>
    /// Places another system's layer at one of the body's anchors from now on, following the facing, as hair is.
    /// False when the humanoid wears no custom body or the body has no such anchor.
    /// </summary>
    public bool AnchorLayer(EntityUid uid, string key, BodyRigAnchorSlot slot)
    {
        if (!_worn.TryGetValue(uid, out var worn) || AnchorOf(worn.Variant.Rig, slot) is not { } anchor
            || !TryComp<SpriteComponent>(uid, out var sprite))
            return false;

        Anchor((uid, sprite), worn, key, anchor);
        return true;
    }

    /// <summary>Stops placing a layer at an anchor, for a layer that is being taken off.</summary>
    public void ReleaseLayer(EntityUid uid, string key)
    {
        if (!_worn.TryGetValue(uid, out var worn))
            return;

        worn.Followers.Remove(key);
        worn.LoopFollowers.Remove(key);
        if (worn.Anchored.Remove(key))
            worn.Hidden.Remove(key);
    }

    /// <summary>Whether a layer of a humanoid's sprite is refitted to its custom body, and so isn't drawn where its art has it.</summary>
    public bool IsRefitted(EntityUid uid, ISpriteLayer layer)
    {
        return _worn.TryGetValue(uid, out var worn) && worn.Refitted.Contains(layer);
    }

    /// <summary>How far above its position a sprite reaches, for what is drawn over it; a canvas is larger than the body on it.</summary>
    public float TopOf(Entity<SpriteComponent> ent)
    {
        return _worn.TryGetValue(ent, out var worn)
            ? worn.Variant.Top * Math.Abs(ent.Comp.Scale.Y)
            : _sprite.GetLocalBounds(ent).Height / 2f;
    }

    /// <summary>
    /// Makes a doll that wears a body show one facing. A SpriteView's own direction override isn't visible to
    /// systems, so the anchors would otherwise stay facing south. A <see cref="BodyRigSpriteView"/> sees to it itself.
    /// </summary>
    public void SetFacing(EntityUid uid, Direction direction)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || humanoid.BodyRig == null
            || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        sprite.EnableDirectionOverride = true;
        sprite.DirectionOverride = direction;
    }

    /// <summary>Redraws a humanoid's body, after its data arrived or its parts changed.</summary>
    public void Refresh(EntityUid uid)
    {
        EntityManager.System<HumanoidAppearanceSystem>().RefreshMarkings(uid);
    }

    /// <summary>
    /// Puts a humanoid's custom body on its sprite, or takes it off. Runs after every rebuild of its base layers
    /// and markings (HumanoidAppearanceSystem.UpdateSprite).
    /// </summary>
    public void Apply(EntityUid uid, HumanoidAppearanceComponent humanoid, SpriteComponent spriteComp)
    {
        var sprite = new Entity<SpriteComponent?>(uid, spriteComp);
        var drawn = _worn.GetValueOrDefault(uid)?.Variant.Key;
        if (humanoid.BodyRig is { } wanted
            && (drawn == null || drawn == wanted)
            && MustWait(uid, wanted, humanoid.BodyRigPresent, humanoid.SkinColor, humanoid.EyeColor))
        {
            return;
        }

        RemoveLayers(sprite);
        _worn.Remove(uid, out var old);
        if (old != null)
            RestOverlays(sprite, old);

        if (humanoid.BodyRig is not { } key || !TryGetVariant(key, humanoid.BodyRigPresent, humanoid.SkinColor, humanoid.EyeColor, out var variant))
        {
            if (old != null)
            {
                RefreshClothing(uid);
                ShowOverlays(uid);
            }

            return;
        }

        // A preview can receive its rig after the profile's sprite was already scaled.
        if (IsClientSide(uid))
        {
            var scale = CharacterScale.Clamp(humanoid.Width, humanoid.Height, BodyRigSize.Snapshot(variant.Rig).Frame);
            _sprite.SetScale(sprite, new Vector2(scale.Width, scale.Height));
        }

        var worn = new Worn
        {
            Variant = variant,
            Facing = Facing(uid, spriteComp),
            Step = old?.Step ?? 0,
            Elapsed = old?.Elapsed ?? 0,
            Underwear = UnderwearOf(humanoid),
        };
        _worn[uid] = worn;
        // Losing a limb doesn't start the loops over.
        if (old?.Variant.Key == key)
        {
            worn.Steps = old.Steps;
            worn.LoopTimes = old.LoopTimes;
        }
        else
        {
            worn.Steps = new int[variant.Baked.Looped.Count];
            worn.LoopTimes = new float[variant.Rig.Count(BodyRigTrigger.Loop)];
            Array.Fill(worn.LoopTimes, Resting);
        }

        var offset = BodyOffset(variant.Rig);

        // Flames behind a body are behind all of it.
        var bottom = _sprite.LayerMapTryGet(sprite, FireUnderlayVisualLayers.Underlay, out var underlay, false) ? underlay + 1 : 0;
        var behind = _sprite.AddRsiLayer(sprite, BodyRigVariant.BehindState, variant.Body, bottom);
        _sprite.LayerMapSet(sprite, BehindKey, behind);
        _sprite.LayerSetOffset(sprite, behind, offset);

        int? bodyIndex = _sprite.LayerMapTryGet(sprite, "jumpsuit", out var jumpsuit, false) ? jumpsuit : null;
        // Underwear shown on the body goes over it. All that is between its layers and the jumpsuit is hidden.
        if (UnderwearIndex(sprite) is { } underwear && (bodyIndex == null || underwear < bodyIndex))
            bodyIndex = underwear;

        var body = _sprite.AddRsiLayer(sprite, BodyRigVariant.BodyState, variant.Body, bodyIndex);
        _sprite.LayerMapSet(sprite, BodyKey, body);
        _sprite.LayerSetOffset(sprite, body, offset);

        // Clothing is inserted after the layer named like its slot: gear on mounts goes over clothing and under the front.
        var frontIndex = FrontIndex(sprite);
        foreach (var mount in _mounts.MountsOf(variant.Rig))
        {
            var bookmark = _sprite.AddLayer(sprite, new PrototypeLayerData { Visible = false }, frontIndex);
            if (frontIndex != null)
                frontIndex++;

            _sprite.LayerMapSet(sprite, mount.Slot, bookmark);
            worn.Bookmarks[mount.Slot] = mount.Part;
        }

        var front = _sprite.AddRsiLayer(sprite, BodyRigVariant.FrontState, variant.Body, frontIndex);
        _sprite.LayerMapSet(sprite, FrontKey, front);
        _sprite.LayerSetOffset(sprite, front, offset);
        AddSlices(sprite, worn);

        // Species markings go with the species' body, except hair and beards, which sit at the hair anchor, and
        // underwear the player has shown.
        var hair = new HashSet<string>();
        foreach (var category in new[] { MarkingCategories.Hair, MarkingCategories.FacialHair })
        {
            if (!humanoid.MarkingSet.Markings.TryGetValue(category, out var list))
                continue;

            foreach (var marking in list)
            {
                if (!_markings.TryGetMarking(marking, out var prototype))
                    continue;

                foreach (var markingSprite in prototype.Sprites)
                {
                    if (markingSprite is SpriteSpecifier.Rsi rsi)
                        hair.Add($"{prototype.ID}-{rsi.RsiState}");
                }
            }
        }

        foreach (var layer in humanoid.ClientMarkingLayers)
        {
            if (!hair.Contains(layer) && !worn.Underwear.ContainsKey(layer))
                worn.Hidden.Add(layer);
        }

        FitUnderwear(sprite, worn, humanoid);

        if (AnchorOf(variant.Rig, BodyRigAnchorSlot.Hair) is { } hairAnchor)
        {
            foreach (var layer in hair)
            {
                Anchor(sprite, worn, layer, hairAnchor);
            }
        }

        UpdateWounds(uid, worn);
        UpdateWorn(uid, worn, true);
        ReshowAnatomy(sprite, old, worn);
        PlaceOverlays(sprite, worn);
        if (old == null || old.Variant != variant || worn.Bookmarks.Count > 0)
            RefreshClothing(uid);
        else
            KeepPlaced(sprite, old, worn);
    }

    /// <summary>Clothing and held items that aren't drawn again stay at the anchors they were given before.</summary>
    private void KeepPlaced(Entity<SpriteComponent?> sprite, Worn old, Worn worn)
    {
        foreach (var (key, warp) in old.Warped)
        {
            worn.Warped[key] = warp;
            SetMap(sprite, worn, key, warp);
        }

        foreach (var (key, veil) in old.Veiled)
        {
            worn.Veiled.TryAdd(key, veil);
        }

        worn.Refitted.UnionWith(old.Refitted);
        worn.Unplaced.UnionWith(old.Unplaced);
        worn.UnplacedFrames = old.UnplacedFrames;

        foreach (var (key, (origin, anchor)) in old.Anchored)
        {
            if (!worn.Anchored.ContainsKey(key) && _sprite.LayerMapTryGet(sprite, key, out _, false))
                PlaceAt(sprite, worn, key, anchor, origin);
        }
    }

    /// <summary>
    /// Where what draws over clothing goes: under the restraints, as on a human, but over every layer of clothing, hair
    /// and tail the species draws, as some species put the restraints under their clothing. Null for the top.
    /// </summary>
    private int? FrontIndex(Entity<SpriteComponent?> sprite)
    {
        int? at = _sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.Handcuffs, out var cuffs, false) ? cuffs : null;
        foreach (var key in CoveredKeys)
        {
            var found = key is Enum layer
                ? _sprite.LayerMapTryGet(sprite, layer, out var index, false)
                : _sprite.LayerMapTryGet(sprite, (string) key, out index, false);

            if (found && at != null && index >= at)
                at = index + 1;
        }

        // What is worn in those slots is drawn on layers of its own just over the slot's.
        if (at != null && TryComp<InventorySlotsComponent>(sprite, out var slots))
        {
            foreach (var (slot, keys) in slots.VisualLayerKeys)
            {
                if (Array.IndexOf(CoveredKeys, slot) < 0)
                    continue;

                foreach (var key in keys)
                {
                    if (_sprite.LayerMapTryGet(sprite, key, out var index, false) && index >= at)
                        at = index + 1;
                }
            }
        }

        return at;
    }

    /// <summary>The layers a human draws under the restraints that a custom body's front goes over.</summary>
    private static readonly object[] CoveredKeys =
    {
        "jumpsuit", "outerClothing", "gloves", "shoes", "ears", "eyes", "id", "belt", "back", "neck", "neck2", "neck3",
        "balaclava", "mask", "head", "helmetcover", "helmetattachment", "pocket1", "pocket2",
        HumanoidVisualLayers.Hair, HumanoidVisualLayers.FacialHair, HumanoidVisualLayers.HeadSide,
        HumanoidVisualLayers.HeadTop, HumanoidVisualLayers.Tail, HumanoidVisualLayers.TailOversuit,
    };

    /// <summary>Where the baked layers go so the human frame's centre is the entity's position.</summary>
    public static Vector2 BodyOffset(BodyRigData rig)
    {
        var half = rig.Canvas / 2f;
        var right = half - rig.FrameX - BodyRigRules.FrameSize / 2f;
        var down = half - rig.FrameY - BodyRigRules.FrameSize / 2f;
        return new Vector2(right, -down) / EyeManager.PixelsPerMeter;
    }

    private void RemoveLayers(Entity<SpriteComponent?> sprite)
    {
        _sprite.RemoveLayer(sprite, BehindKey, false);
        _sprite.RemoveLayer(sprite, BodyKey, false);
        _sprite.RemoveLayer(sprite, FrontKey, false);
        if (_worn.TryGetValue(sprite.Owner, out var worn))
        {
            foreach (var (_, slice) in worn.Slices)
            {
                _sprite.RemoveLayer(sprite, slice, false);
            }

            foreach (var wound in worn.Wounds.Keys)
            {
                _sprite.RemoveLayer(sprite, wound, false);
            }

            foreach (var bookmark in worn.Bookmarks.Keys)
            {
                _sprite.RemoveLayer(sprite, bookmark, false);
            }

            foreach (var key in worn.Anatomy.Keys)
            {
                _sprite.RemoveLayer(sprite, FrontOf(key), false);
            }

            UnfitFire(sprite, worn);
        }
    }

    /// <summary>Has what draws on the species' body show it again: wounds, dressings and the like, which were hidden.</summary>
    private void ShowOverlays(EntityUid uid)
    {
        _damageVisuals.WgRefresh(uid);
        if (TryComp<AppearanceComponent>(uid, out var appearance))
            _appearance.QueueUpdate(uid, appearance);
    }

    private void RefreshClothing(EntityUid uid)
    {
        if (TryComp<InventoryComponent>(uid, out var inventory))
            _clothing.InitClothing(uid, inventory);

        _handVisuals.WgRefreshHands(uid);
    }

    /// <summary>Places a layer at an anchor from now on, remembering where it was.</summary>
    private void Anchor(Entity<SpriteComponent?> sprite, Worn worn, string key, BodyRigAnchor anchor)
    {
        if (!_sprite.LayerMapTryGet(sprite, key, out var index, false) || sprite.Comp![index] is not SpriteComponent.Layer layer)
            return;

        PlaceAt(sprite, worn, key, anchor, worn.Anchored.TryGetValue(key, out var known) ? known.Base : Rest.Of(layer));
    }

    private void PlaceAt(Entity<SpriteComponent?> sprite, Worn worn, string key, BodyRigAnchor anchor, Rest origin)
    {
        worn.Anchored[key] = (origin, anchor);
        if (anchor.Hidden && !BodyRigRules.MustShow(anchor.Slot))
            worn.Hidden.Add(key);

        if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
            Place(sprite, worn, key, index, anchor, origin);
    }

    /// <summary>
    /// The anchor of a slot or a part, with one that moves nothing made up for a body that has animations: what is
    /// worn there still moves with the part it is on.
    /// </summary>
    private static BodyRigAnchor? AnchorOf(BodyRigData rig, BodyRigAnchorSlot slot, int part = -1)
    {
        return rig.GetAnchor(slot, part) ?? (rig.Animations.Count > 0 ? new BodyRigAnchor { Slot = slot, Part = part } : null);
    }

    /// <summary>Puts a layer where its anchor, the frame shown and the loops that play on its part have it in the facing shown.</summary>
    private void Place(Entity<SpriteComponent?> sprite, Worn worn, string key, int index, BodyRigAnchor anchor, Rest origin)
    {
        var carrier = BodyRigPose.Carrier(worn.Variant.Rig, anchor.Slot, anchor.Part);
        var place = PlaceOf(worn, anchor, carrier);
        var turn = -Angle.FromDegrees(place.Turn);
        var flip = new Vector2(place.Flip ? -1 : 1, 1) * place.Factor;
        _sprite.LayerSetOffset(sprite, index,
            turn.RotateVec(origin.Offset * flip) + ToOffset(place.Move) + MoveOffset(worn, carrier));
        var rotation = (place.Flip ? -origin.Rotation : origin.Rotation) + turn;
        _sprite.LayerSetRotation(sprite, index, rotation);
        _sprite.LayerSetScale(sprite, index, origin.Scale * flip);
        if (sprite.Comp![index] is SpriteComponent.Layer layer)
        {
            Veil(worn, key, layer, place.Hidden);
            if (!place.Hidden && Turned(rotation) && layer.ShaderPrototype == null && layer.Shader == null)
                sprite.Comp.LayerSetShader(index, InsetShader);
            else if (place.Hidden || !Turned(rotation))
                Uninset(layer);
        }
    }

    /// <summary>Whether a rotation is off the square, where a layer's edge can draw the next frame in its sheet.</summary>
    private static bool Turned(Angle rotation)
    {
        var quarters = rotation.Theta / (Math.PI / 2);
        return Math.Abs(quarters - Math.Round(quarters)) > 1e-4;
    }

    /// <summary>
    /// Takes <see cref="InsetShader"/> off a layer. It is the prototype's shared instance, so nothing is freed; it must
    /// be off before the layer is veiled, as a veiled layer would make itself a copy of it.
    /// </summary>
    private static void Uninset(SpriteComponent.Layer layer)
    {
        if (layer.ShaderPrototype?.Id != InsetShader)
            return;

        layer.Shader = null;
        layer.ShaderPrototype = null;
    }

    private void Veil(Worn worn, string key, SpriteComponent.Layer layer, bool hidden)
    {
        if (hidden && layer.CopyToShaderParameters == null)
        {
            // To itself and nothing at all, so the key is there for as long as the layer is.
            Uninset(layer);
            worn.Veiled[key] = layer.CopyToShaderParameters = new SpriteComponent.CopyToShaderParameters(key);
        }
        else if (!hidden && worn.Veiled.Remove(key, out var veil) && layer.CopyToShaderParameters == veil)
        {
            layer.CopyToShaderParameters = null;
        }
        else
        {
            return;
        }

        // The sprite's bounds count what is drawn, and are measured again only once a setter is used.
        _sprite.LayerSetVisible(layer, !layer.Visible);
        _sprite.LayerSetVisible(layer, !layer.Visible);
    }

    private BodyRigPlace PlaceOf(Worn worn, BodyRigAnchor anchor, int carrier)
    {
        _anchors.Clear();
        _anchors.Add(anchor);
        _anchors.Add(worn.Posed?.Frame.GetAnchor(anchor.Slot, anchor.Part));
        var looped = worn.Variant.Baked.Looped;
        for (var i = 0; i < looped.Count; i++)
        {
            if (carrier >= 0 && looped[i].Parts[carrier] && worn.Steps[i] > 0)
                _anchors.Add(looped[i].Frames[worn.Steps[i] - 1].GetAnchor(anchor.Slot, anchor.Part));
        }

        return BodyRigPlace.Of(worn.Variant.Rig, anchor.Slot, worn.Facing, _anchors);
    }

    /// <summary>How far the frame shown and the part's loop move what is on a part.</summary>
    private static Vector2 MoveOffset(Worn worn, int part)
    {
        if (part < 0)
            return Vector2.Zero;

        var move = worn.Posed?.Moves[part][worn.Facing] ?? Vector2i.Zero;
        var looped = worn.Variant.Baked.Looped;
        for (var i = 0; i < looped.Count; i++)
        {
            if (looped[i].Parts[part] && worn.Steps[i] > 0)
                move += looped[i].Moves[worn.Steps[i] - 1][part][worn.Facing];
        }

        return ToOffset(move);
    }

    private static Vector2 ToOffset(Vector2i move)
    {
        return new Vector2(move.X, -move.Y) / EyeManager.PixelsPerMeter;
    }

    /// <summary>
    /// Where a part of a worn body is drawn now, in the facing and frame shown: the centre of what shows of it, from the
    /// sprite's origin in metres, and how many pixels that is. A part hidden behind others goes by its own silhouette.
    /// False for a humanoid without a custom body, or a part not drawn in that facing.
    /// </summary>
    public bool TryGetPartPlace(EntityUid uid, int part, out Vector2 centre, out int pixels)
    {
        centre = default;
        pixels = 0;
        if (!_worn.TryGetValue(uid, out var worn) || part < 0 || part >= worn.Variant.Rig.Parts.Count)
            return false;

        var variant = worn.Variant;
        var canvas = variant.Canvas;
        var art = variant.Rig.Parts[part].Pixels;
        var sum = Vector2.Zero;
        for (var pass = 0; pass < 2 && pixels == 0; pass++)
        {
            if (pass == 1 && art.Length != BodyRigRules.SheetBytes(canvas))
                break;

            for (var y = 0; y < canvas; y++)
            {
                for (var x = 0; x < canvas; x++)
                {
                    var at = BodyRigRules.PixelIndex(canvas, worn.Facing, x, y);
                    if (pass == 0 ? variant.Owners[at / 4] != part + 1 : art[at + 3] < 128)
                        continue;

                    sum += new Vector2(x, y);
                    pixels++;
                }
            }
        }

        if (pixels == 0)
            return false;

        var mean = sum / pixels + new Vector2(0.5f);
        centre = new Vector2(mean.X - canvas / 2f, canvas / 2f - mean.Y) / EyeManager.PixelsPerMeter
                 + BodyOffset(variant.Rig) + MoveOffset(worn, part);
        return true;
    }

    /// <summary>Which facing a sprite shows: south, north, east or west.</summary>
    private int Facing(EntityUid uid, SpriteComponent sprite)
    {
        if (sprite.EnableDirectionOverride)
        {
            return sprite.DirectionOverride switch
            {
                Direction.North => 1,
                Direction.East => 2,
                Direction.West => 3,
                _ => 0,
            };
        }

        var angle = (_transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation).Reduced().FlipPositive();
        return (int) SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle);
    }

    private void UpdateSprites(float frameTime)
    {
        foreach (var (uid, worn) in _worn)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<SpriteComponent>(uid))
            {
                _worn.Remove(uid);
                continue;
            }

            // Somebody out of sight may hold a move key forever, as nothing is heard of them.
            if (!IsInSight(uid))
                continue;

            if (worn.Variant.Evicted && !_waiting.Contains(uid))
                _waiting.Add(uid);

            UpdateMotion(uid, worn, frameTime);
            UpdateWorn(uid, worn, false);
            UpdateLoops(uid, worn, frameTime);
            PlaceHeld(uid, worn);
        }

        // Those that wear no custom body are among these.
        ForgetGone(_overlays);
        ForgetGone(_shown);
        ForgetGone(_talking);
    }

    private void ForgetGone<T>(Dictionary<EntityUid, T> known)
    {
        foreach (var uid in known.Keys)
        {
            if (TerminatingOrDeleted(uid))
                known.Remove(uid);
        }
    }

    /// <summary>Keeps the species' body hidden, which other systems show again as they please, and the anchors facing.</summary>
    private void UpdateWorn(EntityUid uid, Worn worn, bool force)
    {
        var spriteComp = Comp<SpriteComponent>(uid);
        var sprite = new Entity<SpriteComponent?>(uid, spriteComp);
        FindCovered(sprite, worn);
        foreach (var index in worn.Covered)
        {
            if (spriteComp[index].Visible)
                _sprite.LayerSetVisible(sprite, index, false);
        }

        foreach (var key in worn.Hidden)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false) && spriteComp[index].Visible)
                _sprite.LayerSetVisible(sprite, index, false);
        }

        var facing = Facing(uid, spriteComp);
        if (facing == worn.Facing && !force)
            return;

        Show(sprite, worn, facing);
    }

    /// <summary>Places all that a body has in different places in different facings.</summary>
    private void Show(Entity<SpriteComponent?> sprite, Worn worn, int facing)
    {
        worn.Facing = facing;
        // Another part may loop in a run in this facing.
        ShowSlices(sprite, worn);
        PlaceAll(sprite, worn);
        ShowGear(sprite, worn);
        ShowWounds(sprite, worn);
    }

    /// <summary>
    /// Places what a worn body has at anchors for another facing, until it is turned back by the end of the frame.
    /// Returns the facing it was placed for.
    /// </summary>
    public RsiDirection Turn(EntityUid uid, RsiDirection facing)
    {
        if (!_worn.TryGetValue(uid, out var worn) || worn.Facing == (int) facing
            || (int) facing >= BodyRigRules.Facings || !TryComp<SpriteComponent>(uid, out var sprite))
        {
            return facing;
        }

        var before = (RsiDirection) worn.Facing;
        Show((uid, sprite), worn, (int) facing);
        return before;
    }

    /// <summary>
    /// Finds the layers under <see cref="HiddenKeys"/>. There are some 200 keys, so they are looked up only once the
    /// sprite's layers aren't the ones they were.
    /// </summary>
    private void FindCovered(Entity<SpriteComponent?> sprite, Worn worn)
    {
        var count = sprite.Comp!.AllLayers.Count();
        var same = count == worn.Layers.Count;
        for (var i = 0; i < count && same; i++)
        {
            same = ReferenceEquals(sprite.Comp[i], worn.Layers[i]);
        }

        if (same)
            return;

        FitFire(sprite, worn);
        worn.Layers.Clear();
        worn.Layers.AddRange(sprite.Comp.AllLayers);
        worn.Refitted.IntersectWith(worn.Layers);
        worn.Covered.Clear();
        foreach (var key in HiddenKeys)
        {
            var found = key is Enum e
                ? _sprite.LayerMapTryGet(sprite, e, out var index, false)
                : _sprite.LayerMapTryGet(sprite, (string) key, out index, false);

            if (found)
                worn.Covered.Add(index);
        }
    }

    /// <summary>Places all that sits at anchors, and the wounds, for the facing and the frame shown.</summary>
    private void PlaceAll(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var (key, (origin, anchor)) in worn.Anchored)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
                Place(sprite, worn, key, index, anchor, origin);
        }

        foreach (var (looped, change) in worn.LoopFollowers.Values)
        {
            change(StepOf(worn, looped));
        }

        foreach (var (key, organ) in worn.Anatomy)
        {
            ShowAnatomy(sprite, worn, key, organ);
        }

        foreach (var (key, (part, _)) in worn.Wounds)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
                _sprite.LayerSetOffset(sprite, index, BodyOffset(worn.Variant.Rig) + MoveOffset(worn, part));
        }

        PlaceVisor(sprite, worn); // WOLFGATE(RaceProtogen): the face goes with its part
    }

    private void OnWoundsState(Entity<BodyRigWoundsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_worn.TryGetValue(ent, out var worn))
            UpdateWounds(ent, worn);
    }

    /// <summary>Shows each part's wounds over it as the server says how hurt it is.</summary>
    private void UpdateWounds(EntityUid uid, Worn worn)
    {
        var sprite = new Entity<SpriteComponent?>(uid, Comp<SpriteComponent>(uid));
        TryComp<BodyRigWoundsComponent>(uid, out var wounds);
        var blood = wounds?.Blood ?? Color.White;
        foreach (var part in worn.Variant.WoundParts)
        {
            for (var type = 0; type < WoundTypes.Length; type++)
            {
                var tier = wounds != null && part * 2 + type < wounds.Tiers.Count ? wounds.Tiers[part * 2 + type] : 0;
                var colour = type == BruteType ? blood : Color.White;
                UpdateWound(sprite, worn, part, type, tier, colour, false);
                UpdateWound(sprite, worn, part, type, tier, colour, true);
            }
        }

        ShowWounds(sprite, worn);
    }

    /// <summary>Shows or hides the wounds of a part in the facings that draw it over clothing, or in the others.</summary>
    private void UpdateWound(Entity<SpriteComponent?> sprite, Worn worn, int part, int type, int tier, Color colour, bool front)
    {
        var variant = worn.Variant;
        var key = $"wg-body-rig-wound-{part}-{type}{(front ? "-front" : "")}";
        if (tier == 0
            || !Array.Exists(variant.Rig.Parts[part].Depth, depth => depth == BodyRigDepth.Front == front)
            || WoundArt(variant, part, type) is not { } art)
        {
            if (worn.Wounds.Remove(key))
                _sprite.RemoveLayer(sprite, key, false);

            return;
        }

        if (!_sprite.LayerMapTryGet(sprite, key, out var index, false))
        {
            if (!TryGetTop(sprite, front ? FrontKey : BodyKey, out var top))
                return;

            index = _sprite.AddRsiLayer(sprite, BodyRigVariant.WoundState(part, type), art, top + 1);
            _sprite.LayerMapSet(sprite, key, index);
            _sprite.LayerSetOffset(sprite, index, BodyOffset(variant.Rig) + MoveOffset(worn, part));
            worn.Wounds.Add(key, (part, front));
        }

        var alpha = WoundAlpha[Math.Clamp(tier, 1, WoundAlpha.Length) - 1];
        _sprite.LayerSetColor(sprite, index, colour.WithAlpha(alpha));
    }

    /// <summary>Of a part's wounds shows those at the depth it is drawn at in the facing shown.</summary>
    private void ShowWounds(Entity<SpriteComponent?> sprite, Worn worn)
    {
        foreach (var (key, (part, front)) in worn.Wounds)
        {
            if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
                _sprite.LayerSetVisible(sprite, index, worn.Variant.Rig.Parts[part].Depth[worn.Facing] == BodyRigDepth.Front == front);
        }
    }
}
