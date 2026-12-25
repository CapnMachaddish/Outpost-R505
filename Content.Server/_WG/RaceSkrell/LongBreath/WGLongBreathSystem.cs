using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.HeldBreath;
using Content.Server._WG.RaceSkrell.Circle;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Speech.EntitySystems;
using Content.Server.Stunnable;
using Content.Shared._WG.Liquids;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Speech;

namespace Content.Server._WG.RaceSkrell.LongBreath;

/// <summary>
/// The limits on a Skrell's long breath: no voice while it is held, a few slow seconds after it, and under water it
/// takes the place of the breath a swimmer holds.
/// </summary>
public sealed partial class WGLongBreathSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StunSystem _stun = default!;
    [Dependency] private WGHeldBreathSystem _breath = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGSkrellCircleSystem _circle = default!;

    /// <summary>Stamina a swimmer's own held breath takes each second (<c>RespiratorSystem.Swimming</c>).</summary>
    private const float SwimmerEffort = 5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLongBreathComponent, SpeakAttemptEvent>(OnSpeakAttempt);
        SubscribeLocalEvent<WGLongBreathComponent, EmoteEvent>(OnEmote, before: new[] { typeof(VocalSystem) });
        SubscribeLocalEvent<WGLongBreathComponent, WGBreathHeldEvent>(OnHeld);
        SubscribeLocalEvent<WGLongBreathComponent, WGBreathReleasedEvent>(OnReleased);
        SubscribeLocalEvent<WGLongBreathComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnRejuvenate(Entity<WGLongBreathComponent> ent, ref RejuvenateEvent args)
    {
        if (TryComp<WGHeldBreathComponent>(ent, out var breath) && !breath.Holding)
            breath.Store = breath.Capacity;
    }

    // Sign language needs no breath, be it the selected language or that of this one line, and neither does a word in a quiet circle.
    private void OnSpeakAttempt(Entity<WGLongBreathComponent> ent, ref SpeakAttemptEvent args)
    {
        if (!_breath.IsHolding(ent) || _circle.Thinking == ent.Owner || !(_chat.WgLineLanguage ?? _language.GetLanguage(ent.Owner)).SpeechOverride.RequireSpeech)
            return;

        _popup.PopupEntity(Loc.GetString("wg-long-breath-silent"), ent, ent);
        args.Cancel();
    }

    // The text stays, as for someone muted: it only makes no sound.
    private void OnEmote(Entity<WGLongBreathComponent> ent, ref EmoteEvent args)
    {
        if (!args.Handled && _breath.IsHolding(ent) && args.Emote.Category.HasFlag(EmoteCategory.Vocal))
            args.Handled = true;
    }

    // Under water it is the same lungful a swimmer already holds, so what that has cost comes off.
    private void OnHeld(Entity<WGLongBreathComponent> ent, ref WGBreathHeldEvent args)
    {
        if (!IsDiving(ent) || !TryComp<WGHeldBreathComponent>(ent, out var breath) || !TryComp<StaminaComponent>(ent, out var stamina))
            return;

        var spent = stamina.CritThreshold - WGSwimming.Reserve(stamina);
        _breath.Spend((ent, breath), TimeSpan.FromSeconds(spent / SwimmerEffort));
    }

    private void OnReleased(Entity<WGLongBreathComponent> ent, ref WGBreathReleasedEvent args)
    {
        // Let go under water, the lungful is gone: without this the swimmer's own breath would start afresh.
        if (IsDiving(ent) && TryComp<RespiratorComponent>(ent, out var respirator) && respirator.Saturation > respirator.SuffocationThreshold)
            _respirator.UpdateSaturation(ent, respirator.SuffocationThreshold - respirator.Saturation, respirator);

        if (_mobState.IsAlive(ent))
            _stun.TrySlowdown(ent, ent.Comp.WindedTime, true);
    }

    /// <summary>Whether its head is under water with no tank to breathe from.</summary>
    private bool IsDiving(EntityUid uid)
    {
        return _water.HeadUnder(uid, _water.Contact(uid)) && !_internals.AreInternalsWorking(uid);
    }
}
