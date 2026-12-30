using System.Globalization;
using Content.Client._Common.Consent;
using Content.Client._WG.Gags;
using Content.Client._WG.Genitals;
using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.AdultContent;
using Content.Shared.Chemistry.Components;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client._WG.AdultContent;

/// <summary>
/// Draws what adult things really are while the local player may see it, and puts the plain things back as soon as they may
/// not. Copies the server already sent stay behind this gate.
/// </summary>
public sealed partial class WGAdultContentClientSystem : SharedWGAdultContentSystem
{
    [Dependency] private ClientGenitalConsentSystem _viewer = default!;
    [Dependency] private IClientConsentManager _consent = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private ItemSystem _item = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGGagsSystem _gags = default!;

    private const string LayerKey = "wg-adult-content";

    /// <summary>
    /// Whether adult things are shown as they are now. False until the server has sent the consent settings, and while a
    /// picture for others is being taken.
    /// </summary>
    public bool Showing { get; private set; }

    /// <summary>How many pictures are being taken now that others will see.</summary>
    private int _plainHolds;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAdultContentComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGAdultContentComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGAdultContentComponent, GetInhandVisualsEvent>(OnGetHeld,
            before: [typeof(WGGagsSystem)], after: [typeof(ItemSystem)]);
        SubscribeLocalEvent<WGAdultContentComponent, GetEquipmentVisualsEvent>(OnGetWorn,
            before: [typeof(WGGagsSystem)], after: [typeof(ClientClothingSystem)]);
        SetText(Shows);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Showing = false;
        SetText(_ => false);
    }

    /// <summary>
    /// The gate reads the saved switch, the kill switch and the body's age, which change apart from each other, so it is asked
    /// each frame and acted on only when the answer changes.
    /// </summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateShowing();
    }

    /// <summary>
    /// Shows every adult thing as its plain one, until <see cref="ReleasePlainView"/>. For a picture that goes to other
    /// players, who have settings of their own.
    /// </summary>
    public void HoldPlainView()
    {
        _plainHolds++;
        UpdateShowing();
    }

    /// <summary>Shows adult things again at once, after the last <see cref="HoldPlainView"/> is released.</summary>
    public void ReleasePlainView()
    {
        if (_plainHolds == 0)
            return;

        _plainHolds--;
        UpdateShowing();
    }

    private void UpdateShowing()
    {
        var showing = _plainHolds == 0 && _viewer.AnatomyEnabled && _viewer.ViewerHasMaster() && _viewer.ViewerIsAdult();
        if (showing == Showing)
            return;

        Showing = showing;
        var things = AllEntityQuery<WGAdultContentComponent>();
        while (things.MoveNext(out var uid, out var content))
        {
            Refresh((uid, content));
        }

        // A glass of an adult drink changes between its own art and an ordinary glass. Redrawn now, since the frame a picture
        // is taken in is over before the queue is read.
        var glasses = AllEntityQuery<SolutionContainerVisualsComponent, AppearanceComponent, SpriteComponent>();
        while (glasses.MoveNext(out var uid, out var visuals, out var appearance, out var sprite))
        {
            if (visuals.Metamorphic)
                _appearance.OnChangeData(uid, sprite, appearance);
        }
    }

    /// <summary>Only the local player has a gate on this side.</summary>
    public override bool MaySee(EntityUid viewer, ProtoId<ConsentTogglePrototype>? toggle = null)
    {
        return viewer == _player.LocalEntity && Shows(toggle);
    }

    /// <summary>Whether adult things are shown as they are, those that need a toggle of their own with it on.</summary>
    public bool Shows(string? toggle)
    {
        return Showing && (toggle == null
            || _consent.GetConsentSettings().Toggles.TryGetValue(toggle, out var state) && state == "on");
    }

    /// <summary>
    /// Makes a client-side sample of a vending machine's product look and read as what it is, from the machine's list. Returns
    /// its name, or null when the viewer gets the plain sample.
    /// </summary>
    public string? DressSample(EntityUid machine, string product, EntityUid sample)
    {
        if (!Showing
            || !TryComp<WGAdultContentComponent>(machine, out var stocked)
            || !stocked.Stock.TryGetValue(product, out var look))
        {
            return null;
        }

        var content = EnsureComp<WGAdultContentComponent>(sample);
        content.Look = look;
        Refresh((sample, content));
        return Loc.GetString(look.Text);
    }

    private void SetText(Func<string?, bool> mayShow)
    {
        _loc.AddFunction(_loc.DefaultCulture ?? new CultureInfo("en-US"),
            WGAdultText.Function,
            args => WGAdultText.Pick(_loc, args, mayShow));
    }

    private void OnState(Entity<WGAdultContentComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refresh(ent);
    }

    private void OnShutdown(Entity<WGAdultContentComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !ent.Comp.Shown)
            return;

        Hide(ent);
        _item.VisualsChanged(ent);
    }

    private void Refresh(Entity<WGAdultContentComponent> ent)
    {
        var show = Showing && ent.Comp.Look?.Sprite != null;
        if (!show && !ent.Comp.Shown)
            return;

        Hide(ent);
        if (show)
            Show(ent, ent.Comp.Look!);

        _item.VisualsChanged(ent);
    }

    /// <summary>Hides the plain layers and adds the real ones after them, so the plain ones keep their places.</summary>
    private void Show(Entity<WGAdultContentComponent> ent, WGAdultLook look)
    {
        ent.Comp.Shown = true;
        if (look.Layers.Count == 0 || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var index = 0;
        foreach (var layer in sprite.AllLayers)
        {
            if (layer.Visible)
                ent.Comp.HiddenLayers.Add(index);

            index++;
        }

        foreach (var hidden in ent.Comp.HiddenLayers)
        {
            _sprite.LayerSetVisible((ent, sprite), hidden, false);
        }

        foreach (var data in look.Layers)
        {
            var added = _sprite.AddLayer((ent, sprite), Layer(look, data), null);
            _sprite.LayerMapSet((ent, sprite), $"{LayerKey}-{ent.Comp.AddedLayers++}", added);
        }

        _gags.Retint(ent);
    }

    private void Hide(Entity<WGAdultContentComponent> ent)
    {
        ent.Comp.Shown = false;
        if (TryComp<SpriteComponent>(ent, out var sprite))
        {
            for (var i = 0; i < ent.Comp.AddedLayers; i++)
            {
                _sprite.RemoveLayer((ent, sprite), $"{LayerKey}-{i}", false);
            }

            foreach (var hidden in ent.Comp.HiddenLayers)
            {
                _sprite.LayerSetVisible((ent, sprite), hidden, true);
            }
        }

        ent.Comp.AddedLayers = 0;
        ent.Comp.HiddenLayers.Clear();
    }

    private void OnGetHeld(Entity<WGAdultContentComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (!ent.Comp.Shown || ent.Comp.Look is not { Sprite: { } path } look)
            return;

        args.Layers.Clear();
        if (look.Held.TryGetValue(args.Location, out var layers))
        {
            Add(args.Layers, look, layers, $"inhand-{args.Location.ToString().ToLowerInvariant()}");
            return;
        }

        var state = args.Location == HandLocation.Left ? "inhand-left" : "inhand-right";
        if (_resources.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path, out var rsi)
            && rsi.RSI.TryGetState(state, out _))
        {
            args.Layers.Add((state, new PrototypeLayerData { RsiPath = path, State = state }));
        }
    }

    private void OnGetWorn(Entity<WGAdultContentComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (!ent.Comp.Shown || ent.Comp.Look is not { } look)
            return;

        args.Layers.Clear();
        if (look.Worn.TryGetValue(args.Slot, out var layers))
            Add(args.Layers, look, layers, args.Slot);
    }

    private static void Add(List<(string, PrototypeLayerData)> to, WGAdultLook look, List<PrototypeLayerData> layers, string key)
    {
        for (var i = 0; i < layers.Count; i++)
        {
            to.Add(($"{key}-{i}", Layer(look, layers[i])));
        }
    }

    /// <summary>A layer of the look on the look's RSI, unless it names its own.</summary>
    private static PrototypeLayerData Layer(WGAdultLook look, PrototypeLayerData data)
    {
        return new PrototypeLayerData
        {
            RsiPath = data.RsiPath ?? look.Sprite,
            State = data.State,
            Color = data.Color,
            Shader = data.Shader,
        };
    }
}
