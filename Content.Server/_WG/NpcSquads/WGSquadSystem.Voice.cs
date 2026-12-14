using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.NpcSquads;

/// <summary>
/// What a squad's men say as things happen. Lines are Fluent strings numbered from 1 under wg-squad-(voice)-(kind)-(n);
/// every voice also says the common ones.
/// </summary>
public sealed partial class WGSquadSystem
{
    /// <summary>The least time between two lines from one mouth.</summary>
    private static readonly TimeSpan Breath = TimeSpan.FromSeconds(2.5);

    /// <summary>How long a squad waits before saying the same kind of thing again, in seconds; six where not listed.</summary>
    private static readonly Dictionary<string, float> Repeat = new()
    {
        ["contact"] = 14f,
        ["contact-player"] = 14f,
        ["taking-fire"] = 10f,
        ["hit"] = 4f,
        ["man-down"] = 5f,
        ["leader-down"] = 5f,
        ["kill"] = 4f,
        ["reloading"] = 5f,
        ["covering"] = 3f,
        ["moving"] = 4f,
        ["clear"] = 15f,
        ["idle"] = 25f,
        ["friendly-fire"] = 8f,
        ["more"] = 8f,
        ["outnumbered"] = 20f,
        ["lost"] = 20f,
    };

    /// <summary>Damage in one blow that counts as being hit, and that a man cries out at.</summary>
    private const float HitDamage = 5f;
    private const float BadHitDamage = 22f;

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private InventorySystem _inventory = default!;

    /// <summary>Players who have killed a squad's man this round, and how many: the squads know them on sight after.</summary>
    private readonly Dictionary<EntityUid, int> _marked = new();

    private readonly Dictionary<(string Voice, string Kind), List<string>> _lines = new();
    private readonly List<(TimeSpan At, EntityUid Squad, EntityUid Speaker, string Kind)> _replies = new();

