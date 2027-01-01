using System.Numerics;
using Content.Client._Common.Consent;
using Content.Client._WG.BodyRig;
using Content.Client._WG.CustomMarkings;
using Content.Client.Humanoid;
using Content.Shared._Common.Consent;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.Genitals.Prototypes;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.MarkingGlow;
using Content.Shared.Clothing;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory.Events;
using Content.Shared.SSDIndicator;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Genitals;

/// <summary>Draws genital organs from GenitalsComponent into fixed keyed layers above three anchor layers.</summary>
/// <remarks>
/// The keyed layers are created once per entity; updates only change RSI, state, colour, offset and visibility. Events
/// queue a body, and FrameUpdate redraws each queued body once.
/// </remarks>
public sealed partial class GenitalsVisualizerSystem : EntitySystem
{
    [Dependency] private IClientConsentManager _consentManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private CustomMarkingSystem _customMarkings = default!;
    [Dependency] private ClientGenitalConsentSystem _consent = default!;
    [Dependency] private GenitalCoverageSystem _coverage = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private SharedArousalSystem _arousal = default!;
    [Dependency] private SharedGenitalsSystem _genitals = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>Keyed layers directly above the Behind anchor, bottom to top: north-facing BEHIND art.</summary>
    private static readonly string[] BehindKeys =
    {
        "wg-gen-behind-breasts",
        "wg-gen-behind-testicles",
        "wg-gen-behind-penis",
    };

    /// <summary>Keyed layers directly above the Under anchor, bottom to top, indexed by <see cref="Part"/>.</summary>
    private static readonly string[] UnderKeys =
    {
        "wg-gen-under-vagina",
        "wg-gen-under-testicles",
        "wg-gen-under-breasts",
        "wg-gen-under-sheath-outer",
        "wg-gen-under-sheath-inner",
        "wg-gen-under-penis",
    };

    /// <summary>Keyed layers directly above the Over anchor (show through clothing), indexed by <see cref="Part"/>.</summary>
    private static readonly string[] OverKeys =
    {
        "wg-gen-over-vagina",
        "wg-gen-over-testicles",
        "wg-gen-over-breasts",
        "wg-gen-over-sheath-outer",
        "wg-gen-over-sheath-inner",
        "wg-gen-over-penis",
    };

    /// <summary>
    /// Keyed layers under every garment, bottom to top, indexed by <see cref="Part"/>. Only a body that shows anatomy
    /// under its clothes has them (<see cref="PlaceBelowClothing"/>).
    /// </summary>
    private static readonly string[] BelowKeys =
    {
        "wg-gen-below-vagina",
        "wg-gen-below-testicles",
        "wg-gen-below-breasts",
        "wg-gen-below-sheath-outer",
        "wg-gen-below-sheath-inner",
        "wg-gen-below-penis",
    };

    private const int BehindBreasts = 0;
    private const int BehindTesticles = 1;
    private const int BehindPenis = 2;

    /// <summary>The parts drawn for the penis slot: the shaft and both sheath layers.</summary>
    private static readonly Part[] PenisParts = { Part.Penis, Part.SheathOuter, Part.SheathInner };

    /// <summary>Prototype and anchor pairs already reported as missing, so each is logged once.</summary>
    private readonly HashSet<string> _warnedAnchors = new();

    /// <summary>
    /// Bodies to redraw at the next frame. State handling, prediction replays and equipment events can each fire several
    /// times a tick, so they only queue the body, and FrameUpdate redraws it once after prediction settles.
    /// </summary>
    private readonly HashSet<EntityUid> _pendingVisuals = new();

    private readonly List<EntityUid> _visualsBatch = new();

    /// <summary>RSI state per shape, logical step, arousal and layer; null where the shape has no art. Cleared on reload.</summary>
    private readonly Dictionary<(string Shape, int Step, bool Aroused, bool Behind), string?> _states = new();

    /// <summary>Sheath art per sheath type; null where none is defined. Cleared on reload.</summary>
    private readonly Dictionary<SheathType, GenitalSheathPrototype?> _sheaths = new();

    /// <summary>Set while this system rebuilds markings, so the event raised by that rebuild does not start another one.</summary>
    private bool _refreshing;

    /// <summary>The kill switch, the viewer or the anatomy prototypes changed; redraw every body next frame.</summary>
    private bool _refreshPending;

    /// <summary>The local entity and its adult gate at the last frame; a change redraws every body (CanViewerSee).</summary>
    private (EntityUid? Entity, bool Adult) _viewer = (null, true);

