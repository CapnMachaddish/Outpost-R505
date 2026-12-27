using Content.Shared.CombatMode;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Shared._WG.VerbHotkeys;

/// <summary>
/// Runs a verb by its name for a hotkey. One press runs one verb, no more often than <see cref="Cooldown"/> and never in
/// combat mode, where the right click menu doesn't open either, so a key is no quicker in a fight than the menu.
/// </summary>
public abstract partial class SharedWGVerbHotkeySystem : EntitySystem
{
    [Dependency] protected SharedVerbSystem Verbs = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;

    /// <summary>The least time between two presses, about what opening the menu and picking from it takes.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<WGVerbHotkeyEvent>(OnHotkey);
    }

    /// <summary>Whether the player is out of combat mode, as the hotkeys need them to be.</summary>
    protected bool OutOfCombat(EntityUid user) => !_combat.IsInCombatMode(user);

    private void OnHotkey(WGVerbHotkeyEvent ev, EntitySessionEventArgs args)
    {
        // Crafted network data can deliver null.
        if (args.SenderSession.AttachedEntity is not { } user || ev.Verb is not { Length: > 0 and <= WGVerbHotkeys.MaxNameLength } name ||
            !TryGetEntity(ev.Target, out var target) || TerminatingOrDeleted(target.Value) || !OutOfCombat(user) || !TryUse(args.SenderSession))
            return;

        // The same list the server checks a verb picked from the menu against.
        var verb = WGVerbHotkeys.Find(Verbs.GetLocalVerbs(target.Value, user, Verb.VerbTypes), name);
        Run(user, target.Value, verb, name);
    }

    /// <summary>Counts a press against the player's limit; false when it comes too soon.</summary>
    protected virtual bool TryUse(ICommonSession session) => true;

    /// <summary>Runs the verb found, or tells the player why nothing happened.</summary>
    protected abstract void Run(EntityUid user, EntityUid target, Verb? verb, string name);
}
