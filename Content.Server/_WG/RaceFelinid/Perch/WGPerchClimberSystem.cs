using System.Linq;
using Content.Server._WG.Perch;
using Content.Shared._WG.RaceFelinid;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFelinid.Perch;

/// <summary>Climbs onto tall furniture to sit there.</summary>
[RegisterComponent, Access(typeof(WGPerchClimberSystem))]
public sealed partial class WGPerchClimberComponent : Component
{
    /// <summary>How long the climb takes.</summary>
    [DataField]
    public TimeSpan ClimbTime = TimeSpan.FromSeconds(2);

    /// <summary>How close the furniture has to be, in tiles.</summary>
    [DataField]
    public float Reach = 1.2f;
}

/// <summary>A Felinid's way up onto a perch: two seconds of climbing with both hands empty. The sitting is the Perch module's.</summary>
public sealed partial class WGPerchClimberSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGFelinidBodySystem _body = default!;
    [Dependency] private WGPerchSystem _perch = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-up.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPerchClimberComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGPerchClimberComponent, WGClimbPerchDoAfterEvent>(OnClimbed);
    }

    private void OnGetVerbs(Entity<WGPerchClimberComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !_perch.IsFurniture(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-felinid-perch-verb"),
            Message = Loc.GetString("wg-felinid-perch-verb-message"),
            Icon = Icon,
            Act = () => TryClimb(ent, target),
        });
    }

    /// <summary>Starts climbing onto something, or says why not.</summary>
    public bool TryClimb(Entity<WGPerchClimberComponent> ent, EntityUid spot)
    {
        if (!CanClimb(ent, spot))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.ClimbTime, new WGClimbPerchDoAfterEvent(), ent, target: spot)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private bool CanClimb(Entity<WGPerchClimberComponent> ent, EntityUid spot)
    {
        if (!_perch.IsFurniture(spot) || !_body.CanAct(ent))
            return false;

        var refusal = _perch.WhyNot(ent, spot);
        if (refusal == null && _hands.EnumerateHeld(ent).Any())
            refusal = "wg-felinid-perch-hands";
        if (refusal == null && !_interaction.InRangeUnobstructed(ent.Owner, spot, ent.Comp.Reach))
            refusal = "wg-felinid-refuse-far";
        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
        return false;
    }

    private void OnClimbed(Entity<WGPerchClimberComponent> ent, ref WGClimbPerchDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } spot || TerminatingOrDeleted(spot))
            return;

        args.Handled = true;
        if (CanClimb(ent, spot) && _perch.TrySit(ent, spot, _transform.GetMoverCoordinates(ent)))
            _popup.PopupEntity(Loc.GetString("wg-felinid-perch-up", ("user", Identity.Entity(ent, EntityManager)), ("spot", spot)), ent);
    }
}
