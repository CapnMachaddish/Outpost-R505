using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._Mono.PersonalShield;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.EnergyShield;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.EnergyShield;

/// <summary>
/// Draws a personal shield as a hex skin pulled tight over its wearer's sprite: it wraps up from the feet while the
/// field spins up, breaks away in flakes when switched off, bursts when knocked out, and ripples on the limb a hit
/// lands on. A field at full charge with nothing happening to it drops its interior hexes after <see cref="Linger"/>
/// into a subtle shimmering rim so active shields remain readable before the first shot, and flares back for a hit or
/// while it recharges. It runs as a post-shader pass on the wearer's sprite, so it follows every limb, garment and
/// held item.
/// </summary>
public sealed partial class WGEnergyShieldSkinSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public const string Pass = "wg-energy-shield-skin";

    private static readonly ProtoId<ShaderPrototype> SkinShader = "WGEnergyShieldSkin";

    /// <summary>Seconds a switched-off field takes to break away.</summary>
    private const float DisperseTime = 0.8f;

    /// <summary>Seconds a hit's ripple runs.</summary>
    private const float HitTime = 0.6f;

    /// <summary>How long a field stays shown after its last hit, charge loss or spin-up.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

    /// <summary>Seconds the skin takes to come back for a hit, and to fade out once idle.</summary>
    private const float ShowTime = 0.15f;
    private const float HideTime = 1f;

    /// <summary>Charge short of full, in points, that counts as recharging.</summary>
    private const float ChargeSlack = 0.5f;

    /// <summary>Ripples drawn at once; the shader has a slot for each.</summary>
    private const int MaxHits = 4;

    /// <summary>Bounds, in pixels, of a ripple on a custom body's part, which spreads by the part's size.</summary>
    private const float MinPartRipple = 3f;
    private const float MaxPartRipple = 12f;

    /// <summary>How much larger than the sprite's screen box the engine makes a post-shader pass's box.</summary>
    private const float PassScale = 1.25f;

    /// <summary>Share of the pass's box on each side outside the sprite, until a draw places it exactly.</summary>
    private const float Margin = (1f - 1f / PassScale) / 2f;

    private readonly List<EntityUid> _done = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGEnergyShieldHitEvent>(OnHit);
        SubscribeLocalEvent<WGEnergyShieldSkinComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGEnergyShieldSkinComponent, BeforePostShaderRenderEvent>(OnBeforeDraw);
    }

    private void OnHit(WGEnergyShieldHitEvent ev)
    {
        if (!TryGetEntity(ev.Wearer, out var wearer) || !TryComp<WGEnergyShieldSkinComponent>(wearer, out var skin))
            return;

        skin.Hits.Add(new WGEnergyShieldSkinHit(ev.Part, ev.Limb, _timing.CurTime, ev.Through));
        if (skin.Hits.Count > MaxHits)
            skin.Hits.RemoveAt(0);
    }

    private void OnShutdown(Entity<WGEnergyShieldSkinComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemovePostShader((ent, sprite), Pass);

        ent.Comp.Shader?.Dispose();
        ent.Comp.Shader = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // A field that runs, or is bursting, puts a skin on its wearer.
        var shields = EntityQueryEnumerator<PersonalShieldComponent>();
        while (shields.MoveNext(out var uid, out var shield))
        {
            if (!Running(uid, shield) && shield.Runtime.Shatter <= 0f ||
                !_inventory.TryGetContainingEntity(uid, out var wearer))
                continue;

            var skin = EnsureComp<WGEnergyShieldSkinComponent>(wearer.Value);
            if (skin.Emitter != uid)
            {
                skin.Emitter = uid;
                skin.OffAt = null;
                skin.Burst = false;
            }
        }

        var now = _timing.CurTime;
        var skins = EntityQueryEnumerator<WGEnergyShieldSkinComponent, SpriteComponent>();
        while (skins.MoveNext(out var uid, out var skin, out var sprite))
        {
            if (!UpdateSkin((uid, skin, sprite), now, frameTime))
                _done.Add(uid);
        }

        foreach (var uid in _done)
        {
            RemComp<WGEnergyShieldSkinComponent>(uid);
        }

        _done.Clear();
    }

    /// <summary>Whether a field is switched on and worn where it works.</summary>
    private bool Running(EntityUid emitter, PersonalShieldComponent shield)
    {
        return shield.Runtime.Shatter <= 0f &&
               _inventory.InSlotWithFlags(emitter, shield.Shield.RequiredSlot) &&
               (!TryComp<ItemToggleComponent>(emitter, out var toggle) || toggle.Activated);
    }

    /// <summary>Sets the skin's pass for this frame; false once there is nothing left to draw.</summary>
    private bool UpdateSkin(Entity<WGEnergyShieldSkinComponent, SpriteComponent> ent, TimeSpan now, float frameTime)
    {
        var (uid, skin, sprite) = ent;
        PersonalShieldComponent? shield = null;
        if (TryComp<PersonalShieldComponent>(skin.Emitter, out var worn) &&
            _inventory.TryGetContainingEntity(skin.Emitter, out var holder) && holder == uid)
            shield = worn;

        var form = 0f;
        var collapse = 0f;
        var disperse = 0f;

        if (shield is { Runtime.Shatter: > 0f })
        {
            skin.Burst = true;
            collapse = MathF.Min(shield.Runtime.Shatter, 1f);
        }
        else if (skin.Burst)
        {
            // The burst has run its course; nothing disperses after it.
            return false;
        }
        else if (shield != null && Running(skin.Emitter, shield))
        {
            skin.OffAt = null;
            form = shield.Runtime.Form;
        }
        else
        {
            skin.OffAt ??= now;
            disperse = (float) (now - skin.OffAt.Value).TotalSeconds / DisperseTime;
            if (disperse >= 1f)
                return false;
        }

        if (shield != null)
            skin.Color = shield.Visuals.Color;

        UpdatePresence(skin, shield, form, collapse > 0f || disperse > 0f, now, frameTime);

        var shader = skin.Shader ??= _prototypes.Index(SkinShader).InstanceUnique();
        var art = ArtBounds((uid, sprite));

        shader.SetParameter("form", form);
        shader.SetParameter("presence", skin.Presence);
        shader.SetParameter("disperse", disperse);
        shader.SetParameter("collapse", collapse);
        shader.SetParameter("field_color", skin.Color);
        shader.SetParameter("brightness", Brightness(shield));
        shader.SetParameter("flare", Flare(shield, now));
        PlaceSpriteDefault((uid, sprite), shader);
        shader.SetParameter("time", (float) (_timing.RealTime.TotalSeconds % 600d));
        SetHits((uid, skin, sprite), shader, art, now);

        if (!_sprite.HasPostShader((uid, sprite), Pass))
        {
            // Under stealth, so a cloaked wearer's field fades with them.
            _sprite.SetPostShader((uid, sprite), new SpriteComponent.PostShaderArgs(Pass, shader)
            {
                Before = new[] { "Stealth" },
                RaiseShaderEvent = true,
            });
        }

        return true;
    }

    /// <summary>
    /// Where a skin shader takes the sprite to be until a draw places it exactly (<see cref="PlaceSprite"/>): the
    /// sprite's texture size, centred in the pass box with the engine's margin.
    /// </summary>
    public void PlaceSpriteDefault(Entity<SpriteComponent> sprite, ShaderInstance shader)
    {
        shader.SetParameter("sprite_px", ArtBounds(sprite).Size * EyeManager.PixelsPerMeter);
        shader.SetParameter("sprite_box", new Vector4(Margin, Margin, 1f - 2f * Margin, 1f - 2f * Margin));
    }

    /// <summary>The sprite's layers before its scale, in metres from its origin: its texture pixels, 32 to a metre.</summary>
    private Box2 ArtBounds(Entity<SpriteComponent> sprite)
    {
        var bounds = _sprite.GetLocalBounds(sprite);
        var scale = Vector2.Abs(sprite.Comp.Scale);
        if (bounds.Width <= 0f || bounds.Height <= 0f || scale.X <= 0f || scale.Y <= 0f)
            return Box2.CenteredAround(Vector2.Zero, Vector2.One);

        // The engine scales the layers' bounds about their centre.
        return bounds.Scale(Vector2.One / scale);
    }

    private void OnBeforeDraw(Entity<WGEnergyShieldSkinComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id == Pass)
            PlaceSprite(ent, args);
    }

    /// <summary>
    /// Tells a skin shader where the sprite's texture pixels land in this draw's pass box, so the rim follows them at
    /// any character scale, zoom or position. Mirrors how the engine sizes and places that box around the sprite. Also
    /// used by other skins drawn with this shader, such as the Moyo's cooling field.
    /// </summary>
    public void PlaceSprite(EntityUid ent, BeforePostShaderRenderEvent args, bool entitySpace = false, bool localPixels = false)
    {
        var sprite = args.Sprite;
        var scale = Vector2.Abs(sprite.Scale);
        if (scale.X <= 0f || scale.Y <= 0f)
            return;

        var (position, rotation) = _transform.GetWorldPositionRotation(ent);
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var toScreen = args.Viewport.GetWorldToLocalMatrix();

        // The engine's box: its sprite bounds on screen, scaled up and rounded to even pixels around a truncated centre.
        var bounds = toScreen.TransformBox(_sprite.CalculateBounds((ent, sprite), position, rotation, eyeRotation));
        var size = (Vector2i) (bounds.Size * PassScale).Rounded();
        size += new Vector2i(size.X % 2, size.Y % 2);
        if (size.X <= 0 || size.Y <= 0)
            return;

        var topLeft = (Vector2i) bounds.Center - size / 2;

        // Region masks need native pixels even when another effect uses the full bounds or entity space.
        if (localPixels)
        {
            var turn = sprite.NoRotation ? -eyeRotation : rotation;
            if (!sprite.NoRotation && sprite.SnapCardinals)
                turn -= (rotation + eyeRotation).RoundToCardinalAngle();
            var relative = toScreen;
            relative.Translation = Vector2.Transform(position, toScreen) - topLeft;
            var draw = sprite.LocalMatrix * Matrix3x2.CreateRotation((float) turn.Theta) * relative;
            if (!Matrix3x2.Invert(draw, out var inverse))
                return;
            var uvToArt = new Matrix3x2(size.X, 0, 0, -size.Y, 0, size.Y) * inverse
                * Matrix3x2.CreateScale(EyeManager.PixelsPerMeter);
            args.Shader.SetParameter("local_x", new Vector3(uvToArt.M11, uvToArt.M21, uvToArt.M31));
            args.Shader.SetParameter("local_y", new Vector3(uvToArt.M12, uvToArt.M22, uvToArt.M32));
        }

        // Physical impacts rotate about the entity origin, independent of sprite padding and turret overhang.
        if (entitySpace)
        {
            var axis = Vector2.TransformNormal(rotation.RotateVec(Vector2.UnitX), toScreen);
            var pixelsPerMeter = axis.Length();
            if (pixelsPerMeter <= 0f)
                return;
            var pivot = (Vector2.Transform(position, toScreen) - topLeft) / (Vector2) size;
            args.Shader.SetParameter("sprite_box", new Vector4(pivot.X - 0.5f, 0.5f - pivot.Y, 1f, 1f));
            args.Shader.SetParameter("sprite_px", (Vector2) size * (EyeManager.PixelsPerMeter / pixelsPerMeter));
            args.Shader.SetParameter("entity_axis", new Vector2(axis.X, -axis.Y) / pixelsPerMeter);
            return;
        }

        // Where the texture is drawn: the layers scaled about the sprite's origin, placed as the engine places bounds.
        var art = ArtBounds((ent, sprite));
        var drawnRotation = sprite.NoRotation ? sprite.Rotation - eyeRotation : sprite.Rotation + rotation;
        var origin = position + (sprite.NoRotation
            ? (-eyeRotation).RotateVec(sprite.Offset)
            : rotation.RotateVec(sprite.Offset));
        var local = new Box2(art.BottomLeft * scale, art.TopRight * scale);
        var drawn = toScreen.TransformBox(new Box2Rotated(local.Translated(origin), drawnRotation, origin));

        // The box's UV runs from its bottom-left upwards; screen y runs down.
        var box = new Vector4(
            (drawn.Left - topLeft.X) / size.X,
            (topLeft.Y + size.Y - drawn.Top) / size.Y,
            drawn.Width / size.X,
            drawn.Height / size.Y);

        // A body turned on its side, such as one lying down, shows its texture's width upright.
        var screenRotation = sprite.NoRotation ? sprite.Rotation : sprite.Rotation + rotation + eyeRotation;
        var pixels = art.Size * EyeManager.PixelsPerMeter;
        if (MathF.Abs(MathF.Sin((float) screenRotation.Theta)) > 0.7f)
            pixels = new Vector2(pixels.Y, pixels.X);

        args.Shader.SetParameter("sprite_box", box);
        args.Shader.SetParameter("sprite_px", pixels);
    }

    /// <summary>
    /// Moves the interior hex presence towards 1 while the field is spinning up, short of charge, flaring or freshly
    /// hit, and towards 0 once none of that has happened for <see cref="Linger"/> (leaving the subtle idle rim).
    /// </summary>
    private void UpdatePresence(WGEnergyShieldSkinComponent skin, PersonalShieldComponent? shield, float form,
        bool leaving, TimeSpan now, float frameTime)
    {
        // Switching off and bursting always show.
        if (leaving)
        {
            skin.Presence = 1f;
            return;
        }

        var busy = form < 1f || Flare(shield, now) > 0f ||
                   shield != null && shield.Runtime.Charge < shield.Shield.MaxCharge - ChargeSlack;
        if (busy)
            skin.ShowUntil = now + Linger;

        if (skin.Hits.Count > 0 && skin.Hits[^1].At + Linger > skin.ShowUntil)
            skin.ShowUntil = skin.Hits[^1].At + Linger;

        skin.Presence = now < skin.ShowUntil
            ? MathF.Min(skin.Presence + frameTime / ShowTime, 1f)
            : MathF.Max(skin.Presence - frameTime / HideTime, 0f);
    }

    /// <summary>A full field glows at its set brightness and dims towards its minimum as its charge runs down.</summary>
    private static float Brightness(PersonalShieldComponent? shield)
    {
        if (shield == null)
            return 1f;

        var charge = Math.Clamp(shield.Runtime.Charge / MathF.Max(shield.Shield.MaxCharge, 0.001f), 0f, 1f);
        var minimum = Math.Clamp(shield.Visuals.MinimumBrightness, 0f, 1f);
        return shield.Visuals.Brightness * (minimum + (1f - minimum) * charge);
    }

    private static float Flare(PersonalShieldComponent? shield, TimeSpan now)
    {
        if (shield == null || shield.Visuals.DamageFlareTime <= 0f)
            return 0f;

        var left = (float) (shield.Runtime.DamageFlareUntil - now).TotalSeconds;
        return Math.Clamp(left / shield.Visuals.DamageFlareTime, 0f, 1f);
    }

    /// <summary>
    /// Fills the shader's ripple slots with the newest hits, placed on their limbs as the sprite faces: on the part a
    /// custom body draws for the limb, else where a human's would be. The shader measures in texture pixels from the
    /// bottom-left of the sprite's unscaled bounds, which needn't be centred on the entity.
    /// </summary>
    private void SetHits(Entity<WGEnergyShieldSkinComponent, SpriteComponent> ent, ShaderInstance shader, Box2 art,
        TimeSpan now)
    {
        var (uid, skin, _) = ent;
        skin.Hits.RemoveAll(hit => (now - hit.At).TotalSeconds >= HitTime);
        var facing = (_transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation).GetCardinalDir();

        for (var i = 0; i < MaxHits; i++)
        {
            var slot = new Vector4(0f, 0f, 1f, 1f);
            if (i < skin.Hits.Count)
            {
                var hit = skin.Hits[i];
                Vector2 local;
                float radius;
                if (_bodyRig.TryGetPartPlace(uid, hit.Limb, out var centre, out var pixels))
                {
                    local = centre;
                    radius = Math.Clamp(1.25f * MathF.Sqrt(pixels / MathF.PI), MinPartRipple, MaxPartRipple);
                }
                else
                {
                    var (human, humanRadius) = Limb(hit.Part, facing);
                    local = (human - new Vector2(16f)) / EyeManager.PixelsPerMeter;
                    radius = humanRadius;
                }

                var at = (local - art.BottomLeft) * EyeManager.PixelsPerMeter;
                var age = (float) (now - hit.At).TotalSeconds / HitTime;
                // Negative radius signals a melee blow parting through the field rather than a stopped shot.
                var spread = hit.Through ? -radius : radius;
                slot = new Vector4(at.X, at.Y, spread, age);
            }

            shader.SetParameter($"hit{i}", slot);
        }
    }

    /// <summary>
    /// Where a limb sits on a 32-pixel humanoid sprite, from its bottom-left, and how far its ripple spreads. Facing
    /// the viewer, the body's left is on the right of the screen.
    /// </summary>
    private static (Vector2 Centre, float Radius) Limb(TargetBodyPart part, Direction facing)
    {
        var (x, y, radius) = part switch
        {
            TargetBodyPart.Head => (16f, 25f, 6f),
            TargetBodyPart.Groin => (16f, 12f, 5f),
            TargetBodyPart.LeftArm => (22f, 17f, 4.5f),
            TargetBodyPart.LeftHand => (23f, 12f, 3.5f),
            TargetBodyPart.RightArm => (10f, 17f, 4.5f),
            TargetBodyPart.RightHand => (9f, 12f, 3.5f),
            TargetBodyPart.LeftLeg => (19f, 7f, 4.5f),
            TargetBodyPart.LeftFoot => (19f, 3f, 3.5f),
            TargetBodyPart.RightLeg => (13f, 7f, 4.5f),
            TargetBodyPart.RightFoot => (13f, 3f, 3.5f),
            _ => (16f, 17f, 7f),
        };

        switch (facing)
        {
            case Direction.North:
                // Seen from behind, left and right swap sides.
                x = 32f - x;
                break;
            case Direction.East:
            case Direction.West:
                // Side on, the limbs stack over the body's middle; the near side sits a little forward.
                var near = facing == Direction.East
                    ? part is TargetBodyPart.RightArm or TargetBodyPart.RightHand or TargetBodyPart.RightLeg or TargetBodyPart.RightFoot
                    : part is TargetBodyPart.LeftArm or TargetBodyPart.LeftHand or TargetBodyPart.LeftLeg or TargetBodyPart.LeftFoot;
                var forward = facing == Direction.East ? 1f : -1f;
                x = 16f + (near ? forward : -forward) * MathF.Min(MathF.Abs(x - 16f), 2f);
                break;
        }

        return (new Vector2(x, y), radius);
    }
}
