using System.Linq;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceIpc;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceIpc;

/// <summary>Draws what a live screen shows in place of the screen marking's own art, and opens the wheel of faces.</summary>
public sealed partial class WGLiveScreenSystem : SharedWGLiveScreenSystem
{
    [Dependency] private IClyde _display = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How bright a fault's face is at least, 0 to 1, whatever the colour of the screen.</summary>
    private const float FaultBrightness = 0.45f;

    private WGLiveScreenWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLiveScreenComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGLiveScreenComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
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

    private void Draw(Entity<WGLiveScreenComponent> ent)
    {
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

    private void OnOpenWheel(Entity<WGLiveScreenComponent> ent, ref WGLiveScreenActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var groups = Prototypes.EnumeratePrototypes<WGIpcScreenGroupPrototype>().OrderBy(group => group.Order).ToList();
        var wheel = new WGLiveScreenWheel(groups, Prototypes, _sprite, FindScreen(ent)?.MarkingId);
        wheel.OnPicked += face => RaiseNetworkEvent(new WGPickScreenMessage { Face = face });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }
}