    private void InitializeVoice()
    {
        SubscribeLocalEvent<WGSquadMemberComponent, DamageChangedEvent>(OnMemberDamaged);
        SubscribeLocalEvent<WGSquadMemberComponent, MobStateChangedEvent>(OnMemberState);
        SubscribeLocalEvent<WGSquadMemberComponent, WGCrewActionEvent>(OnMemberAction);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _marked.Clear());
    }

    /// <summary>How many of the squads' men a player has killed this round.</summary>
    public int KillsBy(EntityUid player) => _marked.GetValueOrDefault(player);

    /// <summary>What a marked player is known by: what they wear over everything, else on the head, else nothing.</summary>
    private string? Wearing(EntityUid player)
    {
        foreach (var slot in new[] { "outerClothing", "head", "jumpsuit" })
        {
            if (_inventory.TryGetSlotEntity(player, slot, out var worn))
                return Name(worn.Value);
        }

        return null;
    }

    /// <summary>
    /// Has a man say a line of a kind unless he can't speak, is out of breath or the squad just said it; forced lines
    /// skip the waits. Returns whether he spoke.
    /// </summary>
    public bool Bark(Entity<WGSquadComponent> squad, EntityUid? speaker, string kind, bool force = false, params (string, object)[] args)
    {
        if (speaker is not { } uid || TerminatingOrDeleted(uid) || !_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid)
            || !TryComp<WGSquadMemberComponent>(uid, out var member))
            return false;

        var now = _timing.CurTime;
        if (!force && (now < member.NextBark
                || squad.Comp.Spoken.TryGetValue(kind, out var last) && now < last + TimeSpan.FromSeconds(Repeat.GetValueOrDefault(kind, 6f))))
            return false;

        var lines = Lines(squad.Comp.Voice, kind);
        if (lines.Count == 0)
            return false;

        member.NextBark = now + Breath;
        squad.Comp.Spoken[kind] = now;
        _chat.TrySendInGameICMessage(uid, _loc.GetString(_random.Pick(lines), args), InGameICChatType.Speak, hideChat: false,
            hideLog: true, checkRadioPrefix: false);
        return true;
    }

    /// <summary>Has another man answer a moment later, as men do: "Reloading!", "Covering!".</summary>
    public void Reply(Entity<WGSquadComponent> squad, EntityUid speaker, string kind, float seconds)
    {
        _replies.Add((_timing.CurTime + TimeSpan.FromSeconds(seconds), squad, speaker, kind));
    }

    /// <summary>A squadmate near enough to have heard, other than the man himself.</summary>
    private EntityUid? Mate(Entity<WGSquadComponent> squad, EntityUid except, float range = 12f)
    {
        var at = _transform.GetWorldPosition(except);
        var near = new List<EntityUid>();
        foreach (var uid in squad.Comp.Members)
        {
            if (uid != except && !TerminatingOrDeleted(uid) && _mobs.IsAlive(uid)
                && (_transform.GetWorldPosition(uid) - at).Length() <= range)
                near.Add(uid);
        }

        return near.Count == 0 ? null : _random.Pick(near);
    }

    /// <summary>Every line of a kind a voice has, its own and the common ones, read from Fluent once.</summary>
    private List<string> Lines(string voice, string kind)
    {
        if (_lines.TryGetValue((voice, kind), out var lines))
            return lines;

        lines = new List<string>();
        foreach (var set in voice == "common" ? new[] { "common" } : new[] { voice, "common" })
        {
            for (var n = 1; _loc.HasString($"wg-squad-{set}-{kind}-{n}"); n++)
            {
                lines.Add($"wg-squad-{set}-{kind}-{n}");
            }
        }

        _lines[(voice, kind)] = lines;
        return lines;
    }

    private void UpdateVoice(TimeSpan now)
    {
        for (var i = _replies.Count - 1; i >= 0; i--)
        {
            var (at, squad, speaker, kind) = _replies[i];
            if (now < at)
                continue;

            _replies.RemoveAt(i);
            if (TryComp<WGSquadComponent>(squad, out var comp))
                Bark((squad, comp), speaker, kind);
        }
    }

    /// <summary>Trench talk, when nothing is happening.</summary>
    private void Chatter(Entity<WGSquadComponent> squad, List<EntityUid> men, TimeSpan now)
    {
        if (squad.Comp.Posture != WGSquadPosture.Calm || now < squad.Comp.NextIdle)
            return;

        squad.Comp.NextIdle = now + TimeSpan.FromSeconds(_random.NextFloat(50f, 120f));
        var speaker = _random.Pick(men);
        if (Bark(squad, speaker, "idle") && men.Count > 1 && _random.Prob(0.5f) && Mate(squad, speaker, 6f) is { } mate)
            Reply(squad, mate, "idle-reply", _random.NextFloat(2.5f, 4f));
    }

    /// <summary>
    /// A man is hit: he says so, the squad counts itself under fire, and every man learns of a shooter nobody had seen.
    /// </summary>
    private void OnMemberDamaged(Entity<WGSquadMemberComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || !TryComp<WGSquadComponent>(ent.Comp.Squad, out var comp))
            return;

        var amount = delta.GetTotal().Float();
        if (amount < HitDamage)
            return;

        var squad = new Entity<WGSquadComponent>(ent.Comp.Squad, comp);
        var now = _timing.CurTime;
        ent.Comp.LastHit = now;

        if (args.Origin is { } origin && origin != ent.Owner && !TerminatingOrDeleted(origin))
        {
            // One of his own side shot him.
            if (TryComp<NpcFactionMemberComponent>(origin, out var theirs) && TryComp<NpcFactionMemberComponent>(ent, out var ours)
                && _factions.IsEntityFriendly((ent.Owner, ours), (origin, theirs)))
            {
                Bark(squad, ent, "friendly-fire");
                return;
            }

            var unseen = comp.EnemiesSeen == 0;
            comp.ContactAt = now;
            comp.EnemyAt = _transform.GetWorldPosition(origin);
            comp.EnemyKnown = true;
            foreach (var uid in comp.Members)
            {
                if (TryComp<WGCrewComponent>(uid, out var crew))
                    crew.RadioSightings[origin] = now;
            }

            if (unseen && Bark(squad, ent, "taking-fire"))
                return;
        }

        if (amount >= BadHitDamage)
        {
            if (Bark(squad, ent, "hit") && Mate(squad, ent) is { } mate)
                Reply(squad, mate, "hit-reply", 1.2f);
        }
    }

    /// <summary>A man goes down: whoever is near calls it, and the leader's fall is called as that.</summary>
    private void OnMemberState(Entity<WGSquadMemberComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive || args.OldMobState != MobState.Alive
            || !TryComp<WGSquadComponent>(ent.Comp.Squad, out var comp))
            return;

        var squad = new Entity<WGSquadComponent>(ent.Comp.Squad, comp);
        ent.Comp.MoveOrder = null;
        // A player who drops a man is remembered by every squad for the rest of the round.
        if (args.Origin is { } killer && HasComp<ActorComponent>(killer))
            _marked[killer] = _marked.GetValueOrDefault(killer) + 1;

        if (Mate(squad, ent) is not { } mate)
            return;

        Bark(squad, mate, comp.Leader == ent.Owner ? "leader-down" : "man-down", false, ("name", Name(ent)));
    }

    /// <summary>What his own brain reports doing, in the squad's voice.</summary>
    private void OnMemberAction(Entity<WGSquadMemberComponent> ent, ref WGCrewActionEvent args)
    {
        if (!TryComp<WGSquadComponent>(ent.Comp.Squad, out var comp))
            return;

        var squad = new Entity<WGSquadComponent>(ent.Comp.Squad, comp);
        switch (args.Action)
        {
            case "reload":
                if (Bark(squad, ent, "reloading") && Mate(squad, ent) is { } mate)
                    Reply(squad, mate, "covering", 0.7f);
                break;
            case "empty":
                Bark(squad, ent, "empty");
                break;
            case "fallback":
                Bark(squad, ent, "hit");
                break;
        }
    }

    /// <summary>The leader's signal as an assault goes in: a whistle, and the word.</summary>
    public void Signal(Entity<WGSquadComponent> squad, SoundSpecifier? sound, string kind)
    {
        if (squad.Comp.Leader is not { } leader || TerminatingOrDeleted(leader))
            return;

        if (sound != null)
            _audio.PlayPvs(sound, leader);
        Bark(squad, leader, kind, force: true);
    }
}
