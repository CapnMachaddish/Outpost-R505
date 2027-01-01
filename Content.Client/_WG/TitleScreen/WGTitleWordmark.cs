using System.Collections.Generic;
using System.Numerics;
using Content.Shared._WG.TitleScreen;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>The lobby title as pixel art, drawn at whole-pixel scales, with every letter its own button.</summary>
/// <remarks>
/// Its style box's texture is the letters' bloom; it shows only for Wolfgate's own name on a skin that has one, and hides
/// the text title while it does. Each visit to the lobby picks one reaction at random from the pool for clicks, unless the
/// SSymphony panel has chosen one (<see cref="WGLetterSettings"/>). The panel can also play one for everyone, click single
/// letters for everyone, and have letters play by themselves. Under reduced motion the letters only brighten.
/// </remarks>
public sealed partial class WGTitleWordmark : PanelContainer
{
    /// <summary>Screen pixels per pixel of the art at 100% UI scale.</summary>
    public const int BaseScale = 3;

    /// <summary>Seconds a clicked letter takes to fade back when it has no reaction to play.</summary>
    private const float FlareSeconds = 0.6f;

    /// <summary>How fast a letter lights up and dims as the pointer comes and goes, in strength per second.</summary>
    private const float HoverSpeed = 8f;

    /// <summary>The shortest and longest wait before a letter plays by itself, at the panel's rate of 1.</summary>
    private const float IdleMin = 40f;
    private const float IdleMax = 80f;

    /// <summary>Seconds the panel's clicks stay as they left the letters after the last one, such as a tube it put out.</summary>
    private const float LiveSeconds = 8f;

    private const int Pad = WGWordmarkLetters.Pad;
    private static readonly ResolvedPathSpecifier NoteSound = new("/Audio/_WG/TitleScreen/letter_note.wav");

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IRobustRandom _random = default!;

    private readonly float[] _hover = new float[WGWordmarkLetters.Count];
    private readonly float[] _flare = new float[WGWordmarkLetters.Count];
    private readonly WGLetterPose[] _poses = new WGLetterPose[WGWordmarkLetters.Count];

    /// <summary>Scratch space for a letter that is turned or in pieces: the pixels it covers, and which are lit.</summary>
    private readonly Dictionary<Vector2i, bool> _spots = new();

    /// <summary>Clicks still to come in the reaction playing by itself.</summary>
    private readonly Queue<(float At, int Letter)> _script = new();

    private WGTitleScreenSystem? _system;
    private WGLetterPlay? _play;
    private WGLetterPlay? _guest;
    private WGLetterReaction? _picked;
    private float _guestAge;
    private float _liveLeft;
    private float _idleLeft;
    private string _title = string.Empty;
    private int? _over;
    private int? _held;

    /// <summary>The text title, shown whenever the art isn't.</summary>
    public Control? Fallback { get; set; }

    private bool _fallbackShown = true;

    /// <summary>False keeps the text title hidden even when the art isn't showing: the panel hid it.</summary>
    public bool FallbackShown
    {
        get => _fallbackShown;
        set
        {
            if (_fallbackShown == value)
                return;
            _fallbackShown = value;
            Refresh();
        }
    }

    /// <summary>The neon rule under the title, which things land on and light runs along.</summary>
    public WGNeonRule? Rule { get; set; }

    /// <summary>A letter was clicked; gives its place in the word, from 0.</summary>
    public event Action<int>? OnLetterPressed;

