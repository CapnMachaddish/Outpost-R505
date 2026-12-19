using System.Text;
using Content.Server._WG.MeridianTraits;
using Content.Server._WG.RMCCore.Deafness;
using Content.Server.Speech;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfmed.Body;

/// <summary>
/// Makes ears and tongues matter: a body that has a slot for one and nothing in it is deaf, or garbles its speech,
/// until the slot is filled. A body with no such slot, which is most species, is left alone. Eyes blind only a body
/// that lost a pair: slimes, dionae and skeletons have the slot and see without them.
/// </summary>
public sealed partial class WolfmedSenseOrganSystem : EntitySystem
{
    [Dependency] private DeafnessSystem _deafness = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    public const string EarsSlot = "ears";
    public const string TongueSlot = "tongue";
    public const string EyesSlot = "eyes";
    private const string DeafStatus = "Deaf";
    private const string UnconsciousStatus = "Unconscious";

    private static readonly TimeSpan UpkeepInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextUpkeep;

    /// <summary>
    /// Bodies that gained or lost an organ this tick. A body being built fills its slots one at a time, so each is
    /// looked at once, when it is done.
    /// </summary>
    private readonly HashSet<EntityUid> _changed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<OrganComponent, OrganAddedToBodyEvent>(OnOrganAdded);
        SubscribeLocalEvent<OrganComponent, OrganRemovedFromBodyEvent>(OnOrganRemoved);
        SubscribeLocalEvent<WolfmedMissingTongueComponent, AccentGetEvent>(OnAccent);
    }

    private void OnOrganAdded(Entity<OrganComponent> organ, ref OrganAddedToBodyEvent args) => _changed.Add(args.Body);

    private void OnOrganRemoved(Entity<OrganComponent> organ, ref OrganRemovedFromBodyEvent args)
    {
        _changed.Add(args.OldBody);
        if (HasComp<EyesComponent>(organ) && !TerminatingOrDeleted(args.OldBody))
            EnsureComp<WolfmedMissingEyesComponent>(args.OldBody);
    }

    private void OnAccent(Entity<WolfmedMissingTongueComponent> ent, ref AccentGetEvent args)
    {
        args.Message = Garble(args.Message);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_changed.Count > 0)
        {
            var changed = new List<EntityUid>(_changed);
            _changed.Clear();
            foreach (var body in changed)
            {
                Refresh(body);
            }
        }

        if (_timing.CurTime < _nextUpkeep)
            return;

        // Knockouts and expiring statuses take the deafness and blindness off outright, so they are put back.
        _nextUpkeep = _timing.CurTime + UpkeepInterval;
        var query = EntityQueryEnumerator<WolfmedMissingEarsComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            EnsureComp<DeafComponent>(uid);
        }

        var eyeless = EntityQueryEnumerator<WolfmedMissingEyesComponent>();
        while (eyeless.MoveNext(out var uid, out _))
        {
            EnsureComp<TemporaryBlindnessComponent>(uid);
        }
    }

    /// <summary>Reads a body's ear, tongue and eye slots and gives or lifts what an empty one does.</summary>
    private void Refresh(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp(body, out BodyComponent? comp))
            return;

        SetDeaf(body, IsMissing(body, comp, EarsSlot));
        SetTongueless(body, IsMissing(body, comp, TongueSlot));

        // EyesSystem blinds the body when the eyes go and lifts it when a working pair is in.
        if (!IsMissing(body, comp, EyesSlot))
            RemComp<WolfmedMissingEyesComponent>(body);
    }

    /// <summary>Whether the body has a slot of this name and every one it has is empty.</summary>
    private bool IsMissing(EntityUid body, BodyComponent comp, string slot)
    {
        var found = false;
        foreach (var (part, partComp) in _body.GetBodyChildren(body, comp))
        {
            if (!partComp.Organs.ContainsKey(slot))
                continue;

            if (_containers.TryGetContainer(part, SharedBodySystem.GetOrganContainerId(slot), out var container)
                && container.ContainedEntities.Count > 0)
                return false;

            found = true;
        }

        return found;
    }

    private void SetDeaf(EntityUid body, bool missing)
    {
        if (missing == HasComp<WolfmedMissingEarsComponent>(body))
            return;

        if (missing)
        {
            AddComp<WolfmedMissingEarsComponent>(body);
            if (!HasComp<DeafComponent>(body))
                _deafness.DoEarLossPopups(body, false);
            EnsureComp<DeafComponent>(body);
            return;
        }

        RemComp<WolfmedMissingEarsComponent>(body);
        // Deaf for another reason, which lifts its own.
        if (HasComp<WGPermanentDeafComponent>(body)
            || _status.HasStatusEffect(body, DeafStatus)
            || _status.HasStatusEffect(body, UnconsciousStatus))
            return;

        RemComp<DeafComponent>(body);
        _deafness.DoEarLossPopups(body, true);
    }

    private void SetTongueless(EntityUid body, bool missing)
    {
        if (missing == HasComp<WolfmedMissingTongueComponent>(body))
            return;

        if (missing)
            AddComp<WolfmedMissingTongueComponent>(body);
        else
            RemComp<WolfmedMissingTongueComponent>(body);

        _popup.PopupEntity(Loc.GetString(missing ? "wolfmed-tongue-lost" : "wolfmed-tongue-back"), body, body, PopupType.MediumCaution);
    }

    /// <summary>The words without the sounds a tongue makes; vowels and the sounds of the lips stay.</summary>
    public static string Garble(string message)
    {
        var garbled = new StringBuilder(message.Length);
        foreach (var letter in message)
        {
            var sound = char.ToLowerInvariant(letter) switch
            {
                't' or 'd' or 'l' or 'r' or 'j' or 'k' or 'g' or 'q' or 'c' => 'h',
                'n' => 'm',
                's' or 'x' => 'f',
                'z' => 'v',
                var other => other,
            };

            garbled.Append(char.IsUpper(letter) ? char.ToUpperInvariant(sound) : sound);
        }

        return garbled.ToString();
    }
}
