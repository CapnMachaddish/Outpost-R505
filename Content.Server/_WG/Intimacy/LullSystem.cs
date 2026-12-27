using Content.Server.Speech;
using Content.Server.Speech.EntitySystems;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>
/// Lull, the venom an aphrodisiac gland can make. It takes a minute to leave someone limp and lasts while there is some in
/// their blood. It is an aphrodisiac by every rule: <see cref="InteractionDrinkSystem"/> says whom it affects.
/// </summary>
public sealed partial class LullSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private BlurryVisionSystem _blur = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private InteractionDrinkSystem _drinks = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private ReplacementAccentSystem _accents = default!;
    [Dependency] private SharedArousalSystem _arousal = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    public static readonly ProtoId<ReagentPrototype> Reagent = "WGLull";
    private static readonly ProtoId<AlertPrototype> Alert = "WGLulled";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan PulseInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LineInterval = TimeSpan.FromSeconds(30);

    /// <summary>Arousal it adds at each pulse.</summary>
    private const int Gain = 2;

    /// <summary>The depth from which words come out as a mumble.</summary>
    private const int MumbleDepth = 2;

    /// <summary>How many lines there are for each depth.</summary>
    private const int Lines = 3;

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGlandLulledComponent, AccentGetEvent>(OnAccent);
    }

    private void OnAccent(Entity<WGGlandLulledComponent> ent, ref AccentGetEvent args)
    {
        if (ent.Comp.Depth >= MumbleDepth)
            args.Message = _accents.ApplyReplacements(args.Message, "mumble");
    }

    /// <summary>Starts on someone with Lull in their blood, whom it was found to affect.</summary>
    internal void Begin(EntityUid uid)
    {
        if (HasComp<WGGlandLulledComponent>(uid))
            return;

        var lull = AddComp<WGGlandLulledComponent>(uid);
        lull.Started = _time.CurTime;
        _alerts.ShowAlert(uid, Alert);
        Reach((uid, lull), 0);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _time.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;
        var over = new List<EntityUid>();
        var query = EntityQueryEnumerator<WGGlandLulledComponent>();
        while (query.MoveNext(out var uid, out var lull))
        {
            if (!_drinks.Affects(uid) || _drinks.Units(uid, Reagent) <= 0f)
            {
                over.Add(uid);
                continue;
            }

            var next = lull.Depth + 1;
            if (next < WGGlandLulledComponent.Depths.Length && now - lull.Started >= WGGlandLulledComponent.Depths[next].After)
                Reach((uid, lull), next);

            // Whatever held them up, such as a chair or a web, may be gone since.
            if (lull.Limp && !_standing.IsDown(uid) && CompOrNull<BuckleComponent>(uid)?.Buckled != true)
                _standing.Down(uid, force: true);

            if (now >= lull.NextLine)
            {
                lull.NextLine = now + LineInterval;
                Say(uid, $"wg-lull-line-{lull.Depth}-{_random.Next(Lines)}");
            }

            if (now < lull.NextPulse)
                continue;

            lull.NextPulse = now + PulseInterval;
            if (!_sessions.Recovering(uid))
                _arousal.TryAdjustArousal((uid, null), Gain, InteractionDrinkSystem.DrinkConsent);
        }

        foreach (var uid in over)
        {
            End(uid);
        }
    }

    private void Reach(Entity<WGGlandLulledComponent> ent, int depth)
    {
        ent.Comp.Depth = depth;
        ent.Comp.NextLine = _time.CurTime + LineInterval;
        Dirty(ent);
        Refresh(ent);
        Say(ent, $"wg-lull-reach-{depth}");
    }

    private void End(EntityUid uid)
    {
        RemComp<WGGlandLulledComponent>(uid);
        _alerts.ClearAlert(uid, Alert);
        Refresh(uid);
        Say(uid, "wg-lull-end");
    }

    private void Refresh(EntityUid uid)
    {
        _speed.RefreshMovementSpeedModifiers(uid);
        _blur.UpdateBlurMagnitude(uid);
        _blocker.UpdateCanMove(uid);
    }

    private void Say(EntityUid uid, string line) => _popup.PopupEntity(Loc.GetString(line), uid, uid, PopupType.WGLull);
}
