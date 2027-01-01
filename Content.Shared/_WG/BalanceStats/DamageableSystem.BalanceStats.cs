namespace Content.Shared.Damage;

// The one hook of the fight statistics: damage done with a weapon, once per hit, after armor.
public sealed partial class DamageableSystem
{
    /// <summary>Told of every hit that names a weapon.</summary>
    /// <param name="target">What was hit.</param>
    /// <param name="applied">The damage it took after armor. Belongs to the caller; don't keep or change it.</param>
    /// <param name="origin">Who did it; for a hitscan, the gun.</param>
    /// <param name="tool">The blade, bullet, beam or thrown item.</param>
    public delegate void WGWeaponHitHandler(EntityUid target, DamageSpecifier applied, EntityUid? origin, EntityUid tool);

    /// <summary>Set by the server's fight statistics while they count; null on the client and when they are off.</summary>
    public WGWeaponHitHandler? WGWeaponHit;

    /// <summary>The damage last reported, to know it again.</summary>
    private DamageSpecifier? _wgReported;

    private void WGReportHit(EntityUid target, DamageSpecifier? applied, EntityUid? origin, EntityUid? tool)
    {
        if (WGWeaponHit == null || tool is not { } weapon || applied == null)
            return;

        // A shield or a thick hide deals the hit anew and hands that result back, so the same one comes by twice.
        if (ReferenceEquals(applied, _wgReported))
            return;

        _wgReported = applied;
        WGWeaponHit(target, applied, origin, weapon);
    }
}
