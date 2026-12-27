using System.Linq;
using Content.Client._WG.Ghost;
using Content.Client.Ghost;
using Content.Shared._WG.GhostHide;
using Content.Shared.Ghost;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Client.Audio;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._WG.GhostHide;

/// <summary>
/// Leaves the players this one hid from their ghost out of the world: the server says which entities, and each frame their
/// sprites, lights and sounds are put out, with whatever they wear, hold or have on them. Everything is put back once they are
/// no longer hidden, as when the player lives again.
/// </summary>
public sealed partial class WGGhostHideSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private GhostOrbitSystem _orbit = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>The volume of a sound nobody is to hear.</summary>
    private const float Silent = -80f;

    /// <summary>What the server said to leave out.</summary>
    private readonly HashSet<NetEntity> _hidden = new();

    /// <summary>Those of them that are here, and the mechs they sit in.</summary>
    private readonly HashSet<EntityUid> _here = new();

    /// <summary>All that was put out this frame, and what each thing was before.</summary>
    private readonly HashSet<EntityUid> _covered = new();
    private readonly HashSet<EntityUid> _sprites = new();
    private readonly HashSet<EntityUid> _lights = new();
    private readonly Dictionary<EntityUid, float> _sounds = new();
    private readonly List<EntityUid> _over = new();

    private EntityQuery<AudioComponent> _audioQuery;
    private EntityQuery<PointLightComponent> _lightQuery;
    private EntityQuery<SpriteComponent> _spriteQuery;
    private EntityQuery<TransformComponent> _xformQuery;
    private WGGhostHideWindow? _window;

    /// <summary>Whom this player hid, newest first, by the last answer.</summary>
    public IReadOnlyList<WGGhostHideEntry> Own { get; private set; } = Array.Empty<WGGhostHideEntry>();

    /// <summary><see cref="Own"/> changed.</summary>
    public event Action? OwnChanged;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;

        // A new sound starts with the audio system's next frame, and a sprite or light is drawn once its tree is brought up to date.
        // The container system lights what is taken out of a bag.
        UpdatesAfter.Add(typeof(ContainerSystem));
        UpdatesBefore.Add(typeof(AudioSystem));
        UpdatesBefore.Add(typeof(SpriteTreeSystem));
        UpdatesBefore.Add(typeof(LightTreeSystem));
        _audioQuery = GetEntityQuery<AudioComponent>();
        _lightQuery = GetEntityQuery<PointLightComponent>();
        _spriteQuery = GetEntityQuery<SpriteComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();
        SubscribeNetworkEvent<WGGhostHiddenEvent>(OnHidden);
        SubscribeNetworkEvent<WGGhostHideAskEvent>(ev => Ask(ev.Target, ev.Name));
        SubscribeNetworkEvent<WGGhostHideResultEvent>(OnResult);
        SubscribeNetworkEvent<WGGhostHideListEvent>(OnList);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    /// <summary>Whether an entity is a hidden player's body or ghost, or a mech they are in.</summary>
    public bool Hides(EntityUid uid) => _here.Contains(uid);

    /// <summary>Whether an entity is a hidden one or on one, as a sound or an effect is.</summary>
    public bool Covers(EntityUid uid) => _here.Contains(uid) || _covered.Contains(uid);

    /// <summary>Opens the window that says what hiding does and asks for it.</summary>
    public void Ask(NetEntity target, string name)
    {
        _window?.Close();
        _window = new WGGhostHideWindow(name);
        _window.Confirmed += note => RaiseNetworkEvent(new WGGhostHideRequestEvent(target, note));
        _window.OpenCentered();
    }

    /// <summary>Asks for <see cref="Own"/> again.</summary>
    public void RequestList() => RaiseNetworkEvent(new WGGhostHideListRequestEvent());

    /// <summary>Asks staff to undo a hide.</summary>
    public void RequestUndo(int id) => RaiseNetworkEvent(new WGGhostHideUndoRequestEvent(id));

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_hidden.Count == 0 && _here.Count == 0 && _covered.Count == 0)
            return;

        _here.Clear();
        _covered.Clear();
        foreach (var entity in _hidden)
        {
            if (!TryGetEntity(entity, out var uid) || !_xformQuery.TryComp(uid, out var xform) || xform.MapID == MapId.Nullspace)
                continue;

            _here.Add(uid.Value);
            if (TryComp<MechComponent>(xform.ParentUid, out var mech) && mech.PilotSlot?.ContainedEntity == uid)
                _here.Add(xform.ParentUid);
        }

        foreach (var uid in _here)
        {
            Cover(uid);
        }

        PutBack();
    }

    /// <summary>Puts out an entity and all that is on it but other people, who may orbit it, ride it or be carried by it.</summary>
    private void Cover(EntityUid uid)
    {
        if (!_covered.Add(uid))
            return;

        // What lies in a closed container isn't drawn anyway, but its light may shine out of it.
        if (_spriteQuery.TryComp(uid, out var sprite) && sprite.Visible && !sprite.ContainerOccluded)
        {
            _sprites.Add(uid);
            _sprite.SetVisible((uid, sprite), false);
        }

        if (_lightQuery.TryComp(uid, out var light) && !light.ContainerOccluded)
        {
            _lights.Add(uid);
            _light.SetContainerOccluded(uid, true, light);
        }

        if (_audioQuery.TryComp(uid, out var audio) && audio.Params.Volume > Silent)
        {
            _sounds[uid] = audio.Params.Volume;
            _audio.SetVolume(uid, Silent, audio);
        }

        if (!_xformQuery.TryComp(uid, out var xform))
            return;

        var children = xform.ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (_here.Contains(child) || !HasComp<MobStateComponent>(child) && !HasComp<GhostComponent>(child) && !HasComp<MapGridComponent>(child))
                Cover(child);
        }
    }

    /// <summary>Gives back whatever is on nobody hidden any more what it had.</summary>
    private void PutBack()
    {
        _over.Clear();
        _over.AddRange(_sprites.Where(uid => !_covered.Contains(uid)));
        foreach (var uid in _over)
        {
            _sprites.Remove(uid);
            if (_spriteQuery.TryComp(uid, out var sprite))
                _sprite.SetVisible((uid, sprite), !HasComp<GhostComponent>(uid) || _ghosts.WGGhostsVisible || uid == _player.LocalEntity);
        }

        _over.Clear();
        _over.AddRange(_lights.Where(uid => !_covered.Contains(uid)));
        foreach (var uid in _over)
        {
            _lights.Remove(uid);
            if (_lightQuery.TryComp(uid, out var light))
                _light.SetContainerOccluded(uid, ShutIn(uid), light);
        }

        _over.Clear();
        _over.AddRange(_sounds.Keys.Where(uid => !_covered.Contains(uid)));
        foreach (var uid in _over)
        {
            _sounds.Remove(uid, out var volume);
            if (_audioQuery.TryComp(uid, out var audio))
                _audio.SetVolume(uid, volume, audio);
        }
    }

    /// <summary>Whether something is in a container that lets no light out.</summary>
    private bool ShutIn(EntityUid uid)
    {
        while (_containers.TryGetContainingContainer((uid, null, null), out var container))
        {
            if (container.OccludesLight)
                return true;

            uid = container.Owner;
        }

        return false;
    }

    private void OnHidden(WGGhostHiddenEvent ev)
    {
        _hidden.Clear();
        _hidden.UnionWith(ev.Entities);
        _orbit.LetGo(_hidden);
    }

    private void OnList(WGGhostHideListEvent ev)
    {
        Own = ev.Hides;
        OwnChanged?.Invoke();
    }

    private void OnResult(WGGhostHideResultEvent ev)
    {
        var text = $"wg-ghost-hide-result-{ev.Result.ToString().ToLowerInvariant()}";
        _popup.PopupCursor(Loc.GetString(text, ("name", ev.Name), ("limit", ev.Limit)), ev.Result == WGGhostHideResult.Hidden ? PopupType.Medium : PopupType.MediumCaution);
    }
}
