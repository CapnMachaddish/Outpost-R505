using System.Linq;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Shared._WG.RaceSkrell.Relic;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSkrell.Relic;

/// <summary>
/// Hear the Relic: a Skrell feels the general nature of one sealed part of an artifact, or counts as the trigger of one lock.
/// A lock can be answered only where and when a player could have triggered it by hand, and the rest of a deep part's locks
/// still have to be done in time.
/// </summary>
public sealed partial class WGSkrellRelicSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedXenoArtifactSystem _artifacts = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;

    private static readonly VerbCategory ListenCategory = new("wg-relic-verb-listen", "/Textures/_WG/FontAwesome/Solid/ear-listen.svg.192dpi.png");
    private static readonly VerbCategory AnswerCategory = new("wg-relic-verb-answer", "/Textures/_WG/FontAwesome/Solid/lock-open.svg.192dpi.png");

    private const string ListenLight = "WGSkrellRelicLight";
    private const string AnswerLight = "WGSkrellRelicAnswerLight";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellRelicEarComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSkrellRelicEarComponent, WGSkrellRelicDoAfterEvent>(OnDone);
        SubscribeLocalEvent<WGSkrellAnsweredRelicComponent, ArtifactUnlockingFinishedEvent>(OnUnlockingFinished);
    }

    private void OnGetVerbs(Entity<WGSkrellRelicEarComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<XenoArtifactComponent>(args.Target, out var artifact))
            return;

        var target = args.Target;
        foreach (var node in _artifacts.GetAllNodes((target, artifact)).OrderBy(node => _artifacts.GetNodeId(node)))
        {
            // The parts in reach: sealed ones next in line, and opened ones whose lock a deeper part needs again.
            if (!_artifacts.CanUnlockNode((node, node.Comp)))
                continue;

            var name = Loc.GetString("wg-relic-verb-part", ("part", _artifacts.GetNodeId(node)));
            var uid = node.Owner;
            if (node.Comp.Locked)
            {
                args.Verbs.Add(new InnateVerb
                {
                    Text = name,
                    Category = ListenCategory,
                    Act = () => TryBegin(ent, target, uid, false),
                });
            }

            args.Verbs.Add(new InnateVerb
            {
                Text = name,
                Category = AnswerCategory,
                Act = () => TryBegin(ent, target, uid, true),
            });
        }
    }

    /// <summary>Begins to listen to a part or to answer its lock, or tells the Skrell why not.</summary>
    public bool TryBegin(Entity<WGSkrellRelicEarComponent> ent, EntityUid artifact, EntityUid node, bool answer)
    {
        if (Refusal(ent, artifact, node, answer) is { } reason)
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, answer ? ent.Comp.AnswerTime : ent.Comp.ListenTime,
            new WGSkrellRelicDoAfterEvent(GetNetEntity(node), answer), ent, target: artifact)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 1.5f,
        });
        if (started)
        {
            // The relic lights up under the hand, so that everyone near knows something is going on and can step back.
            ent.Comp.Light = SpawnAttachedTo(answer ? AnswerLight : ListenLight, new EntityCoordinates(artifact, default));
            _popup.PopupEntity(Loc.GetString(answer ? "wg-relic-answer-start" : "wg-relic-listen-start"), ent, ent);
            _popup.PopupEntity(Loc.GetString("wg-relic-start-others", ("skrell", Identity.Entity(ent, EntityManager)), ("relic", artifact)),
                ent, Filter.PvsExcept(ent), true);
        }

        return started;
    }

    private string? Refusal(EntityUid uid, EntityUid artifact, EntityUid node, bool answer)
    {
        if (!_minds.CanUse(uid, answer ? WGSkrellPower.AnswerRelic : WGSkrellPower.HearRelic, out var numbers, out var reason))
            return reason;

        if (_minds.CannotTouch(uid, artifact, numbers) is { } far)
            return far;

        if (!TryComp<XenoArtifactComponent>(artifact, out var relic) || !TryComp<XenoArtifactNodeComponent>(node, out var part)
            || part.Attached != artifact || !_artifacts.CanUnlockNode((node, part)) || !answer && !part.Locked)
            return Loc.GetString("wg-relic-changed");

        if (!answer)
            return null;

        // The same limits as for a trigger done by hand.
        if (_artifacts.IsOnProtectedGrid(artifact))
            return Loc.GetString("wg-relic-protected");

        if (_timing.CurTime < relic.NextUnlockTime)
            return Loc.GetString("wg-relic-resting");

        return TryComp<XenoArtifactUnlockingComponent>(artifact, out var unlocking)
               && unlocking.TriggeredNodeIndexes.Contains(_artifacts.GetIndex((artifact, relic), node))
            ? Loc.GetString("wg-relic-answered")
            : null;
    }

    private void OnDone(Entity<WGSkrellRelicEarComponent> ent, ref WGSkrellRelicDoAfterEvent args)
    {
        if (ent.Comp.Light is { } light && !TerminatingOrDeleted(light))
            QueueDel(light);

        ent.Comp.Light = null;
        if (args.Handled || args.Cancelled || args.Target is not { } artifact || !TryGetEntity(args.Node, out var found)
            || found is not { } node)
            return;

        args.Handled = true;
        if (Refusal(ent, artifact, node, args.Answer) is { } reason)
        {
            _popup.PopupEntity(reason, ent, ent);
            return;
        }

        var power = args.Answer ? WGSkrellPower.AnswerRelic : WGSkrellPower.HearRelic;
        _minds.Pay(ent, _minds.GetNumbers(ent.Owner, power)?.Water ?? 0f);
        _minds.StartWait(ent.Owner, power);
        if (args.Answer)
            Answer(ent, (artifact, Comp<XenoArtifactComponent>(artifact)), (node, Comp<XenoArtifactNodeComponent>(node)));
        else
            Feel(ent, artifact, node);
    }

    // The others see it stir, and have to ask what the Skrell felt.
    private void Feel(EntityUid uid, EntityUid artifact, EntityUid node)
    {
        _popup.PopupEntity(Loc.GetString(GetFeeling(node)), uid, uid, PopupType.Large);
        _popup.PopupEntity(Loc.GetString("wg-relic-listen-others", ("relic", artifact)), artifact, Filter.PvsExcept(uid), true);
        _depth.Gain(uid, WGSkrellInsight.RelicHeard);
    }

    private void Answer(EntityUid uid, Entity<XenoArtifactComponent> artifact, Entity<XenoArtifactNodeComponent> node)
    {
        _artifacts.TriggerXenoArtifact(artifact, node);
        var answered = EnsureComp<WGSkrellAnsweredRelicComponent>(artifact);
        answered.Locks.Add(_artifacts.GetIndex(artifact, node));
        answered.By.Add(uid);
        _popup.PopupEntity(Loc.GetString("wg-relic-answer-done"), uid, uid);
    }

    /// <summary>What a part feels like. Its kind only, never the effect itself.</summary>
    public LocId GetFeeling(EntityUid node)
    {
        if (MetaData(node).EntityPrototype?.ID is { } effect)
        {
            foreach (var nature in _proto.EnumeratePrototypes<WGRelicNaturePrototype>())
            {
                if (nature.Effects.Contains(effect))
                    return nature.Feeling;
            }
        }

        return "wg-relic-feeling-unclear";
    }

    // Whatever opened, or didn't, the answers were for this one attempt.
    private void OnUnlockingFinished(Entity<WGSkrellAnsweredRelicComponent> ent, ref ArtifactUnlockingFinishedEvent args)
    {
        if (args.UnlockedNode is { } opened && TryComp<XenoArtifactComponent>(ent, out var artifact)
            && TryComp<XenoArtifactNodeComponent>(opened, out var node))
        {
            var index = _artifacts.GetIndex((ent, artifact), opened);
            if (ent.Comp.Locks.Contains(index) || _artifacts.GetPredecessorNodes((ent, artifact), index).Overlaps(ent.Comp.Locks))
            {
                EnsureComp<WGSkrellOpenedNodeComponent>(opened);
                _artifacts.UpdateNodeResearchValue((opened, node));
                Dirty(opened, node);
                foreach (var skrell in ent.Comp.By)
                {
                    _depth.Gain(skrell, WGSkrellInsight.RelicOpened);
                }
            }
        }

        RemCompDeferred<WGSkrellAnsweredRelicComponent>(ent);
    }
}
