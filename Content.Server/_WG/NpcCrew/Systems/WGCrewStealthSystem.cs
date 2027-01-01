using Content.Server._WG.Numob;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stealth.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// What NPC crews can't see: a ship with its IFF hidden (a cloak), and a stealthed mob, which numob's senses judge
/// (<see cref="MobSensesSystem.IsStealthed"/>). Either is seen again for a while after a hostile act: hurting, robbing
/// or shooting, which numob is told of (<see cref="MobSensesSystem.Reveal"/>), or firing on a ship.
/// </summary>
public sealed partial class WGCrewStealthSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobSensesSystem _senses = default!;

    /// <summary>How long a stealthed mob stays seen after its last hostile act.</summary>
    public static readonly TimeSpan MobRevealTime = TimeSpan.FromSeconds(60);

    /// <summary>How long a cloaked ship stays seen after its last hostile act.</summary>
    public static readonly TimeSpan ShipRevealTime = TimeSpan.FromSeconds(120);

    /// <summary>Cloaked ships seen until the time, after a hostile act.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _revealed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StealthComponent, ShotAttemptedEvent>(OnShotAttempted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _revealed.Clear());
    }

    private void OnShotAttempted(Entity<StealthComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Comp.Enabled)
            Reveal(ent);
    }

    /// <summary>Whether NPC crews can't see a ship: its IFF is hidden and it has done nothing hostile lately.</summary>
    public bool ShipUnseen(EntityUid grid)
    {
        return TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0 && !Revealed(grid);
    }

    /// <summary>Visibility below which a mob is stealthed to a viewer with no senses of its own: numob's default.</summary>
    public const float StealthThreshold = 0.5f;

    /// <summary>Whether numob counts a mob as stealthed to a crew: its stealth hides it and it is not revealed.</summary>
    public bool Unseen(EntityUid mob) => _senses.IsStealthed(mob, StealthThreshold);

    /// <summary>Shows a mob to numob, so to every crew, for <see cref="MobRevealTime"/>.</summary>
    public void Reveal(EntityUid mob) => _senses.Reveal(mob, _timing.CurTime + MobRevealTime);

    /// <summary>Shows a ship to every crew for <see cref="ShipRevealTime"/>.</summary>
    public void RevealShip(EntityUid grid) => _revealed[grid] = _timing.CurTime + ShipRevealTime;

    private bool Revealed(EntityUid uid)
    {
        if (!_revealed.TryGetValue(uid, out var until))
            return false;

        if (_timing.CurTime < until)
            return true;

        _revealed.Remove(uid);
        return false;
    }
}
