using Content.Server._Mono.AlertLevel;
using Content.Shared.GameTicking;

namespace Content.Server._WG.ColdWar;

/// <summary>When the faction bases' shields hold against any fire.</summary>
public enum WGPeaceShieldMode : byte
{
    /// <summary>While the war level is COLD.</summary>
    Auto,

    /// <summary>Whatever the war level.</summary>
    Hold,

    /// <summary>Never.</summary>
    Release,
}

/// <summary>
/// Decides whether a faction base's shield can be beaten down: not while the war level is COLD, unless an admin says
/// otherwise with <c>wgpeaceshields</c>. The shield code asks through <see cref="Holds"/>.
/// </summary>
public sealed partial class WGPeaceShieldSystem : EntitySystem
{
    [Dependency] private WarLevelSystem _warLevel = default!;

    /// <summary>The admins' switch, back to <see cref="WGPeaceShieldMode.Auto"/> each round.</summary>
    [ViewVariables]
    public WGPeaceShieldMode Mode;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Mode = WGPeaceShieldMode.Auto);
    }

    /// <summary>Whether a grid's shield can't be beaten down now.</summary>
    public bool Holds(EntityUid? grid)
    {
        if (grid is not { } uid || !HasComp<WGPeaceShieldComponent>(uid))
            return false;

        return Mode switch
        {
            WGPeaceShieldMode.Hold => true,
            WGPeaceShieldMode.Release => false,
            _ => !_warLevel.GetWarLevel(uid),
        };
    }
}