    /// <summary>The server's cleaned name.</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            Refresh();
        }
    }

    /// <summary>Whether the skin has the art.</summary>
    public bool HasArt => Bloom != null;

    /// <summary>Whether the art is showing in place of the text title.</summary>
    public bool Showing { get; private set; }

    /// <summary>What a click does on this visit, or null for nothing but a flare.</summary>
    public WGLetterReaction? Reaction => _play?.Reaction;

    /// <summary>What is playing by itself now, from the panel or by chance.</summary>
    public WGLetterReaction? Playing => _guest?.Reaction;

    /// <summary>Whether the letters are on the move and drawn by the overlay, so that nothing cuts them off.</summary>
    public bool Lifted { get; private set; }

    private Texture? Bloom => GetStyleBox() is StyleBoxTexture { Texture: { } texture } ? texture : null;

    /// <summary>Whole screen pixels per pixel of the art at the current UI scale.</summary>
    private int PixelScale => Math.Max(1, (int) MathF.Round(BaseScale * UIScale));

    /// <summary>A title that takes the pointer, since its letters are buttons.</summary>
    public WGTitleWordmark()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Hand;
    }

    /// <summary>Picks this visit's reaction and starts following the panel.</summary>
    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = _systems.GetEntitySystem<WGTitleScreenSystem>();
        _system.LettersChanged += Choose;
        _system.LetterTriggered += Show;
        _system.LetterPressed += PressFromPanel;
        _picked = null;
        _idleLeft = IdleWait();
        Choose();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_system != null)
        {
            _system.LettersChanged -= Choose;
            _system.LetterTriggered -= Show;
            _system.LetterPressed -= PressFromPanel;
        }

        EndGuest();
    }

    /// <summary>Takes the panel's reaction for clicks, or keeps this visit's own pick while the pool allows it.</summary>
    private void Choose()
    {
        var settings = _system?.LetterSettings ?? new WGLetterSettings();
        var chosen = WGLetterReactions.ForVisit(settings, _picked, _random.NextFloat());
        if (settings.Click == null)
            _picked = chosen;
        if (chosen == _play?.Reaction)
            return;

        _play = chosen is { } reaction ? Make(reaction, true) : null;
    }

    private WGLetterPlay Make(WGLetterReaction reaction, bool sound)
    {
        var play = WGLetterPlay.Create(reaction, _random.NextFloat);
        play.OnGlint += (x, colour) => Rule?.Glint(GlobalPixelPosition.X + Origin(PixelScale).X + (Pad + x) * PixelScale, colour);
        if (sound)
            play.OnNote += PlayNote;
        return play;
    }

    /// <summary>Plays a reaction by itself from a letter at random, without sound, leaving every letter as it was.</summary>
    public void Show(WGLetterReaction reaction)
    {
        if (!Showing || WGGlow.Still(_cfg))
            return;

        EndGuest();
        _guest = Make(reaction, false);
        foreach (var press in _guest.Show(_random.Next(WGWordmarkLetters.Count)))
            _script.Enqueue(press);
    }

    /// <summary>Plays a click made on the panel's preview; clicks that follow on build on each other, as a player's do.</summary>
    public void PressFromPanel(WGLetterReaction reaction, int letter)
    {
        if (!Showing || WGGlow.Still(_cfg) || letter < 0 || letter >= WGWordmarkLetters.Count)
            return;

        if (_liveLeft <= 0f || _guest?.Reaction != reaction)
        {
            EndGuest();
            _guest = Make(reaction, true);
        }

        _liveLeft = LiveSeconds;
        _guest!.Press(letter);
    }

    private void EndGuest()
    {
        _guest = null;
        _guestAge = 0f;
        _liveLeft = 0f;
        _script.Clear();
    }

    /// <summary>The letter at a point in this control, in UI units, or null when there is none.</summary>
    public int? LetterAt(Vector2 position)
    {
        if (!Showing)
            return null;

        var scale = PixelScale;
        return WGWordmarkLetters.At((position.X * UIScale - Origin(scale).X) / scale - Pad);
    }

    /// <summary>Plays a letter's click and tells whoever is listening.</summary>
    public void Press(int letter)
    {
        OnLetterPressed?.Invoke(letter);
        if (_play == null || WGGlow.Still(_cfg))
        {
            _flare[letter] = 1f;
            return;
        }

        // The player's own click comes before whatever was playing by itself.
        EndGuest();
        _play.Press(letter);
    }

    private void PlayNote(int letter)
    {
        var gain = _cfg.GetCVar(CCVars.InterfaceVolume);
        if (gain <= 0)
            return;

        _systems.GetEntitySystem<SharedAudioSystem>().PlayGlobal(NoteSound, Filter.Local(), false,
            AudioParams.Default.WithVolume(-8f + SharedAudioSystem.GainToVolume(gain)).WithPitchScale(WGEightKeysPlay.Pitches[letter]));
    }

    private float IdleWait() => IdleMin + (IdleMax - IdleMin) * _random.NextFloat();

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();
        Refresh();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        InvalidateMeasure();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _over = LetterAt(args.RelativePosition);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _over = null;
        // A release off the title isn't heard here, so leaving lets go too.
        _held = null;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || LetterAt(args.RelativePosition) is not { } letter)
            return;

        _held = letter;
        Press(letter);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _held = null;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Advance(args.DeltaSeconds);
    }

    /// <summary>Moves the letters' light and whatever is playing on.</summary>
    public void Advance(float seconds)
    {
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            _hover[i] = WGGlow.Approach(_hover[i], _over == i ? 1f : 0f, HoverSpeed, seconds);
            _flare[i] = WGGlow.Approach(_flare[i], 0f, 1f / FlareSeconds, seconds);
        }

        if (!Showing)
        {
            Lifted = false;
            return;
        }

        if (WGGlow.Still(_cfg))
        {
            EndGuest();
            Lifted = false;
            return;
        }

        var floor = FloorBelow();
        if (_play != null)
        {
            _play.Floor = floor;
            _play.Advance(seconds);
        }

        if (_guest != null)
        {
            _guest.Floor = floor;
            _guest.Advance(seconds);
            _guestAge += seconds;
            _liveLeft = MathF.Max(0f, _liveLeft - seconds);
            while (_script.TryPeek(out var next) && next.At <= _guestAge)
                _guest.Press(_script.Dequeue().Letter);
            if (_script.Count == 0 && _guest.Resting && _liveLeft <= 0f)
                EndGuest();
        }
        else
        {
            PlayByChance(seconds);
        }

        Lifted = (_script.Count > 0 || _guest is { Resting: false } || _play is { Resting: false }) && InFullView();
    }

    /// <summary>Counts down to the next reaction that comes by itself, at the panel's rate, while nothing else moves.</summary>
    private void PlayByChance(float seconds)
    {
        var settings = _system?.LetterSettings;
        if (settings is not { IdleRate: > 0f } || _play is { Resting: false })
            return;

        _idleLeft -= seconds * settings.IdleRate;
        if (_idleLeft > 0f)
            return;

        _idleLeft = IdleWait();
        if (WGLetterReactions.FromPool(settings, _random.NextFloat()) is { } reaction)
            Show(reaction);
    }

    /// <summary>How far the neon rule lies below the top of the letters, in the art's pixels.</summary>
    private float FloorBelow()
    {
        if (Rule == null || Rule.PixelSize.X <= 0)
            return 19f;

        var scale = PixelScale;
        var below = Rule.GlobalPixelPosition.Y - GlobalPixelPosition.Y - Origin(scale).Y;
        return Math.Clamp(below / scale - Pad, WGWordmarkLetters.Cap + 1f, 40f);
    }

    /// <summary>Whether nothing the title sits in is cutting it off, such as the menu scrolled on a short window.</summary>
    private bool InFullView()
    {
        var box = UIBox2.FromDimensions(GlobalPixelPosition, PixelSize);
        for (var control = Parent; control != null; control = control.Parent)
        {
            if (!control.RectClipContent)
                continue;
            var area = UIBox2.FromDimensions(control.GlobalPixelPosition, control.PixelSize);
            if (!area.Contains(box.TopLeft) || !area.Contains(box.BottomRight))
                return false;
        }

        return true;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (!Showing)
            return Vector2.Zero;

        return new Vector2(WGWordmarkLetters.Width + 2 * Pad, WGWordmarkLetters.Cap + 2 * Pad) * (PixelScale / UIScale);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        // Not base.Draw: the style box holds the bloom, not a panel to stretch.
        if (!Lifted)
            DrawLetters(handle, Vector2.Zero);
    }

    /// <summary>Draws the letters and their sparks, with this control's top left corner at <paramref name="at"/>.</summary>
    public void DrawLetters(DrawingHandleScreen handle, Vector2 at)
    {
        if (!Showing || Bloom is not { } bloom)
            return;

        var scale = PixelScale;
        var origin = at + Origin(scale) + new Vector2(Pad, Pad) * scale;
        var still = WGGlow.Still(_cfg);
        var shown = still ? null : _guest ?? _play;
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
            _poses[i] = shown?.Pose(i) ?? default;

        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            if (!_poses[i].Front)
                DrawLetter(handle, bloom, origin, scale, i, shown, still);
        }

        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            if (_poses[i].Front)
                DrawLetter(handle, bloom, origin, scale, i, shown, still);
        }

        if (shown == null)
            return;

        foreach (var speck in shown.Specks)
            handle.DrawRect(Pixels(origin, scale, MathF.Floor(speck.At.X), MathF.Floor(speck.At.Y), 1), speck.Colour);
    }

    private void DrawLetter(DrawingHandleScreen handle, Texture bloom, Vector2 origin, int scale, int letter, WGLetterPlay? shown, bool still)
    {
        var pose = _poses[letter];
        // With nothing to play, a click still dips the letter and flares it.
        if (_play == null && !still && _held == letter)
            pose.Offset.Y += 1f;
        var light = MathF.Min(1f, pose.Light + 0.18f * _hover[letter] + 0.6f * _flare[letter] * _flare[letter]);
        var alpha = 1f - pose.Fade;
        var colour = pose.Colour ?? WGWordmarkLetters.ColourOf(letter);

        // Another letter's shape sits in the middle of this one's place.
        var glyph = pose.Glyph ?? letter;
        var width = WGWordmarkLetters.WidthOf(letter);
        var inset = MathF.Floor((width - WGWordmarkLetters.WidthOf(glyph)) / 2f);
        var place = new Vector2(WGWordmarkLetters.StartOf(letter) + inset, 0);

        var middle = new Vector2(width / 2f, WGWordmarkLetters.Cap / 2f);
        var moved = pose.Place(middle, width) - middle;
        var cell = WGWordmarkLetters.BloomCell(glyph);
        var halo = origin + (place + new Vector2(MathF.Floor(moved.X + 0.5f), MathF.Floor(moved.Y + 0.5f)) - new Vector2(Pad, Pad)) * scale;
        var glow = MathF.Min(1f, alpha * (1f + light) * (shown?.Reaction == WGLetterReaction.PixelScatter && pose.Loose ? 0.3f : 1f));
        handle.DrawTextureRectRegion(bloom, UIBox2.FromDimensions(halo, cell.Size * scale), cell,
            Color.InterpolateBetween(colour, Color.White, 0.3f * light).WithAlpha(glow));

        var body = Color.InterpolateBetween(colour, Color.White, light * 0.6f).WithAlpha(alpha);
        var top = Color.InterpolateBetween(colour, Color.White, MathF.Min(0.85f, 0.35f + light * 0.6f)).WithAlpha(alpha);
        if (pose.Plain)
        {
            var x = place.X + MathF.Floor(pose.Offset.X + 0.5f);
            var y = MathF.Floor(pose.Offset.Y + 0.5f);
            foreach (var run in WGWordmarkLetters.Runs(letter))
                handle.DrawRect(Pixels(origin, scale, x + run.X, y + run.Y, run.Length), run.Lit ? top : body);
            return;
        }

        Cover(letter, glyph, width, inset, pose, shown);
        foreach (var (spot, lit) in _spots)
            handle.DrawRect(Pixels(origin, scale, WGWordmarkLetters.StartOf(letter) + spot.X, spot.Y, 1), lit ? top : body);
    }

    /// <summary>Works out which pixels a turned, squeezed or loose letter covers, from the left of its own place.</summary>
    private void Cover(int letter, int glyph, int width, float inset, in WGLetterPose pose, WGLetterPlay? shown)
    {
        _spots.Clear();
        // A turned pixel can straddle others, so it is sampled four times over to leave no holes.
        var samples = pose.Turn != 0f ? 2 : 1;
        foreach (var run in WGWordmarkLetters.Runs(glyph))
        {
            if (MathF.Abs(run.Y + 0.5f - WGWordmarkLetters.Cap / 2f) > WGWordmarkLetters.Cap / 2f * (1f - pose.Cut) + 0.5f)
                continue;

            for (var i = 0; i < run.Length; i++)
            {
                var from = new Vector2(run.X + i + inset, run.Y);
                if (pose.Loose && shown != null)
                    from += shown.Shift(letter, run.X + i, run.Y);
                for (var sample = 0; sample < samples * samples; sample++)
                {
                    var inside = samples == 1
                        ? new Vector2(0.5f, 0.5f)
                        : new Vector2(0.25f + 0.5f * (sample % 2), 0.25f + 0.5f * (sample / 2));
                    var to = pose.Place(from + inside, width);
                    _spots[new Vector2i((int) MathF.Floor(to.X), (int) MathF.Floor(to.Y))] = run.Lit;
                }
            }
        }
    }

    private static UIBox2 Pixels(Vector2 origin, int scale, float x, float y, int length)
    {
        return UIBox2.FromDimensions(origin + new Vector2(x, y) * scale, new Vector2(length * scale, scale));
    }

    /// <summary>The art's top left corner, centred in the control on whole pixels.</summary>
    private Vector2 Origin(int scale)
    {
        var box = PixelSizeBox;
        return new Vector2(
            MathF.Round(box.Left + (box.Width - (WGWordmarkLetters.Width + 2 * Pad) * scale) / 2f),
            MathF.Round(box.Top + (box.Height - (WGWordmarkLetters.Cap + 2 * Pad) * scale) / 2f));
    }

    private void Refresh()
    {
        Showing = HasArt && WGServerName.IsWolfgate(_title);
        if (Fallback != null)
            Fallback.Visible = !Showing && _fallbackShown;
        InvalidateMeasure();
    }
}
