using Content.Server._WG.HeldBreath;
using Content.Server._WG.Speech;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVox.ShutThroat;

/// <summary>
/// What a shut throat adds to a held breath: only a whisper gets out, fighting uses it up twice as fast, and under water
/// it takes the place of the breath a swimmer holds.
/// </summary>
public sealed partial class WGShutThroatSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private WGHeldBreathSystem _breath = default!;
    [Dependency] private WGLiquidSystem _water = default!;

    /// <summary>Stamina a swimmer's own held breath takes each second (<c>RespiratorSystem.Swimming</c>).</summary>
    private const float SwimmerEffort = 5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShutThroatComponent, WGQuietVoiceEvent>(OnQuietVoice);
        SubscribeLocalEvent<WGShutThroatComponent, MeleeAttackEvent>(OnMeleeAttack);
        SubscribeLocalEvent<WGShutThroatComponent, SelfBeforeGunShotEvent>(OnShoot);
        SubscribeLocalEvent<WGShutThroatComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGShutThroatComponent, WGBreathHeldEvent>(OnShut);
        SubscribeLocalEvent<WGShutThroatComponent, WGBreathReleasedEvent>(OnOpened);
    }

    // Under water it is the same lungful a swimmer already holds, so what that has cost comes off.
    private void OnShut(Entity<WGShutThroatComponent> ent, ref WGBreathHeldEvent args)
    {
        if (!IsDiving(ent) || !TryComp<WGHeldBreathComponent>(ent, out var breath) || !TryComp<StaminaComponent>(ent, out var stamina))
            return;

        var spent = stamina.CritThreshold - WGSwimming.Reserve(stamina);
        _breath.Spend((ent, breath), TimeSpan.FromSeconds(spent / SwimmerEffort));
    }

    // Opened under water, the lungful is gone: without this the swimmer's own breath would start afresh.
    private void OnOpened(Entity<WGShutThroatComponent> ent, ref WGBreathReleasedEvent args)
    {
        if (IsDiving(ent) && TryComp<RespiratorComponent>(ent, out var respirator) && respirator.Saturation > respirator.SuffocationThreshold)
            _respirator.UpdateSaturation(ent, respirator.SuffocationThreshold - respirator.Saturation, respirator);
    }

    /// <summary>Whether its head is under water with no tank to breathe from.</summary>
    private bool IsDiving(EntityUid uid)
    {
        return _water.HeadUnder(uid, _water.Contact(uid)) && !_internals.AreInternalsWorking(uid);
    }

    private void OnQuietVoice(Entity<WGShutThroatComponent> ent, ref WGQuietVoiceEvent args)
    {
        args.Quiet |= _breath.IsHolding(ent);
    }

    private void OnMeleeAttack(Entity<WGShutThroatComponent> ent, ref MeleeAttackEvent args)
    {
        Strain(ent);
    }

    private void OnShoot(Entity<WGShutThroatComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        Strain(ent);
    }

    // Only what someone or something did: bleeding, fire and bad air name no origin.
    private void OnDamaged(Entity<WGShutThroatComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.Origin is { } origin && origin != ent.Owner)
            Strain(ent);
    }

    /// <summary>Uses up as much breath again as a few seconds of fighting take. Running already does the same, and the two don't add up.</summary>
    private void Strain(Entity<WGShutThroatComponent> ent)
    {
        if (!_breath.IsHolding(ent) || !TryComp<WGHeldBreathComponent>(ent, out var breath) || IsRunning(ent))
            return;

        var now = _timing.CurTime;
        var from = ent.Comp.FightingUntil > now ? ent.Comp.FightingUntil : now;
        ent.Comp.FightingUntil = now + ent.Comp.FightTime;
        _breath.Spend((ent, breath), ent.Comp.FightingUntil - from);
    }

    private bool IsRunning(EntityUid uid)
    {
        return TryComp<InputMoverComponent>(uid, out var mover) && mover.Sprinting
               && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None;
    }
}
