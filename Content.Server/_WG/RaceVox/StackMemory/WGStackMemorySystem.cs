using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVox.StackMemory;

/// <summary>
/// A Vox's cortical stack keeps the last lines spoken aloud near it in its final minute, and forgets them as soon as the
/// Vox lives again in any way.
/// </summary>
public sealed partial class WGStackMemorySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _bodies = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // Ahead of the headsets, which clear the channel of a line they send on.
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke, before: new[] { typeof(HeadsetSystem), typeof(RadioSystem) });
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<WGStackMemoryComponent, OrganAddedToBodyEvent>(OnAdded);
        SubscribeLocalEvent<WGStackMemoryComponent, OrganRemovedFromBodyEvent>(OnRemoved);
        SubscribeLocalEvent<WGStackMemoryComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGStackMemoryComponent, ComponentShutdown>(OnShutdown);
        InitializePlayback();
    }

    #region Listening

    // Only what a living throat says aloud. A radio, a recorder and every other device has no mob state.
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || !args.Language.SpeechOverride.RequireSpeech
            || !HasComp<MobStateComponent>(args.Source) || _mobState.IsDead(args.Source))
            return;

        string? name = null;
        var query = EntityQueryEnumerator<WGStackMemoryComponent, OrganComponent>();
        while (query.MoveNext(out var uid, out var memory, out var organ))
        {
            if (memory.EndedAt != null || organ.Body is not { } body || !CanHear(body, args.Source)
                || !_mind.TryGetMind(body, out var mindId, out var mind) || mind.UserId is not { } player)
                continue;

            // What one player heard is never another's to give away.
            if (memory.Player != player)
                memory.Lines.Clear();

            memory.Player = player;
            memory.Mind = mindId;
            name ??= VoiceName(args.Source);
            memory.Lines.Add(new WGHeardLine(_timing.CurTime, name, args.Message, args.Language.ID));
            if (memory.Lines.Count > memory.MaxLines)
                memory.Lines.RemoveAt(0);
        }
    }

    private bool CanHear(EntityUid body, EntityUid source)
    {
        if (_mobState.IsDead(body) || HasComp<SleepingComponent>(body))
            return false;

        if (body == source)
            return true;

        return !HasComp<DeafComponent>(body)
               && _transform.InRange(Transform(body).Coordinates, Transform(source).Coordinates, ChatSystem.VoiceRange);
    }

    /// <summary>The name a voice goes by, so that a voice mask fools a stack as it fools a listener.</summary>
    private string VoiceName(EntityUid source)
    {
        var ev = new TransformSpeakerNameEvent(source, Name(source));
        RaiseLocalEvent(source, ev);
        return ev.VoiceName;
    }

    #endregion

    #region Ending and forgetting

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead && args.OldMobState != MobState.Dead)
            return;

        if (!TryComp<BodyComponent>(args.Target, out var body))
            return;

        foreach (var stack in _bodies.GetBodyOrganEntityComps<WGStackMemoryComponent>((args.Target, body)))
        {
            if (args.NewMobState == MobState.Dead)
                End((stack.Owner, stack.Comp1));
            else
                Wipe((stack.Owner, stack.Comp1));
        }
    }

    // A clone, a new brain in the same body or anything else that gives the same mind a living body again.
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) || !HasComp<MobStateComponent>(args.Entity) || _mobState.IsDead(args.Entity)
            || !_mind.TryGetMind(args.Player, out var mindId, out _))
            return;

        var query = EntityQueryEnumerator<WGStackMemoryComponent>();
        while (query.MoveNext(out var uid, out var memory))
        {
            if (memory.EndedAt != null && memory.Mind == mindId)
                Wipe((uid, memory));
        }
    }

    private void OnAdded(Entity<WGStackMemoryComponent> ent, ref OrganAddedToBodyEvent args)
    {
        Wipe(ent);
    }

    private void OnRemoved(Entity<WGStackMemoryComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        End(ent);
    }

    // A stack that thinks for a machine lives again too.
    private void OnInserted(Entity<WGStackMemoryComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (HasComp<BorgChassisComponent>(args.Container.Owner) || HasComp<MMIComponent>(args.Container.Owner))
            Wipe(ent);
    }

    private void OnShutdown(Entity<WGStackMemoryComponent> ent, ref ComponentShutdown args)
    {
        Withdraw(ent);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        WithdrawAll();
    }

    /// <summary>The Vox is dead or has lost its stack: what it heard in the last minute stays, and nothing is added.</summary>
    private void End(Entity<WGStackMemoryComponent> ent)
    {
        if (ent.Comp.EndedAt != null)
            return;

        var now = _timing.CurTime;
        ent.Comp.EndedAt = now;
        ent.Comp.Lines.RemoveAll(line => line.Time < now - ent.Comp.Kept);
    }

    /// <summary>Forgets everything, and stops asking about it.</summary>
    public void Wipe(Entity<WGStackMemoryComponent> ent)
    {
        Withdraw(ent);
        ent.Comp.Lines.Clear();
        ent.Comp.PlayedTo.Clear();
        ent.Comp.Player = null;
        ent.Comp.Mind = null;
        ent.Comp.EndedAt = null;
    }

    #endregion
}
