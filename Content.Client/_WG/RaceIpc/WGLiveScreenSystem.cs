using System.Linq;
using Content.Client._WG.RaceProtogen;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Popups;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceIpc;

/// <summary>
/// Draws what a live screen shows in place of the screen marking's own art, and opens the wheel of faces. A screen the player
/// made is drawn by <see cref="WGProtogenVisorSystem"/>, which asks here for the picture that is up.
/// </summary>
public sealed partial class WGLiveScreenSystem : SharedWGLiveScreenSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGProtogenVisorSystem _visors = default!;

    /// <summary>How bright a fault's face is at least, 0 to 1, whatever the colour of the screen.</summary>
    private const float FaultBrightness = 0.45f;

    private WGLiveScreenWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLiveScreenComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGLiveScreenComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<WGLiveScreenComponent, WGVisorPictureEvent>(OnPicture);
        SubscribeLocalEvent<WGLiveScreenComponent, WGLiveScreenActionEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _wheel?.Close();
    }

    private void OnState(Entity<WGLiveScreenComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    /// <summary>Every rebuild of the markings puts the marking's own art back.</summary>
    private void OnMarkingsApplied(Entity<WGLiveScreenComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        Draw(ent);
    }

    /// <summary>The picture that is up, for a screen the player made. A fault has a face of its own there.</summary>
    private void OnPicture(Entity<WGLiveScreenComponent> ent, ref WGVisorPictureEvent args)
    {
        if (ent.Comp.Fault == WGScreenFault.None && ent.Comp.Face is { } id && Prototypes.TryIndex(id, out var face) && face.Sprites.Count > 0)
            args.Picture = face.Sprites[0];
    }

    private void Draw(Entity<WGLiveScreenComponent> ent)
    {
        if (_visors.IsOnHead(ent))
        {
            _visors.Redraw(ent);
            return;
        }

        if (!TryComp<SpriteComponent>(ent, out var sprite)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || FindScreen(ent) is not { } worn
            || !Prototypes.TryIndex<MarkingPrototype>(worn.MarkingId, out var own)
            || own.Sprites.FirstOrDefault() is not SpriteSpecifier.Rsi art)
            return;

        // The layer keeps the name of the marking the character wears, which is how the next rebuild finds it.
        var key = $"{own.ID}-{art.RsiState}";
        if (!_sprite.LayerMapTryGet((ent.Owner, sprite), key, out _, false))
            return;

        SpriteSpecifier shown = art;
        if (Shown(ent.Comp) is { } id && Prototypes.TryIndex(id, out var face) && face.Sprites.Count > 0)
            shown = face.Sprites[0];

        _sprite.LayerSetSprite((ent.Owner, sprite), key, shown);

        var color = worn.MarkingColors.Count > 0 ? worn.MarkingColors[0] : Color.White;
        _sprite.LayerSetColor((ent.Owner, sprite), key, ent.Comp.Fault == WGScreenFault.None ? color : Readable(color));

        // A fault also shows on a screen its owner has hidden. What covers the head still covers it.
        var covered = humanoid.HiddenLayers.ContainsKey(HumanoidVisualLayers.HeadSide)
                      || humanoid.PermanentlyHidden.Contains(HumanoidVisualLayers.HeadSide);
        _sprite.LayerSetVisible((ent.Owner, sprite), key, !covered && (worn.Visible || ent.Comp.Fault != WGScreenFault.None));
    }

    /// <summary>The screen's own colour, lightened as far as it has to be for a fault to show in it.</summary>
    private static Color Readable(Color own)
    {
        var brightness = 0.2126f * own.R + 0.7152f * own.G + 0.0722f * own.B;
        return brightness >= FaultBrightness
            ? own.WithAlpha(1f)
            : Color.InterpolateBetween(own, Color.White, (FaultBrightness - brightness) / (1f - brightness)).WithAlpha(1f);
    }

    /// <summary>
    /// What the wheel has for a body: moods for a screen the player made, where it wears one, and pictures for the glass of a
    /// monitor head. Nothing for a custom body without a screen.
    /// </summary>
    public (List<WGVisorMoodPrototype> Moods, List<WGIpcScreenGroupPrototype> Groups) Offered(EntityUid uid)
    {
        var moods = _visors.CanHold(uid) ? _visors.Moods() : new List<WGVisorMoodPrototype>();
        var groups = CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig == null
            ? Prototypes.EnumeratePrototypes<WGIpcScreenGroupPrototype>().OrderBy(group => group.Order).ToList()
            : new List<WGIpcScreenGroupPrototype>();
        return (moods, groups);
    }

    private void OnOpenWheel(Entity<WGLiveScreenComponent> ent, ref WGLiveScreenActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var (moods, groups) = Offered(ent);
        if (moods.Count + groups.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-ipc-screen-none"), ent, ent);
            return;
        }

        var wheel = new WGLiveScreenWheel(moods, groups, Prototypes, _sprite, FindScreen(ent)?.MarkingId);
        wheel.OnPicked += face => RaiseNetworkEvent(new WGPickScreenMessage { Face = face });
        wheel.OnMoodPicked += mood => RaiseNetworkEvent(new WGPickVisorMoodMessage { Mood = mood });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        _visors.OpenBeside(wheel, ent);
    }
}
