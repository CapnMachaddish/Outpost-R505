using Content.Server.Medical;
using Content.Shared.Damage;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._WG.Wolfmed.Medical;

/// <summary>Gives ghosts a "Health scan" verb on anybody: the full health analyzer, to look at only.</summary>
public sealed partial class WolfmedGhostScanSystem : EntitySystem
{
    [Dependency] private HealthAnalyzerSystem _analyzer = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        // Broadcast, so it covers every mob without a component of its own.
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!HasComp<GhostComponent>(args.User) || HasComp<GhostComponent>(args.Target) ||
            !HasComp<MobStateComponent>(args.Target) || !HasComp<DamageableComponent>(args.Target))
            return;

        var (ghost, patient) = (args.User, args.Target);
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wolfmed-ghost-scan-verb"),
            Message = Loc.GetString("wolfmed-ghost-scan-verb-message"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/_WG/FontAwesome/Solid/stethoscope.svg.192dpi.png")),
            Act = () => _analyzer.GhostScan(ghost, patient),
        });
    }
}
