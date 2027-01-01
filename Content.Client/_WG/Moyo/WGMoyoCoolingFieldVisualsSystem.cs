using System.Numerics;
using Content.Client._WG.EnergyShield;
using Content.Client._WG.Gags;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Moyo;
using Content.Shared.Clothing;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Moyo;

/// <summary>
/// Draws a running cooling field: the emitter's glow layers turn unshaded, on the item and on the wearer, and a faint
/// shimmering rim in the field colour wraps the wearer's sprite. The rim is the energy shield's skin shader with no
/// cells, formed up from the feet when switched on and flaked away when switched off.
/// </summary>
public sealed partial class WGMoyoCoolingFieldVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGEnergyShieldSkinSystem _shieldSkin = default!;

    public const string Pass = "wg-moyo-cooling-field";

    private static readonly ProtoId<ShaderPrototype> SkinShader = "WGEnergyShieldSkin";
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";

    /// <summary>Seconds the field takes to form, and to flake away.</summary>
    private const float FormTime = 0.6f;
    private const float DisperseTime = 0.8f;

    /// <summary>How bright the rim is next to a full energy shield's.</summary>
    private const float Brightness = 0.45f;

    /// <summary>A ripple slot the shader skips.</summary>
    private static readonly Vector4 NoHit = new(0f, 0f, 1f, 1f);

    private readonly List<EntityUid> _done = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoCoolingFieldComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<WGMoyoCoolingFieldComponent, GetEquipmentVisualsEvent>(OnGetEquipmentVisuals,
            after: [typeof(WGGagsSystem)]);
        SubscribeLocalEvent<WGMoyoCoolingFieldSkinComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMoyoCoolingFieldSkinComponent, BeforePostShaderRenderEvent>(OnBeforeDraw);
    }

    private bool Running(EntityUid field)
    {
        return TryComp(field, out ItemToggleComponent? toggle) && toggle.Activated &&
               _inventory.InSlotWithFlags(field, SlotFlags.NECK);
    }

    private static bool Glows(WGMoyoCoolingFieldComponent field, string? state)
    {
        return WGGagsColors.SlotOf(state) == field.GlowSlot;
    }

    /// <summary>Lights the item's own glow layers while it runs, and redraws it where it is worn.</summary>
    private void OnAppearanceChange(Entity<WGMoyoCoolingFieldComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is { } sprite)
        {
            var on = TryComp(ent, out ItemToggleComponent? toggle) && toggle.Activated;
            var shader = on ? _prototypes.Index(Unshaded).Instance() : null;
            var index = 0;
            foreach (var _ in sprite.AllLayers)
            {
                if (Glows(ent.Comp, _sprite.LayerGetRsiState((ent, sprite), index).Name))
                    sprite.LayerSetShader(index, shader, on ? Unshaded.Id : null);

                index++;
            }
        }

        _item.VisualsChanged(ent);
    }

    /// <summary>
    /// Draws the worn glow layers unshaded while the field runs, after their colours are set. Each is replaced with a
    /// copy, as the originals may belong to the prototype.
    /// </summary>
    private void OnGetEquipmentVisuals(EntityUid uid, WGMoyoCoolingFieldComponent comp, GetEquipmentVisualsEvent args)
    {
        if (!TryComp(uid, out ItemToggleComponent? toggle) || !toggle.Activated)
            return;

        for (var i = 0; i < args.Layers.Count; i++)
        {
            var (key, layer) = args.Layers[i];
            if (!Glows(comp, layer.State))
                continue;

            args.Layers[i] = (key, new PrototypeLayerData
            {
                Shader = Unshaded.Id,
                TexturePath = layer.TexturePath,
                RsiPath = layer.RsiPath,
                State = layer.State,
                Scale = layer.Scale,
                Rotation = layer.Rotation,
                Offset = layer.Offset,
                Visible = layer.Visible,
                Color = layer.Color,
                MapKeys = layer.MapKeys,
                RenderingStrategy = layer.RenderingStrategy,
                CopyToShaderParameters = layer.CopyToShaderParameters,
                Cycle = layer.Cycle,
                Loop = layer.Loop,
            });
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // A running field puts a skin on its wearer.
        var fields = EntityQueryEnumerator<WGMoyoCoolingFieldComponent>();
        while (fields.MoveNext(out var uid, out _))
        {
            if (!Running(uid) || !_inventory.TryGetContainingEntity(uid, out var wearer))
                continue;

            var skin = EnsureComp<WGMoyoCoolingFieldSkinComponent>(wearer.Value);
            skin.Field = uid;
        }

        var skins = EntityQueryEnumerator<WGMoyoCoolingFieldSkinComponent, SpriteComponent>();
        while (skins.MoveNext(out var uid, out var skin, out var sprite))
        {
            if (!UpdateSkin((uid, skin, sprite), frameTime))
                _done.Add(uid);
        }

        foreach (var uid in _done)
        {
            RemComp<WGMoyoCoolingFieldSkinComponent>(uid);
        }

        _done.Clear();
    }

    /// <summary>Sets the skin's pass for this frame; false once it has flaked away.</summary>
    private bool UpdateSkin(Entity<WGMoyoCoolingFieldSkinComponent, SpriteComponent> ent, float frameTime)
    {
        var (uid, skin, sprite) = ent;
        var running = Running(skin.Field) &&
                      _inventory.TryGetContainingEntity(skin.Field, out var holder) && holder == uid;

        if (running)
        {
            skin.Disperse = 0f;
            skin.Form = MathF.Min(skin.Form + frameTime / FormTime, 1f);
            if (TryComp(skin.Field, out WGMoyoCoolingFieldComponent? field) &&
                TryComp(skin.Field, out WGGagsComponent? gags) && field.ColorSlot < gags.Colors.Count)
                skin.Color = gags.Colors[field.ColorSlot];
        }
        else
        {
            skin.Disperse += frameTime / DisperseTime;
            if (skin.Disperse >= 1f)
                return false;
        }

        var shader = skin.Shader ??= _prototypes.Index(SkinShader).InstanceUnique();
        shader.SetParameter("form", skin.Form);
        shader.SetParameter("presence", 0f);
        shader.SetParameter("disperse", skin.Disperse);
        shader.SetParameter("collapse", 0f);
        shader.SetParameter("field_color", skin.Color);
        shader.SetParameter("brightness", Brightness);
        shader.SetParameter("flare", 0f);
        _shieldSkin.PlaceSpriteDefault((uid, sprite), shader);
        shader.SetParameter("time", (float) (_timing.RealTime.TotalSeconds % 600d));
        shader.SetParameter("hit0", NoHit);
        shader.SetParameter("hit1", NoHit);
        shader.SetParameter("hit2", NoHit);
        shader.SetParameter("hit3", NoHit);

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

    private void OnBeforeDraw(Entity<WGMoyoCoolingFieldSkinComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id == Pass)
            _shieldSkin.PlaceSprite(ent, args);
    }

    private void OnShutdown(Entity<WGMoyoCoolingFieldSkinComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemovePostShader((ent, sprite), Pass);

        ent.Comp.Shader?.Dispose();
        ent.Comp.Shader = null;
    }
}

/// <summary>Client-side: the shimmer drawn over a body while a cooling field runs around it, or flakes away.</summary>
[RegisterComponent]
public sealed partial class WGMoyoCoolingFieldSkinComponent : Component
{
    /// <summary>The emitter whose field this skin shows.</summary>
    [ViewVariables]
    public EntityUid Field;

    [ViewVariables]
    public ShaderInstance? Shader;

    /// <summary>The field's colour, kept so a skin flaking away after its emitter is gone keeps its look.</summary>
    [ViewVariables]
    public Color Color = Color.White;

    /// <summary>How far the field has formed, from 0 to 1.</summary>
    [ViewVariables]
    public float Form;

    /// <summary>How far a switched-off field has flaked away, from 0 to 1.</summary>
    [ViewVariables]
    public float Disperse;
}
