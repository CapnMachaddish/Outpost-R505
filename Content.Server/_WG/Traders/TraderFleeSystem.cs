using Content.Server._WG.Numob;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Traders;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;

namespace Content.Server._WG.Traders;

/// <summary>
/// A killable trader has no weapon and never fights. Hurt, he stops trading with whoever did it and never trades with
/// them again. Hurt or frightened, he is spooked: his numob wary state (the Traders family's <c>WGTraderWary</c>)
/// startles at the threat and the flee branches of <c>WGTraderCompound</c> run him off.
/// </summary>
public sealed partial class TraderFleeSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobWarySystem _wary = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TraderSystem _trader = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Before the wound system cancels the hit and loses who threw it. Crew friendly fire orders itself before
        // this, so a hit it cancels never spooks him.
        SubscribeLocalEvent<TraderComponent, BeforeDamageChangedEvent>(OnBeforeDamage,
            before: [typeof(WoundDamageRoutingSystem)]);
    }

    private void OnBeforeDamage(Entity<TraderComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!ent.Comp.Killable || args.Cancelled || !args.Damage.AnyPositive()
            || !_mobState.IsAlive(ent) || !_numob.TryAttacker(ent, args.Origin, out var attacker))
            return;

        Spook(ent, attacker, true);
    }

    /// <summary>
    /// Sends him running from <paramref name="threat"/>. One who <paramref name="hurt"/> him is never traded with again;
    /// one who only frightened him is. Startles his wary state even at someone of his own faction, which the wary
    /// system's own hit check would pass over.
    /// </summary>
    public void Spook(Entity<TraderComponent> ent, EntityUid threat, bool hurt)
    {
        var flee = EnsureComp<TraderFleeComponent>(ent);
        if (hurt)
            flee.Attackers.Add(threat);

        // Whoever he was serving, he is done.
        if (ent.Comp.Customer != null)
            _trader.EndConversation(ent, false);

        if (TryComp<MobWaryComponent>(ent, out var wary) && !TerminatingOrDeleted(threat))
            _wary.Startle((ent, wary), threat, _transform.GetMapCoordinates(threat), true, false);
    }

    /// <summary>Whether he is wary of something or running from it, and so has no mind for anything else.</summary>
    public bool IsSpooked(EntityUid trader)
    {
        return _wary.GetState(trader) != MobWaryState.Calm;
    }
}
