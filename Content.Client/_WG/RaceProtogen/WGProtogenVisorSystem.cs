using System.Linq;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client.Clickable;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceProtogen;

/// <summary>Raised on a humanoid when clothing hid or showed one of its layers here, ahead of the server.</summary>
[ByRefEvent]
public readonly record struct WGLayerRedrawnEvent(HumanoidVisualLayers Layer);

/// <summary>
/// Raised on a body whose player made its visor or screen, while that shows no mood. A handler puts in a picture to draw over
/// the head in its place.
/// </summary>
[ByRefEvent]
public record struct WGVisorPictureEvent(SpriteSpecifier? Picture, Color Color);

/// <summary>
/// Draws what a visor shows. A visor the player made has a sprite for each mood in place of its marking; any other has
/// the layer of its marking colored. Also opens the wheel of moods.
/// </summary>
public sealed partial class WGProtogenVisorSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private IClickMapManager _clicks = default!;
    [Dependency] private IClyde _display = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>The layers of a visor the player made.</summary>
    public const string LitLayer = "wg-visor-lit";
    public const string GlowLayer = "wg-visor-glow";

    /// <summary>The layer of a picture that takes its place for a while.</summary>
    public const string PictureLayer = "wg-visor-picture";

    /// <summary>The layers of a visor on a custom body, for each depth its part can be drawn at.</summary>
    public static readonly (string Lit, string Glow)[] BodyLayers =
    {
        ("behind-" + LitLayer, "behind-" + GlowLayer),
        ("body-" + LitLayer, "body-" + GlowLayer),
        ("front-" + LitLayer, "front-" + GlowLayer),
    };

    // A sprite on the head covers the top half of a body's.
    private static readonly Vector2 OwnOffset = new(0f, 0.25f);

    private static readonly Color Glow = Color.FromHex("#86d6cc");
    private static readonly Color Static = Color.FromHex("#a9b0b8");

    /// <summary>How much an effect can brighten a visor the player made.</summary>
    private const float OwnLight = 1.5f;

    private WGVisorSprites _sprites = default!;
    private bool _still;
    private WGVisorMoodWheel? _wheel;

    /// <summary>The bodies whose sprite is made in a later frame, as another was in this one.</summary>
    private readonly HashSet<EntityUid> _waiting = new();

    /// <summary>What each body showed last, on its own head or on a custom body, which it goes on to show while it waits.</summary>
    private readonly Dictionary<EntityUid, (WGVisorSprite Sprite, bool OnBody)> _last = new();

    public override void Initialize()
    {
        base.Initialize();
        _sprites = new WGVisorSprites(_prototypes, BodyRigResources.For(_resources), _clicks, Log);
        SubscribeLocalEvent<WGProtogenVisorComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGProtogenVisorComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGProtogenVisorComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<WGProtogenVisorComponent, WGLayerRedrawnEvent>(OnLayerRedrawn);
        SubscribeLocalEvent<WGProtogenVisorComponent, BodyRigVisorMovedEvent>(OnVisorMoved);
        SubscribeLocalEvent<WGProtogenVisorComponent, WGVisorMoodActionEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
        InitializeSevered();
        Subs.CVar(_cfg, CCVars.ReducedMotion, SetStill, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _wheel?.Close();
        _sprites.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _sprites.NextFrame();
        DrawWaiting();
        DrawSevered();
        var query = EntityQueryEnumerator<WGProtogenVisorComponent>();
        while (query.MoveNext(out var uid, out var visor))
        {
            if (visor.Effect != WGVisorEffect.None)
                Draw((uid, visor));
        }
    }

    /// <summary>Draws what waited for its sprite. All but one of those that need another wait on.</summary>
    private void DrawWaiting()
    {
        if (_waiting.Count == 0)
            return;

        var waiting = new List<EntityUid>(_waiting);
        _waiting.Clear();
        foreach (var uid in waiting)
        {
            if (TryComp<WGProtogenVisorComponent>(uid, out var visor))
                Draw((uid, visor));
        }
    }

    private void OnShutdown(Entity<WGProtogenVisorComponent> ent, ref ComponentShutdown args)
    {
        _waiting.Remove(ent);
        _last.Remove(ent);

        // A body that turns to flesh goes on without one, and has its eyes back.
        if (TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite) || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        HideOwn((ent.Owner, sprite));
        RemoveBodyLayers((ent.Owner, sprite));
        if (!_bodies.IsWorn(ent) && _sprite.LayerMapTryGet((ent.Owner, sprite), HumanoidVisualLayers.Eyes, out var eyes, false))
        {
            var hidden = humanoid.HiddenLayers.ContainsKey(HumanoidVisualLayers.Eyes) || humanoid.PermanentlyHidden.Contains(HumanoidVisualLayers.Eyes);
            _sprite.LayerSetVisible((ent.Owner, sprite), eyes, !hidden);
        }
    }

    /// <summary>The sprite to show: the one that is ready, or the last one while the body waits for its own.</summary>
    private WGVisorSprite? ShownNow(EntityUid uid, bool ready, WGVisorSprite? sprite, bool onBody)
    {
        if (!ready)
        {
            _waiting.Add(uid);
            return _last.TryGetValue(uid, out var last) && last.OnBody == onBody ? last.Sprite : null;
        }

        if (sprite == null)
            _last.Remove(uid);
        else
            _last[uid] = (sprite, onBody);
        return sprite;
    }

    /// <summary>Shows a mood on a body only this client has, such as the doll of the character creator.</summary>
    public void Preview(EntityUid uid, ProtoId<WGVisorMoodPrototype>? mood)
    {
        if (!IsClientSide(uid) || !TryComp<WGProtogenVisorComponent>(uid, out var visor))
            return;

        visor.Shown = mood == visor.RestMood ? null : mood;
        Draw((uid, visor));
    }

    private void SetStill(bool still)
    {
        _still = still;
        DrawAll();
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<WGVisorMoodPrototype>() && !args.WasModified<WGVisorGlyphPrototype>()
            && !args.WasModified<WGVisorOutlinePrototype>() && !args.WasModified<WGVisorHeadPrototype>())
            return;

        _sprites.Clear();
        DrawAll();
    }

    private void DrawAll()
    {
        var query = EntityQueryEnumerator<WGProtogenVisorComponent>();
        while (query.MoveNext(out var uid, out var visor))
        {
            Draw((uid, visor));
        }
    }

    private void OnState(Entity<WGProtogenVisorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    /// <summary>Every rebuild of the markings puts the character's own colours back.</summary>
    private void OnMarkingsApplied(Entity<WGProtogenVisorComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        Draw(ent, true);
    }

    private void OnLayerRedrawn(Entity<WGProtogenVisorComponent> ent, ref WGLayerRedrawnEvent args)
    {
        if (args.Layer == ent.Comp.Layer
            || args.Layer is HumanoidVisualLayers.Snout or HumanoidVisualLayers.Eyes or HumanoidVisualLayers.Head or HumanoidVisualLayers.HeadSide)
            Draw(ent);
    }

    /// <summary>Draws it again, for a change of something else that shows on it.</summary>
    public void Redraw(EntityUid uid)
    {
        if (TryComp<WGProtogenVisorComponent>(uid, out var visor))
            Draw((uid, visor));
    }

    /// <summary>Whether a body has a visor that its player made, on the head of its species.</summary>
    public bool IsOnHead(EntityUid uid)
    {
        return TryComp<WGProtogenVisorComponent>(uid, out var visor)
            && TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
            && humanoid.Visor.Length > 0
            && !_bodies.IsWorn(uid)
            && WGVisorHeads.Find(visor, humanoid) != null;
    }

    /// <summary>
    /// Whether a body has a visor to hold a mood on. Where it is optional its player has to have made one, and the head or the
    /// custom body it wears needs a place for it.
    /// </summary>
    public bool CanHold(EntityUid uid)
    {
        if (!TryComp<WGProtogenVisorComponent>(uid, out var visor))
            return false;

        return !visor.Optional
            || IsOnHead(uid)
            || _bodies.IsWorn(uid)
                && CompOrNull<HumanoidAppearanceComponent>(uid) is { Visor.Length: > 0 }
                && _bodies.TryGetVisor(uid, true, out _);
    }

    private void OnVisorMoved(Entity<WGProtogenVisorComponent> ent, ref BodyRigVisorMovedEvent args)
    {
        // It has all its layers since its markings were last put on, as others go through them while they turn a body.
        if (TryComp<SpriteComponent>(ent, out var sprite) && TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            DrawOnBody((ent.Owner, ent.Comp, humanoid, sprite));
    }

    private void Draw(Entity<WGProtogenVisorComponent> ent, bool rebuilt = false)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body = (ent.Owner, ent.Comp, humanoid, sprite);
        // The layers of a custom body are made anew, so what lies on them is too.
        if (rebuilt)
            RemoveBodyLayers((ent.Owner, sprite));

        if (_bodies.IsWorn(ent))
        {
            HideOwn((ent.Owner, sprite));
            AddBodyLayers((ent.Owner, sprite), humanoid.Visor.Length > 0);
            DrawOnBody(body);
            return;
        }

        if (OwnSprite(ent.Owner, ent.Comp, humanoid) is { } own)
        {
            DrawOwn(body, own);
            return;
        }

        HideOwn((ent.Owner, sprite));
        // The marking of one that is optional is only a marking.
        if (!ent.Comp.Optional)
            ColourMarkings(body);
    }

    /// <summary>
    /// Draws the face over the part of a custom body that is its visor, cut to what shows of it. A body without one shows
    /// no visor.
    /// </summary>
    private void DrawOnBody(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body)
    {
        var (uid, visor, humanoid, sprite) = body;
        if (!_bodies.TryGetVisor(uid, humanoid.Visor.Length > 0, out var place))
            return;

        WGVisorSprite? own = null;
        if (place.Cut != null
            && !WGVisorParts.IsUnderHeadgear(place.Variant.Rig, place.Part, humanoid, visor.CoveredBy)
            && _prototypes.TryIndex(visor.Shown ?? visor.RestMood, out var mood))
        {
            var ready = _sprites.OnBody(humanoid.Visor, mood, place.Cut, _still, visor.Effect != WGVisorEffect.None, IsClientSide(uid), out var made);
            own = ShownNow(uid, ready, made, true);
        }

        var tint = Animate(visor.Effect, Color.White, OwnLight, true);
        foreach (var depth in Enum.GetValues<BodyRigDepth>())
        {
            var isHere = own != null && depth == place.Depth;
            var (lit, glow) = BodyLayers[(int) depth];
            foreach (var (key, rsi) in new[] { (lit, own?.Lit), (glow, own?.Glow) })
            {
                if (!_sprite.TryGetLayer((uid, sprite), key, out var layer, false))
                    continue;

                var shown = isHere && rsi != null;
                if (shown)
                {
                    SetRsi(layer, rsi!);
                    _sprite.LayerSetScale(layer, Vector2.One / own!.Detail);
                    _sprite.LayerSetOffset(layer, place.Offset);
                    _sprite.LayerSetColor(layer, tint);
                }

                _sprite.LayerSetVisible(layer, shown);
            }
        }
    }

    /// <summary>
    /// Adds the layers of a visor for every depth its part is drawn at from some side, shown or not, so that none has to be
    /// added while the body turns or moves.
    /// </summary>
    private void AddBodyLayers(Entity<SpriteComponent> ent, bool own)
    {
        if (!_bodies.TryGetVisor(ent, own, out var place))
            return;

        foreach (var depth in place.Variant.Rig.Parts[place.Part].Depth)
        {
            var (lit, glow) = BodyLayers[(int) depth];
            if (_sprite.LayerMapTryGet(ent.AsNullable(), lit, out _, false) || !_bodies.TryGetTop(ent.AsNullable(), depth, out var top))
                continue;

            AddLayer(ent, lit, top + 1);
            AddLayer(ent, glow, top + 2);
        }
    }

    private void RemoveBodyLayers(Entity<SpriteComponent> ent)
    {
        foreach (var (lit, glow) in BodyLayers)
        {
            _sprite.RemoveLayer(ent.AsNullable(), lit, false);
            _sprite.RemoveLayer(ent.AsNullable(), glow, false);
        }
    }

    /// <summary>The sprite of the visor the player made, in the mood it shows. Null when they made none.</summary>
    private WGVisorSprite? OwnSprite(EntityUid uid, WGProtogenVisorComponent visor, HumanoidAppearanceComponent humanoid)
    {
        if (humanoid.Visor.Length == 0
            || !_prototypes.TryIndex(visor.Shown ?? visor.RestMood, out var mood)
            || WGVisorHeads.Find(visor, humanoid) is not { } id
            || !_prototypes.TryIndex(id, out var head))
            return null;

        var ready = _sprites.OnHead(humanoid.Visor, mood, head, _still, IsClientSide(uid), out var made);
        return ShownNow(uid, ready, made, false);
    }

    /// <summary>Draws the visor the player made on the head of its species.</summary>
    private void DrawOwn(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body, WGVisorSprite own)
    {
        var (uid, visor, humanoid, sprite) = body;
        var shown = !WGVisorHeads.IsCovered(visor, humanoid);
        var above = _sprite.LayerMapTryGet((uid, sprite), visor.Layer, out var index, false) ? index : -1;
        var reports = visor.Shown is { } mood && _prototypes.TryIndex(mood, out var proper) && proper.Status;
        var color = Color.White;

        // It takes the place of the visor marking, which is put back by the next rebuild once there is no such visor.
        foreach (var category in visor.Above)
        {
            if (!humanoid.MarkingSet.Markings.TryGetValue(category, out var worn))
                continue;

            foreach (var marking in worn)
            {
                if (!_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto))
                    continue;

                var replaced = WGVisorHeads.Replaces(visor, marking.MarkingId);
                shown &= !replaced || marking.Visible || reports;
                if (replaced && marking.MarkingColors.Count > 0)
                    color = marking.MarkingColors[0];
                foreach (var state in proto.Sprites.OfType<SpriteSpecifier.Rsi>())
                {
                    if (!_sprite.LayerMapTryGet((uid, sprite), $"{proto.ID}-{state.RsiState}", out var layer, false))
                        continue;

                    above = Math.Max(above, layer);
                    if (replaced)
                        _sprite.LayerSetVisible((uid, sprite), layer, false);
                }
            }
        }

        if (above < 0)
            return;

        SetOwnLayer((uid, sprite), LitLayer, own.Lit, above + 1);
        SetOwnLayer((uid, sprite), GlowLayer, own.Glow, above + 2);
        var picture = new WGVisorPictureEvent(null, color);
        if (shown && visor.Shown == null)
            RaiseLocalEvent(uid, ref picture);
        ShowPicture((uid, sprite), picture, above + 3);
        SetVisible((uid, sprite), LitLayer, shown && picture.Picture == null && own.Lit != null);
        SetVisible((uid, sprite), GlowLayer, shown && picture.Picture == null && own.Glow != null);
        if (!shown)
            return;

        // Any eyes are on the screen.
        if (_sprite.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.Eyes, out var eyes, false))
            _sprite.LayerSetVisible((uid, sprite), eyes, false);

        var tint = Animate(visor.Effect, Color.White, OwnLight, true);
        _sprite.LayerSetColor((uid, sprite), LitLayer, tint);
        _sprite.LayerSetColor((uid, sprite), GlowLayer, tint);
    }

    /// <summary>Puts up a picture, or takes the last one down.</summary>
    private void ShowPicture(Entity<SpriteComponent> ent, WGVisorPictureEvent picture, int index)
    {
        if (picture.Picture == null)
        {
            SetVisible(ent, PictureLayer, false);
            return;
        }

        if (!_sprite.TryGetLayer(ent.AsNullable(), PictureLayer, out _, false))
            AddLayer(ent, PictureLayer, index);
        _sprite.LayerSetSprite(ent.AsNullable(), PictureLayer, picture.Picture);
        _sprite.LayerSetColor(ent.AsNullable(), PictureLayer, picture.Color);
        SetVisible(ent, PictureLayer, true);
    }

    private void SetOwnLayer(Entity<SpriteComponent> ent, string key, RSI? rsi, int index)
    {
        if (!_sprite.TryGetLayer(ent.AsNullable(), key, out _, false))
        {
            AddLayer(ent, key, index);
            _sprite.LayerSetScale(ent.AsNullable(), key, Vector2.One / WGVisorScreen.HeadDetail);
            _sprite.LayerSetOffset(ent.AsNullable(), key, OwnOffset);
        }

        if (rsi != null && _sprite.TryGetLayer(ent.AsNullable(), key, out var layer, false))
            SetRsi(layer, rsi);
    }

    /// <summary>Adds a layer that shows nothing yet.</summary>
    private void AddLayer(Entity<SpriteComponent> ent, string key, int index)
    {
        var added = _sprite.AddLayer(ent.AsNullable(), new PrototypeLayerData { Visible = false }, Math.Min(index, ent.Comp.AllLayers.Count()));
        _sprite.LayerMapSet(ent.AsNullable(), key, added);
        if (key.EndsWith(GlowLayer, StringComparison.Ordinal))
            ent.Comp.LayerSetShader(added, SpriteSystem.UnshadedId.Id);
    }

    private void SetRsi(SpriteComponent.Layer layer, RSI rsi)
    {
        if (layer.RSI == rsi)
            return;

        _sprite.LayerSetRsi(layer, rsi, WGVisorSprites.State);
        _sprite.LayerSetAnimationTime(layer, 0f);
    }

    private void HideOwn(Entity<SpriteComponent> ent)
    {
        foreach (var key in new[] { LitLayer, GlowLayer, PictureLayer })
        {
            SetVisible(ent, key, false);
        }
    }

    private void SetVisible(Entity<SpriteComponent> ent, string key, bool visible)
    {
        if (_sprite.LayerMapTryGet(ent.AsNullable(), key, out var layer, false))
            _sprite.LayerSetVisible(ent.AsNullable(), layer, visible);
    }

    private void ColourMarkings(Entity<WGProtogenVisorComponent, HumanoidAppearanceComponent, SpriteComponent> body)
    {
        var (uid, visor, humanoid, sprite) = body;
        if (!humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Snout, out var worn))
            return;

        foreach (var marking in worn)
        {
            if (!visor.Art.TryGetValue(marking.MarkingId, out var art)
                || !_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto)
                || !_sprite.LayerMapTryGet((uid, sprite), $"{proto.ID}-{art.State}", out var layer, false))
                continue;

            var index = proto.Sprites.FindIndex(state => state is SpriteSpecifier.Rsi rsi && rsi.RsiState == art.State);
            var own = index >= 0 && index < marking.MarkingColors.Count ? marking.MarkingColors[index] : Color.White;
            var tint = own;
            if (visor.Shown is { } id && _prototypes.TryIndex(id, out var mood))
                tint = mood.Color is { } colour ? Lit(colour, art.Light) : Lit(own, mood.Dim);

            _sprite.LayerSetColor((uid, sprite), layer, Animate(visor.Effect, tint, art.Light, false).WithAlpha(own.A));
        }
    }

    /// <summary>The colour of the screen now. The steps of a flicker are half a second or longer, so nothing flashes.</summary>
    private Color Animate(WGVisorEffect effect, Color tint, float light, bool own)
    {
        var time = _timing.RealTime.TotalSeconds;
        switch (effect)
        {
            case WGVisorEffect.Shimmer:
                var hue = _still ? 0.5f : (float) (time / 14 % 1);
                return Lit(Color.FromHsv(new Vector4(hue, 0.4f, 0.95f, 1f)), light);
            case WGVisorEffect.Sparks:
                var spark = (long) (time / 0.7) * 7 % 5;
                return !_still && spark < 2 ? Color.InterpolateBetween(tint, Lit(Color.White, light), 0.35f) : tint;
            case WGVisorEffect.Pulse:
                var glow = _still ? 0.5f : (float) (0.5 - 0.5 * Math.Cos(time * Math.Tau / 5));
                return Color.InterpolateBetween(tint, Lit(Glow, light), glow * 0.8f);
            case WGVisorEffect.Glitch:
                if (!_still && (long) (time / 0.6) % 2 != 0)
                    return tint;

                // A marking turns to grey static. A face drops out.
                return own ? Lit(Static, 0.4f) : Lit(Static, light);
            default:
                return tint;
        }
    }

    private static Color Lit(Color colour, float light)
    {
        return new Color(colour.R * light, colour.G * light, colour.B * light, colour.A);
    }

    /// <summary>The moods that can be held, in their order.</summary>
    public List<WGVisorMoodPrototype> Moods()
    {
        return _prototypes.EnumeratePrototypes<WGVisorMoodPrototype>().Where(mood => mood.Name != null).OrderBy(mood => mood.Order).ToList();
    }

    private void OnOpenWheel(Entity<WGProtogenVisorComponent> ent, ref WGVisorMoodActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var moods = Moods();
        var wheel = new WGVisorMoodWheel(moods, ent.Comp.Shown, ent.Comp.Optional ? "wg-visor-own-face" : "wg-protogen-visor-own");
        wheel.OnPicked += option => RaiseNetworkEvent(new WGPickVisorMoodMessage { Mood = option < moods.Count ? moods[option].ID : null });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        OpenBeside(wheel, ent);
    }
}
