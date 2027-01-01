using Content.Client.Popups;
using Content.Client.Verbs;
using Content.Shared._WG.VerbHotkeys;
using Content.Shared.Verbs;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Timing;

namespace Content.Client._WG.VerbHotkeys;

/// <summary>Turns a verb hotkey into a request for the verb its slot names, and predicts the ones this client knows.</summary>
public sealed partial class WGVerbHotkeySystem : SharedWGVerbHotkeySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private VerbSystem _clientVerbs = default!;

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();

        var binds = CommandBinds.Builder;
        for (var i = 0; i < WGVerbHotkeyKeys.Slots.Length; i++)
        {
            var slot = i;
            binds = binds.Bind(WGVerbHotkeyKeys.Slots[i],
                new PointerInputCmdHandler((_, _, target) => Press(slot, target), outsidePrediction: true));
        }

        binds.Register<WGVerbHotkeySystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGVerbHotkeySystem>();
    }

    /// <summary>Runs a slot's verb on an entity, as its key does.</summary>
    public bool Press(int slot, EntityUid target)
    {
        if (_player.LocalEntity is not { } user)
            return false;

        var name = WGVerbHotkeys.Parse(_cfg.GetCVar(WGVerbHotkeyCVars.Verbs))[slot];
        if (name.Length == 0)
        {
            _popup.PopupCursor(Loc.GetString("wg-verb-hotkey-empty"));
            return true;
        }

        if (!target.IsValid() || _timing.RealTime < _next)
            return true;

        if (!OutOfCombat(user))
        {
            _popup.PopupCursor(Loc.GetString("wg-verb-hotkey-combat"));
            return true;
        }

        _next = _timing.RealTime + Cooldown;

        // A verb that only opens something on this client never goes to the server.
        var local = WGVerbHotkeys.Find(Verbs.GetLocalVerbs(target, user, Verb.VerbTypes), name);
        if (local is { ClientExclusive: true, ConfirmationPopup: false } || local != null && IsClientSide(target))
            _clientVerbs.ExecuteVerb(target, local);
        else if (!IsClientSide(target))
            RaisePredictiveEvent(new WGVerbHotkeyEvent(GetNetEntity(target), name));

        return true;
    }

    protected override void Run(EntityUid user, EntityUid target, Verb? verb, string name)
    {
        // The server says why a verb is missing, off or needs confirming.
        if (verb is { Disabled: false, ConfirmationPopup: false, ClientExclusive: false })
            Verbs.ExecuteVerb(verb, user, target);
    }
}