    /// <summary>How many pictures are being taken now that others will see. Until it is 0 again no anatomy is drawn.</summary>
    private int _plainHolds;

    /// <summary>Fired after any visual refresh of an entity; the Anatomy panel listens for the local entity.</summary>
    public event Action<EntityUid>? AnatomyChanged;

    /// <summary>Parts on the Under, Over and BelowClothing sets; the values index each set's keys.</summary>
    private enum Part : byte
    {
        Vagina,
        Testicles,
        Breasts,
        SheathOuter,
        SheathInner,
        Penis,
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PregnancyStageComponent, AfterAutoHandleStateEvent>(OnStageChanged);
        SubscribeLocalEvent<PregnancyStageComponent, ComponentShutdown>(OnStageRemoved);
        SubscribeLocalEvent<GenitalsComponent, AfterAutoHandleStateEvent>(OnAfterState);
        SubscribeLocalEvent<GenitalsComponent, GenitalsVisualsChangedEvent>(OnVisualsChanged);
        SubscribeLocalEvent<GenitalsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<GenitalsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<GenitalsComponent, DidEquipEvent>(OnDidEquip);
        SubscribeLocalEvent<GenitalsComponent, DidUnequipEvent>(OnDidUnequip);
        SubscribeLocalEvent<GenitalsComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
        SubscribeLocalEvent<ConsentComponent, AfterAutoHandleStateEvent>(OnConsentState);
        SubscribeLocalEvent<SSDIndicatorComponent, AfterAutoHandleStateEvent>(OnSsdState);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        _consentManager.OnServerDataLoaded += RefreshAll;
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, _ => _refreshPending = true);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, _ => _refreshPending = true);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPregnancyVisuals, _ => _refreshPending = true);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyReproductionEnabled, _ => _refreshPending = true);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyClimaxEnabled, _ => _refreshPending = true);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, _ => _refreshPending = true);
        Subs.CVar(_cfg, MarkingGlowCVars.Enabled, _ => _refreshPending = true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _consentManager.OnServerDataLoaded -= RefreshAll;
        _pendingVisuals.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        // Attaching to another body, or the body's age changing, can change the viewer gate for every body.
        var viewer = (_player.LocalEntity, _consent.ViewerIsAdult());
        if (viewer != _viewer)
        {
            _viewer = viewer;
            _refreshPending = true;
        }

        if (_refreshPending)
        {
            _refreshPending = false;
            _pendingVisuals.Clear();
            RefreshAll();
            return;
        }

        if (_pendingVisuals.Count == 0)
            return;

        // Copied first: a redraw that rebuilds markings may queue the body again, for the next frame.
        _visualsBatch.Clear();
        _visualsBatch.AddRange(_pendingVisuals);
        _pendingVisuals.Clear();

        foreach (var uid in _visualsBatch)
        {
            if (!TerminatingOrDeleted(uid) && TryComp<GenitalsComponent>(uid, out var genitals))
                UpdateVisuals(uid, genitals, null);
        }
    }

    /// <summary>Redraws the anatomy of one body for the local viewer now.</summary>
    public void UpdateVisuals(Entity<GenitalsComponent, SpriteComponent?> ent)
    {
        UpdateVisuals(ent.Owner, ent.Comp1, ent.Comp2);
    }

    private void OnStageChanged(Entity<PregnancyStageComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        QueueVisuals(ent.Owner);
    }

    private void OnStageRemoved(Entity<PregnancyStageComponent> ent, ref ComponentShutdown args)
    {
        QueueVisuals(ent.Owner);
    }

    private byte StageFor(EntityUid uid, GenitalsComponent genitals)
    {
        if (!_cfg.GetCVar(WolfgateCVars.IntimacyPregnancyVisuals) || !WolfgateCVars.AllowsReproduction(_cfg))
            return 0;

        return _player.LocalEntity == uid
            ? CompOrNull<PregnancyStageComponent>(uid)?.Stage ?? 0
            : genitals.VisiblePregnancyStage;
    }

    /// <summary>Draw a temporary stage over the configured markings without changing the saved appearance.</summary>
    public MarkingPrototype? PregnancyOverlay(EntityUid uid)
    {
        if (!TryComp<GenitalsComponent>(uid, out var genitals) || genitals.LifeStage > ComponentLifeStage.Running
            || !Shows(uid))
            return null;

        var stage = StageFor(uid, genitals);
        return stage is >= 1 and <= 4 && _proto.TryIndex<MarkingPrototype>($"Pregnant-{stage}", out var overlay)
            ? overlay : null;
    }

    private bool HideableMarking(string id) => _genitals.Settings.AdultOnlyMarkings.Contains(id);

    /// <summary>Hide adult-only overlays when the server switches off anatomy.</summary>
    public bool HideMarking(string id, bool replacing) => (replacing || !_genitals.AnatomyEnabled) && HideableMarking(id);

    /// <summary>Redraws every body with anatomy, e.g. after the viewer's consent or the kill switch changed.</summary>
    public void RefreshAll()
    {
        var bodies = EntityQueryEnumerator<HumanoidAppearanceComponent, SpriteComponent>();
        while (bodies.MoveNext(out var body, out var humanoid, out _))
        {
            foreach (var list in humanoid.MarkingSet.Markings.Values)
            {
                if (!list.Exists(marking => HideableMarking(marking.MarkingId)))
                    continue;

                _humanoid.RefreshMarkings(body);
                break;
            }
        }

        var query = EntityQueryEnumerator<GenitalsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var genitals, out var sprite))
        {
            UpdateVisuals(uid, genitals, sprite);
        }
    }

    /// <summary>
    /// Draws every body as a viewer with Adult content off sees it, until <see cref="ReleasePlainView"/>. For a picture that
    /// goes to other players, who have settings of their own.
    /// </summary>
    public void HoldPlainView()
    {
        if (_plainHolds++ == 0)
            RedrawSeen();
    }

    /// <summary>Draws the anatomy again at once, after the last <see cref="HoldPlainView"/> is released.</summary>
    public void ReleasePlainView()
    {
        if (_plainHolds > 0 && --_plainHolds == 0)
            RedrawSeen();
    }

    /// <summary>Redraws the bodies whose anatomy the viewer may see. It can run while a frame is drawn, so no window is told.</summary>
    private void RedrawSeen()
    {
        var query = AllEntityQuery<GenitalsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var genitals, out var sprite))
        {
            if (!_consent.CanViewerSee(uid))
                continue;

            Draw(uid, genitals, sprite);
            // A custom body put on anew has lost the glow of its organs' front layers (UpdateUndergarments).
            if (_bodyRig.IsWorn(uid))
                Draw(uid, genitals, sprite);
        }
    }

    /// <summary>Whether a picture for others is being taken, so private effects stay out of it too.</summary>
    internal bool PlainView => _plainHolds > 0;

    /// <summary>Whether this body's anatomy is drawn now: the viewer may see it, and no picture for others is being taken.</summary>
    private bool Shows(EntityUid uid)
    {
        return _plainHolds == 0 && _consent.CanViewerSee(uid);
    }

    /// <summary>
    /// Whether an undergarment marking is drawn as removed for the local viewer: its removal flag is set, or the entity
    /// is a creator doll in Nude mode, and the viewer passes the anatomy gate. Used by the humanoid marking hook.
    /// </summary>
    public bool IsUndergarmentHidden(EntityUid uid, MarkingCategories category)
    {
        if (UndergarmentSlots.SlotOf(category) is not { } slot
            || !TryComp<GenitalsComponent>(uid, out var genitals)
            || genitals.LifeStage > ComponentLifeStage.Running)
            return false;

        return (GetHiddenUndergarments(genitals) & UndergarmentSlots.RemovedFlag(slot)) != 0 && Shows(uid);
    }

    private void UpdateVisuals(EntityUid uid, GenitalsComponent genitals, SpriteComponent? sprite)
    {
        if (!Resolve(uid, ref sprite, false))
            return;

        Draw(uid, genitals, sprite);
        AnatomyChanged?.Invoke(uid);
    }

    private void Draw(EntityUid uid, GenitalsComponent genitals, SpriteComponent sprite)
    {
        EnsureLayers(uid, sprite);

        // Kill switch and the viewer's consent, then the target's consent and presence.
        var gate = genitals.LifeStage <= ComponentLifeStage.Running && Shows(uid);
        if (gate)
            DrawOrgans(uid, genitals, sprite);
        else
            HideAll(uid, sprite);

        _customMarkings.SetAnatomyUnderClothes(uid, gate && ShowsBelowClothing(genitals.Visibility));
        UpdateUndergarments(uid, genitals, gate ? GetHiddenUndergarments(genitals) : UndergarmentFlags.None);
    }

    private void DrawOrgans(EntityUid uid, GenitalsComponent genitals, SpriteComponent sprite)
    {
        var settings = _genitals.Settings;
        var ent = new Entity<GenitalsComponent>(uid, genitals);
        TryComp<HumanoidAppearanceComponent>(uid, out var humanoid);

        // Coverage once for all slots.
        var coverage = _coverage.GetCoverage(new Entity<GenitalsComponent, HumanoidAppearanceComponent?>(uid, genitals, humanoid));
        var arousal = genitals.PreviewArousal ?? _arousal.GetState((uid, genitals));

        Dictionary<GenitalRegion, Vector2i>? offsets = null;
        if (humanoid != null)
            settings.SpeciesOffsets.TryGetValue(humanoid.Species, out offsets);

        if (ShowsBelowClothing(genitals.Visibility))
            PlaceBelowClothing(uid, sprite);

        DrawOrgan(uid, sprite, ent, GenitalSlot.Breasts, genitals.Breasts, Part.Breasts, BehindKeys[BehindBreasts],
            coverage, false, GetOffset(ent, GenitalSlot.Breasts, offsets));
        DrawOrgan(uid, sprite, ent, GenitalSlot.Testicles, genitals.Testicles, Part.Testicles, BehindKeys[BehindTesticles],
            coverage, false, GetOffset(ent, GenitalSlot.Testicles, offsets));
        DrawOrgan(uid, sprite, ent, GenitalSlot.Vagina, genitals.Vagina, Part.Vagina, null,
            coverage, GenitalSpriteResolver.UsesArousedArt(GenitalSlot.Vagina, arousal, settings), GetOffset(ent, GenitalSlot.Vagina, offsets));
        DrawPenis(uid, sprite, ent, coverage, arousal, settings, GetOffset(ent, GenitalSlot.Penis, offsets));
    }

    /// <summary>One organ on its FRONT layer (Under or Over) plus, where the shape has the art, its BEHIND layer.</summary>
    private void DrawOrgan(EntityUid uid, SpriteComponent sprite, Entity<GenitalsComponent> ent, GenitalSlot slot,
        GenitalOrganState? state, Part part, string? behindKey, in GenitalCoverage coverage, bool aroused, Vector2 offset)
    {
        var exposure = _coverage.GetExposure(ent, slot, coverage);
        if (exposure.Layer == GenitalLayerSet.Hidden
            || state is not { } organ
            || organ.Shape is not { } shapeId
            || !_proto.TryIndex(shapeId, out var shape))
        {
            HidePart(uid, sprite, part);
            if (behindKey != null)
                HideLayer(uid, sprite, behindKey);
            return;
        }

        HidePart(uid, sprite, part, exposure.Layer);
        ShowShape(uid, sprite, slot, Key(exposure.Layer, part), shape, organ.Step, aroused, false, organ.Color, offset, MayFront(exposure));
        if (behindKey != null)
            ShowShape(uid, sprite, slot, behindKey, shape, organ.Step, aroused, true, organ.Color, offset);
    }

    /// <summary>The penis and its sheath or slit. The sheath outer takes the sheath colour, every other layer the penis colour.</summary>
    private void DrawPenis(EntityUid uid, SpriteComponent sprite, Entity<GenitalsComponent> ent, in GenitalCoverage coverage,
        ArousalState arousal, GenitalSettingsPrototype settings, Vector2 offset)
    {
        var exposure = _coverage.GetExposure(ent, GenitalSlot.Penis, coverage);
        if (exposure.Layer == GenitalLayerSet.Hidden
            || ent.Comp.Penis is not { } organ
            || organ.Shape is not { } shapeId
            || !_proto.TryIndex(shapeId, out var shape))
        {
            foreach (var part in PenisParts)
            {
                HidePart(uid, sprite, part);
            }

            HideLayer(uid, sprite, BehindKeys[BehindPenis]);
            return;
        }

        var set = exposure.Layer;
        var front = MayFront(exposure);
        foreach (var part in PenisParts)
        {
            HidePart(uid, sprite, part, set);
        }

        var erect = GenitalSpriteResolver.UsesArousedArt(GenitalSlot.Penis, arousal, settings);
        var sheath = organ.Sheath == SheathType.None ? null : FindSheath(organ.Sheath);

        if (sheath != null && !erect)
        {
            // Retracted or emerging: the sheath or slit shows and the shaft stays hidden.
            HideLayer(uid, sprite, Key(set, Part.Penis));
            HideLayer(uid, sprite, BehindKeys[BehindPenis]);
            var (outer, inner) = GenitalSpriteResolver.GetSheathStates(sheath, arousal);
            SetLayer(uid, sprite, GenitalSlot.Penis, Key(set, Part.SheathOuter), sheath.Sprite, outer, organ.SheathColor, offset, front: front);
            SetLayer(uid, sprite, GenitalSlot.Penis, Key(set, Part.SheathInner), sheath.Sprite, inner, organ.Color, offset, front: front);
            return;
        }

        ShowShape(uid, sprite, GenitalSlot.Penis, Key(set, Part.Penis), shape, organ.Step, erect, false, organ.Color, offset, front);
        ShowShape(uid, sprite, GenitalSlot.Penis, BehindKeys[BehindPenis], shape, organ.Step, erect, true, organ.Color, offset);

        // Erect: a sheath stays visible at the base (ErectOuter); a slit is not drawn.
        if (sheath != null && sheath.ErectOuter is { } erectOuter)
            SetLayer(uid, sprite, GenitalSlot.Penis, Key(set, Part.SheathOuter), sheath.Sprite, erectOuter, organ.SheathColor, offset, front: front);
        else
            HideLayer(uid, sprite, Key(set, Part.SheathOuter));

        HideLayer(uid, sprite, Key(set, Part.SheathInner));
    }

    /// <summary>The sheath art for a sheath type, or null if none is defined.</summary>
    private GenitalSheathPrototype? FindSheath(SheathType type)
    {
        if (_sheaths.TryGetValue(type, out var cached))
            return cached;

        GenitalSheathPrototype? found = null;
        foreach (var sheath in _proto.EnumeratePrototypes<GenitalSheathPrototype>())
        {
            if (sheath.Type != type)
                continue;

            found = sheath;
            break;
        }

        _sheaths[type] = found;
        return found;
    }

    /// <summary>Species pixel offset for the region of the slot, in world units (+y is up).</summary>
    private Vector2 GetOffset(Entity<GenitalsComponent> ent, GenitalSlot slot, Dictionary<GenitalRegion, Vector2i>? offsets)
    {
        if (offsets == null || !offsets.TryGetValue(_coverage.GetRegion(ent, slot), out var pixels))
            return Vector2.Zero;

        return new Vector2(pixels.X, pixels.Y) / EyeManager.PixelsPerMeter;
    }

    private void ShowShape(EntityUid uid, SpriteComponent sprite, GenitalSlot slot, string key, GenitalShapePrototype shape, int step,
        bool aroused, bool behind, Color color, Vector2 offset, bool front = true)
    {
        if (GetState(shape, step, aroused, behind) is { } state)
            SetLayer(uid, sprite, slot, key, shape.Sprite, state, color, offset, behind, front);
        else
            HideLayer(uid, sprite, key);
    }

    /// <summary>The RSI state of a shape at a step, arousal and layer; null when the shape has no art for it. Cached.</summary>
    private string? GetState(GenitalShapePrototype shape, int step, bool aroused, bool behind)
    {
        var key = (shape.ID, step, aroused, behind);
        if (!_states.TryGetValue(key, out var state))
        {
            GenitalSpriteResolver.TryGetState(shape, step, aroused, behind, out state);
            _states[key] = state;
        }

        return state;
    }

    /// <summary>
    /// Shows a keyed layer with the given art; hides it when the state is null or missing from the RSI. On a custom body it
    /// goes where the body has the organ, whatever the species' offset.
    /// </summary>
    /// <param name="front">Whether it may be drawn over clothing with a part of a custom body that is.</param>
    private void SetLayer(EntityUid uid, SpriteComponent sprite, GenitalSlot slot, string key, ResPath rsiPath, string? state, Color color,
        Vector2 offset, bool behind = false, bool front = true)
    {
        if (!_sprite.TryGetLayer((uid, sprite), key, out var layer, false))
            return;

        if (state == null
            || !_resourceCache.TryGetResource<RSIResource>(GenitalSpriteResolver.RsiPath(rsiPath), out var rsi)
            || !rsi.RSI.TryGetState(state, out _))
        {
            HideLayer(uid, sprite, key);
            return;
        }

        var glows = Glows(uid, slot);
        if (_bodyRig.IsWorn(uid))
        {
            if (!_bodyRig.ShowOrgan(uid, key, AnchorOf(slot), GenitalSpriteResolver.RsiPath(rsiPath), state, behind, color, front))
            {
                HideLayer(uid, sprite, key);
                return;
            }

            SetGlow(uid, sprite, key, glows);
            SetGlow(uid, sprite, BodyRigSystem.FrontOf(key), glows);
            return;
        }

        if (layer.RSI != rsi.RSI || layer.State.Name != state)
            _sprite.LayerSetRsi(layer, rsi.RSI, new RSI.StateId(state));

        _sprite.LayerSetColor(layer, color);
        _sprite.LayerSetOffset(layer, offset);
        _sprite.LayerSetVisible(layer, true);
        SetGlow(uid, sprite, key, glows);
    }

    /// <summary>Whether the player made an organ glow, as markings do (<see cref="MarkingGlowRules"/>).</summary>
    private bool Glows(EntityUid uid, GenitalSlot slot)
    {
        return GenitalGlow.KeyOf(slot) is { } glowKey
               && _cfg.GetCVar(MarkingGlowCVars.Enabled)
               && TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
               && humanoid.MarkingGlow.Contains(glowKey);
    }

    /// <summary>Draws a layer of anatomy unshaded while it glows, and lit again once it stops.</summary>
    private void SetGlow(EntityUid uid, SpriteComponent sprite, string key, bool glows)
    {
        if (!_sprite.LayerMapTryGet((uid, sprite), key, out var index, false) || sprite[index] is not SpriteComponent.Layer layer)
            return;

        if (glows && layer.ShaderPrototype != SpriteSystem.UnshadedId)
            sprite.LayerSetShader(index, SpriteSystem.UnshadedId.Id);
        else if (!glows && layer.ShaderPrototype == SpriteSystem.UnshadedId)
            sprite.LayerSetShader(index, (ShaderInstance?) null);
    }

    /// <summary>The anchor of a custom body an organ goes at. The testicles go where the penis does.</summary>
    public static BodyRigAnchorSlot AnchorOf(GenitalSlot slot)
    {
        return slot switch
        {
            GenitalSlot.Breasts => BodyRigAnchorSlot.Breasts,
            GenitalSlot.Vagina => BodyRigAnchorSlot.Vagina,
            _ => BodyRigAnchorSlot.Penis,
        };
    }

    private void HideLayer(EntityUid uid, SpriteComponent sprite, string key)
    {
        _bodyRig.DropOrgan(uid, key);
        if (_sprite.TryGetLayer((uid, sprite), key, out var layer, false))
            _sprite.LayerSetVisible(layer, false);
    }

    private void HideAll(EntityUid uid, SpriteComponent sprite)
    {
        foreach (var key in BehindKeys)
        {
            HideLayer(uid, sprite, key);
        }

        foreach (var key in UnderKeys)
        {
            HideLayer(uid, sprite, key);
        }

        foreach (var key in OverKeys)
        {
            HideLayer(uid, sprite, key);
        }

        foreach (var key in BelowKeys)
        {
            HideLayer(uid, sprite, key);
        }
    }

    private static string Key(GenitalLayerSet set, Part part)
    {
        var keys = set switch
        {
            GenitalLayerSet.Over => OverKeys,
            GenitalLayerSet.BelowClothing => BelowKeys,
            _ => UnderKeys,
        };

        return keys[(int) part];
    }

    /// <summary>Hides a part on every layer set but one.</summary>
    private void HidePart(EntityUid uid, SpriteComponent sprite, Part part, GenitalLayerSet except = GenitalLayerSet.Hidden)
    {
        foreach (var set in new[] { GenitalLayerSet.Under, GenitalLayerSet.Over, GenitalLayerSet.BelowClothing })
        {
            if (set != except)
                HideLayer(uid, sprite, Key(set, part));
        }
    }

    /// <summary>
    /// Whether an organ may be drawn over clothing with the part of a custom body it is on. One shown under clothing
    /// isn't while something covers it.
    /// </summary>
    private static bool MayFront(GenitalExposure exposure)
    {
        return exposure.Layer != GenitalLayerSet.BelowClothing || exposure.Exposed;
    }

    private static bool ShowsBelowClothing(GenitalVisibilitySet visibility)
    {
        return visibility.Penis == GenitalVisibility.ShowUnderClothing
               || visibility.Testicles == GenitalVisibility.ShowUnderClothing
               || visibility.Vagina == GenitalVisibility.ShowUnderClothing
               || visibility.Breasts == GenitalVisibility.ShowUnderClothing;
    }

    /// <summary>
    /// Has the BelowClothing layers sit on the body and under every garment. On a species' body that is right over the
    /// Genital layer, which each species draws after its limbs and before underwear. A custom body is drawn where the
    /// lowest garment starts, so there they go just under that, and are moved whenever the body was put on anew. With no
    /// such place they are taken off, and nothing is drawn.
    /// </summary>
    private void PlaceBelowClothing(EntityUid uid, SpriteComponent sprite)
    {
        var worn = _bodyRig.IsWorn(uid);
        if (BelowClothingIndex(uid, sprite, worn) is { } at)
        {
            var first = worn ? at - BelowKeys.Length : at;
            var placed = true;
            for (var i = 0; i < BelowKeys.Length && placed; i++)
            {
                placed = _sprite.LayerMapTryGet((uid, sprite), BelowKeys[i], out var index, false) && index == first + i;
            }

            if (placed)
                return;
        }

        foreach (var key in BelowKeys)
        {
            _sprite.RemoveLayer((uid, sprite), key, false);
        }

        // Read again: what was taken off may have been below it.
        if (BelowClothingIndex(uid, sprite, worn) is not { } start)
            return;

        for (var i = 0; i < BelowKeys.Length; i++)
        {
            var layer = _sprite.AddBlankLayer((uid, sprite), start + i);
            _sprite.LayerMapSet((uid, sprite), BelowKeys[i], start + i);
            _sprite.LayerSetVisible(layer, false);
        }
    }

    /// <summary>The index a layer has to be put in at to be over the body and under every garment; null for none.</summary>
    private int? BelowClothingIndex(EntityUid uid, SpriteComponent sprite, bool worn)
    {
        if (!worn)
            return _sprite.LayerMapTryGet((uid, sprite), HumanoidVisualLayers.Genital, out var anchor, false) ? anchor + 1 : null;

        if (!_bodyRig.TryGetTop((uid, sprite), BodyRigSystem.BodyKey, out var body))
            return null;

        int? lowest = _sprite.LayerMapTryGet((uid, sprite), "jumpsuit", out var jumpsuit, false) ? jumpsuit : null;
        foreach (var garment in new[] { _bodyRig.UnderwearIndex((uid, sprite)), _customMarkings.UnderwearIndex((uid, sprite)) })
        {
            if (garment is { } index && (lowest == null || index < lowest))
                lowest = index;
        }

        return lowest > body ? lowest : null;
    }

    /// <summary>Creates the keyed layers directly above each anchor, once. A missing anchor draws nothing for its set.</summary>
    private void EnsureLayers(EntityUid uid, SpriteComponent sprite)
    {
        EnsureSet(uid, sprite, GenitalVisualLayers.Behind, BehindKeys);
        EnsureSet(uid, sprite, GenitalVisualLayers.Under, UnderKeys);
        EnsureSet(uid, sprite, GenitalVisualLayers.Over, OverKeys);
    }

    private void EnsureSet(EntityUid uid, SpriteComponent sprite, GenitalVisualLayers anchor, string[] keys)
    {
        var complete = true;
        foreach (var key in keys)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), key, out _, false))
                continue;

            complete = false;
            break;
        }

        if (complete)
            return;

        if (!_sprite.LayerMapTryGet((uid, sprite), anchor, out var below, false))
        {
            WarnMissingAnchor(uid, anchor);
            return;
        }

        // Each key goes directly above the previous one, so the table order is kept.
        foreach (var key in keys)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), key, out var existing, false))
            {
                below = existing;
                continue;
            }

            below++;
            var layer = _sprite.AddBlankLayer((uid, sprite), below);
            _sprite.LayerMapSet((uid, sprite), key, below);
            _sprite.LayerSetVisible(layer, false);
        }
    }

    private void WarnMissingAnchor(EntityUid uid, GenitalVisualLayers anchor)
    {
        var prototype = MetaData(uid).EntityPrototype?.ID ?? "(no prototype)";
        if (_warnedAnchors.Add($"{prototype}/{anchor}"))
            Log.Warning($"Entity prototype {prototype} has no {anchor} anchor layer; anatomy on that layer set is not drawn.");
    }

    /// <summary>Rebuilds the markings when the undergarments this viewer sees as removed change.</summary>
    private void UpdateUndergarments(EntityUid uid, GenitalsComponent genitals, UndergarmentFlags hidden)
    {
        var stage = Shows(uid) ? StageFor(uid, genitals) : (byte) 0;
        if (hidden == genitals.LastHiddenUndergarments && stage == genitals.LastPregnancyStage)
            return;

        genitals.LastPregnancyStage = stage;

        genitals.LastHiddenUndergarments = hidden;

        // A rebuild in progress asks IsUndergarmentHidden itself, so it draws this value already.
        if (_refreshing)
            return;

        RebuildMarkings(uid);
        // A custom body is put on anew, which redraws its organs' front layers without their glow. The redraw finds the
        // removals unchanged, so it doesn't rebuild again.
        if (_bodyRig.IsWorn(uid))
            QueueVisuals(uid);
    }

    private void RebuildMarkings(EntityUid uid)
    {
        _refreshing = true;
        try
        {
            _humanoid.RefreshMarkings(uid);
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>Removal flags as drawn: the real flags, or both for a creator doll in Nude mode. The caller applies the gate.</summary>
    private static UndergarmentFlags GetHiddenUndergarments(GenitalsComponent genitals)
    {
        var nude = genitals.IsPreview && genitals.PreviewMode == GenitalPreviewMode.Nude;
        var hidden = UndergarmentFlags.None;

        if (nude || (genitals.Undergarments & UndergarmentFlags.TopRemoved) != 0)
            hidden |= UndergarmentFlags.TopRemoved;

        if (nude || (genitals.Undergarments & UndergarmentFlags.BottomRemoved) != 0)
            hidden |= UndergarmentFlags.BottomRemoved;

        return hidden;
    }

    /// <summary>Redraws the body at the next frame.</summary>
    private void QueueVisuals(EntityUid uid)
    {
        _pendingVisuals.Add(uid);
    }

    /// <summary>Server state, also re-applied at every prediction reset: records the confirmed arousal and queues a redraw.</summary>
    private void OnAfterState(Entity<GenitalsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ent.Comp.ConfirmedArousal = ent.Comp.Arousal;
        QueueVisuals(ent.Owner);
    }

    private void OnVisualsChanged(Entity<GenitalsComponent> ent, ref GenitalsVisualsChangedEvent args)
    {
        QueueVisuals(ent.Owner);
    }

    private void OnStartup(Entity<GenitalsComponent> ent, ref ComponentStartup args)
    {
        QueueVisuals(ent.Owner);
    }

    /// <summary>Hides every anatomy layer and gives the undergarments back.</summary>
    private void OnShutdown(Entity<GenitalsComponent> ent, ref ComponentShutdown args)
    {
        _pendingVisuals.Remove(ent.Owner);
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            HideAll(ent.Owner, sprite);

        _customMarkings.SetAnatomyUnderClothes(ent.Owner, false);
        if (ent.Comp.LastHiddenUndergarments != UndergarmentFlags.None || ent.Comp.LastPregnancyStage != 0)
        {
            ent.Comp.LastPregnancyStage = 0;
            ent.Comp.LastHiddenUndergarments = UndergarmentFlags.None;
            if (!_refreshing)
                RebuildMarkings(ent.Owner);
        }

        AnatomyChanged?.Invoke(ent.Owner);
    }

    private void OnDidEquip(Entity<GenitalsComponent> ent, ref DidEquipEvent args)
    {
        QueueVisuals(ent.Owner);
    }

    private void OnDidUnequip(Entity<GenitalsComponent> ent, ref DidUnequipEvent args)
    {
        QueueVisuals(ent.Owner);
    }

    /// <summary>A marking rebuild asked IsUndergarmentHidden, so it drew the current removals; the anatomy is redrawn next frame.</summary>
    private void OnMarkingsApplied(Entity<GenitalsComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        if (_refreshing)
            return;

        ent.Comp.LastHiddenUndergarments = ent.Comp.LifeStage <= ComponentLifeStage.Running && Shows(ent.Owner)
            ? GetHiddenUndergarments(ent.Comp)
            : UndergarmentFlags.None;
        QueueVisuals(ent.Owner);
    }

    /// <summary>Raised on the item after every equipment render, including a coat folded open or closed.</summary>
    private void OnEquipmentVisualsUpdated(EquipmentVisualsUpdatedEvent args)
    {
        if (HasComp<GenitalsComponent>(args.Equipee))
            QueueVisuals(args.Equipee);
    }

    /// <summary>Another player's consent changed (ConsentComponent raises AfterAutoHandleState).</summary>
    private void OnConsentState(Entity<ConsentComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (HasComp<GenitalsComponent>(ent.Owner))
            QueueVisuals(ent.Owner);
    }

    /// <summary>Another player disconnected or reconnected (SSDIndicatorComponent raises AfterAutoHandleState).</summary>
    private void OnSsdState(Entity<SSDIndicatorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (HasComp<GenitalsComponent>(ent.Owner))
            QueueVisuals(ent.Owner);
    }

    /// <summary>Shape or sheath data changed: drops the caches and redraws every body.</summary>
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<GenitalShapePrototype>() && !args.WasModified<GenitalSheathPrototype>())
            return;

        _states.Clear();
        _sheaths.Clear();
        _refreshPending = true;
    }
}
