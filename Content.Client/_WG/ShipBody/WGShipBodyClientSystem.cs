using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Wheels;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.HelmLink;
using Content.Shared._WG.ShipBody;
using Content.Shared.Chat;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.ShipBody;

/// <summary>
/// The wheel and keys of whoever is a ship, the hands they feel on it, and the line in chat for players who want gestures in words. The server
/// decides on everything asked here.
/// </summary>
public sealed partial class WGShipBodyClientSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGShipBodyPlayerSystem _show = default!;

    private static readonly ProtoId<WGShipGesturePrototype> Nod = "WGGestureNod";
    private static readonly ProtoId<WGShipGesturePrototype> Shake = "WGGestureShake";

    private static readonly SoundSpecifier FeltSound = new SoundCollectionSpecifier("MetalThud");

    /// <summary>Knocks this soon after one another are told of once.</summary>
    private const float SameRhythm = 1.5f;
    private const int MostMarks = 16;

    private static readonly (WGGestureGroup Group, string Icon, LocId Name)[] Groups =
    {
        (WGGestureGroup.Answers, "comment", "wg-ship-body-group-answers"),
        (WGGestureGroup.Leading, "hand-point-right", "wg-ship-body-group-leading"),
        (WGGestureGroup.Care, "heart", "wg-ship-body-group-care"),
        (WGGestureGroup.Ships, "ship", "wg-ship-body-group-ships"),
    };

    private readonly List<WGShipTouchMark> _marks = new();
    private WGShipTouchOverlay _overlay = default!;
    private WGShipBodyWheel? _wheel;
    private ProtoId<WGShipGesturePrototype>? _last;
    private float _sinceKnock = SameRhythm;

    /// <summary>Hands felt on the ship now.</summary>
    public IReadOnlyList<WGShipTouchMark> Marks => _marks;

    /// <summary>What the last wheel opened was about.</summary>
    public EntityUid? WheelTarget { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationAiHeldComponent, WGShipBodyActionEvent>(OnAction);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
        SubscribeNetworkEvent<WGShipTouchEvent>(OnTouch);
        _show.Started += OnGesture;
        _overlay = new WGShipTouchOverlay(EntityManager, this);
        _overlays.AddOverlay(_overlay);

        CommandBinds.Builder
            .Bind(WGShipBodyKeys.WGShipBodyWheel, new PointerInputCmdHandler((_, _, target) => ToggleWheel(target), outsidePrediction: true))
            .Bind(WGShipBodyKeys.WGShipBodyNod, InputCmdHandler.FromDelegate(_ => Ask(Nod)))
            .Bind(WGShipBodyKeys.WGShipBodyShake, InputCmdHandler.FromDelegate(_ => Ask(Shake)))
            .Register<WGShipBodyClientSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGShipBodyClientSystem>();
        _show.Started -= OnGesture;
        _overlays.RemoveOverlay(_overlay);
        _wheel?.Close();
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        _wheel?.Close();
        _marks.Clear();
    }

    private void OnAction(Entity<StationAiHeldComponent> ent, ref WGShipBodyActionEvent args)
    {
        if (ent.Owner == _player.LocalEntity && _timing.IsFirstTimePredicted)
            ToggleWheel(UnderMouse());
    }

    /// <summary>
    /// What the mouse is on in the game view, which a hotkey of the action asks about. A click on the action finds nothing,
    /// as the mouse is then on the bar.
    /// </summary>
    private EntityUid? UnderMouse()
    {
        if (_ui.CurrentlyHovered is not IViewportControl viewport || _state.CurrentState is not GameplayStateBase game)
            return null;

        return game.GetClickedEntity(viewport.PixelToMap(_input.MouseScreenPosition.Position));
    }

    private bool IsAi => HasComp<StationAiHeldComponent>(_player.LocalEntity);

    private bool IsShip => IsAi || HasComp<WGHelmLinkComponent>(_player.LocalEntity);

    /// <summary>Asks the server for a gesture, about a target if there is one. Does nothing for a player who is no ship.</summary>
    public void Ask(ProtoId<WGShipGesturePrototype> gesture, EntityUid? target = null)
    {
        if (!IsShip)
            return;

        // It may be gone since the wheel opened.
        if (Deleted(target))
            target = null;

        _last = gesture;
        RaiseNetworkEvent(new WGShipGestureRequest { Gesture = gesture, Target = GetNetEntity(target) });
    }

    private bool ToggleWheel(EntityUid? target)
    {
        if (!IsShip)
            return false;

        if (_wheel != null)
        {
            _wheel.Close();
            return true;
        }

        if (target is not { Valid: true } about || IsClientSide(about))
            target = null;

        WheelTarget = target;

        // A body at the helm has two gestures and needs no groups.
        if (!IsAi)
        {
            OpenGestures(Gestures(gesture => gesture.Linked), null);
            return true;
        }

        OpenGroups(target);
        return true;
    }

    private List<WGShipGesturePrototype> Gestures(Func<WGShipGesturePrototype, bool> which)
    {
        return _prototype.EnumeratePrototypes<WGShipGesturePrototype>()
            .Where(gesture => gesture.Chosen && which(gesture))
            .OrderBy(gesture => gesture.Order)
            .ThenBy(gesture => gesture.ID, StringComparer.Ordinal)
            .ToList();
    }

    private void OpenGroups(EntityUid? target)
    {
        var body = _player.LocalEntity is { } self ? CompOrNull<WGShipBodyComponent>(Transform(self).GridUid) : null;
        var reflexes = body?.Reflexes ?? true;
        var options = new List<(string, string, bool)>();
        foreach (var (_, icon, name) in Groups)
        {
            options.Add((icon, Loc.GetString(name), false));
        }

        options.Add(("rotate-right", Loc.GetString("wg-ship-body-again"), false));
        options.Add(("sun", Loc.GetString("wg-ship-body-rest"), false));
        options.Add(("heart-pulse", Loc.GetString(reflexes ? "wg-ship-body-reflexes-on" : "wg-ship-body-reflexes-off"), reflexes));
        Open(options, null, (picked, at) =>
        {
            if (picked < Groups.Length)
            {
                var group = Groups[picked].Group;
                OpenGestures(Gestures(gesture => gesture.Group == group), target, at);
            }
            else if (picked == Groups.Length)
            {
                if (_last is { } last)
                    Ask(last, target);
            }
            else if (picked == Groups.Length + 1)
            {
                RaiseNetworkEvent(new WGShipBodySetRequest());
            }
            else
            {
                RaiseNetworkEvent(new WGShipBodySetRequest { Reflexes = !reflexes });
            }
        });
    }

    private void OpenGestures(List<WGShipGesturePrototype> gestures, EntityUid? target, Vector2? at = null)
    {
        var options = gestures.Select(gesture => (gesture.Icon, Label(gesture, target), false)).ToList();
        Open(options, at, (picked, _) => Ask(gestures[picked].ID, target));
    }

    /// <summary>A gesture's name, with what it would be about, or what it still needs.</summary>
    private string Label(WGShipGesturePrototype gesture, EntityUid? target)
    {
        var name = gesture.Name is { } id ? Loc.GetString(id) : gesture.ID;
        if (gesture.Target == WGGestureTarget.None)
            return name;

        if (target is { } about && !Deleted(about))
            return Loc.GetString("wg-ship-body-about", ("gesture", name), ("target", Name(about)));

        return gesture.Target == WGGestureTarget.Maybe ? name : Loc.GetString("wg-ship-body-needs", ("gesture", name));
    }

    /// <summary>
    /// Opens a wheel where another stood, or else where wheels open: in the middle for a click on the action, at the mouse for a key.
    /// <paramref name="picked"/> is given the option and where this wheel stood, as a fraction of the screen.
    /// </summary>
    private void Open(List<(string Icon, string Name, bool InUse)> options, Vector2? at, Action<int, Vector2?> picked)
    {
        var wheel = new WGShipBodyWheel(options);
        int? choice = null;
        Vector2? stood = null;
        wheel.OnPicked += option =>
        {
            choice = option;
            if (wheel.Parent is { } screen)
                stood = (wheel.Position + wheel.Size / 2f) / screen.Size;
        };
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;

            // The next wheel opens once this one is gone.
            if (choice is { } option)
                picked(option, stood);
        };
        _wheel = wheel;
        if (at is { } place)
            wheel.OpenCenteredAt(place);
        else if (_player.LocalEntity is { } self)
            WGWheelPlacement.Open(wheel, self);
        else
            wheel.OpenCentered();
    }

    private void OnTouch(WGShipTouchEvent msg)
    {
        if (!TryGetEntity(msg.Ship, out var ship))
            return;

        // A hand that stays has one mark, and takes it along when it goes.
        if (msg.Touch == WGShipTouch.LetGo)
        {
            _marks.RemoveAll(mark => mark.Hold == msg.Hold);
        }
        else
        {
            if (_marks.Count >= MostMarks)
                _marks.RemoveAt(0);
            _marks.Add(new WGShipTouchMark { Touch = msg.Touch, Ship = ship.Value, Place = msg.Place, Hold = msg.Hold, Length = MathF.Max(0.5f, msg.Length) });
        }

        var volume = SharedAudioSystem.GainToVolume(_cfg.GetCVar(WGShipBodyCVars.Volume));
        if (msg.Touch is WGShipTouch.Knock or WGShipTouch.Pat or WGShipTouch.Slap or WGShipTouch.HighFive)
            _audio.PlayGlobal(FeltSound, Filter.Local(), false, AudioParams.Default.WithVolume(volume - 8f));

        if (msg.Touch == WGShipTouch.Knock)
        {
            var same = _sinceKnock < SameRhythm;
            _sinceKnock = 0f;
            if (same)
                return;
        }

        Write(Loc.GetString("wg-ship-touch-felt", ("touch", msg.Touch.ToString()), ("hand", msg.Words)));
    }

    /// <summary>Writes a gesture in chat, for a player who asked for that or who sees nothing else of it.</summary>
    private void OnGesture(WGShipGestureEvent msg, WGShipGesturePrototype gesture)
    {
        if (gesture.Words is not { } words
            || !_cfg.GetCVar(WGShipBodyCVars.Words) && _cfg.GetCVar(WGShipBodyCVars.View) != (int) WGShipGestureView.WordsOnly
            || !TryGetEntity(msg.Ship, out var ship) || _player.LocalEntity is not { } local)
            return;

        // Outside the hull only what is meant for others is told.
        if (Transform(local).GridUid == ship.Value || gesture.Outside)
            Write(Loc.GetString("wg-ship-body-words", ("ship", Name(ship.Value)), ("words", Loc.GetString(words))));
    }

    private void Write(string line)
    {
        var wrapped = Loc.GetString("wg-ship-body-chat", ("line", FormattedMessage.EscapeText(line)));
        _ui.GetUIController<ChatUIController>()
            .ProcessChatMessage(new ChatMessage(ChatChannel.Emotes, line, wrapped, NetEntity.Invalid, null), speechBubble: false);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_sinceKnock < SameRhythm)
            _sinceKnock += frameTime;

        for (var i = _marks.Count - 1; i >= 0; i--)
        {
            _marks[i].Age += frameTime;
            if (_marks[i].Age >= _marks[i].Length)
                _marks.RemoveAt(i);
        }
    }
}

/// <summary>A hand felt on the ship.</summary>
public sealed class WGShipTouchMark
{
    public WGShipTouch Touch;
    public EntityUid Ship;
    public Vector2 Place;

    /// <summary>Which hold it shows, or 0 for a touch that is over at once.</summary>
    public int Hold;
    public float Length;
    public float Age;
}
