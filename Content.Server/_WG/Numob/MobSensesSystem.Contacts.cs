namespace Content.Server._WG.Numob;

/// <summary>A tracked contact has left every living member's memory.</summary>
[ByRefEvent]
public readonly record struct MobGroupContactLostEvent(MobGroupKey Group, EntityUid Hostile);

public sealed partial class MobSensesSystem
{
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private MobGrenadeSystem _grenades = default!;

    private readonly HashSet<(MobGroupKey Group, EntityUid Hostile)> _trackedContacts = new();
    private readonly List<(MobGroupKey Group, EntityUid Hostile)> _lostContacts = new();
    private TimeSpan _nextContacts;

    /// <summary>Opt in to neutral sightings without adding visitors to hostile memory or weakening stealth.</summary>
    public bool SeesVisitor(EntityUid viewer, EntityUid visitor, float range, float threshold, bool ignoreStealth = false)
    {
        return !TerminatingOrDeleted(visitor)
            && (ignoreStealth || !IsStealthed(visitor, CompOrNull<MobSensesComponent>(viewer)?.StealthThreshold ?? threshold))
            && CanSeeEntity(viewer, visitor, range);
    }

    /// <summary>Hold a target inside a pending blast or one that would draw a breathing mob into unsafe air.</summary>
    public bool UnsafePursuit(EntityUid mob, EntityUid target)
    {
        var tolerance = CompOrNull<MobEvaComponent>(mob)?.FoulAir ?? 1f;
        return UnsafeTarget(mob, target, !_eva.IsImmune(mob) && _eva.InBreathableAir(mob, tolerance), tolerance);
    }

    private bool UnsafeTarget(EntityUid mob, EntityUid target, bool needsAir, float tolerance) =>
        _grenades.BlastHeld(target) || needsAir && !_eva.CanBreatheAt(mob, Transform(target), tolerance);

    /// <summary>Request one group loss event. Repeated reports share the same watch.</summary>
    public void TrackContact(MobGroupKey group, EntityUid hostile) => _trackedContacts.Add((group, hostile));

    private void CheckContacts()
    {
        if (_trackedContacts.Count == 0 || _timing.CurTime < _nextContacts)
            return;

        _nextContacts = _timing.CurTime + TimeSpan.FromSeconds(1);
        _lostContacts.Clear();
        foreach (var contact in _trackedContacts)
        {
            var known = false;
            foreach (var member in _groups.Members(contact.Group))
            {
                if (!_mobState.IsAlive(member) || GetKnown(member, contact.Hostile) == null)
                    continue;
                known = true;
                break;
            }

            if (!known || TerminatingOrDeleted(contact.Hostile))
                _lostContacts.Add(contact);
        }

        foreach (var contact in _lostContacts)
        {
            _trackedContacts.Remove(contact);
            var lost = new MobGroupContactLostEvent(contact.Group, contact.Hostile);
            RaiseLocalEvent(ref lost);
        }
    }
}
