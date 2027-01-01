using Content.Server.Carrying;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceOni.OneArm;
using Content.Shared.Carrying;
using Content.Shared.Hands.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.OneArm;

/// <summary>Offers the choice to carry someone on one arm, which leaves the other hand free and is a little slower.</summary>
public sealed partial class WGOneArmCarrySystem : EntitySystem
{
    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/users.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOneArmCarrierComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGOnOneArmComponent, CarryDoAfterEvent>(OnPickedUp, after: new[] { typeof(CarryingSystem) });
    }

    private void OnGetVerbs(Entity<WGOneArmCarrierComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var patient = args.Target;
        if (!args.CanInteract || !args.CanAccess || patient == ent.Owner || HasComp<CarryingComponent>(ent)
            || HasComp<BeingCarriedComponent>(ent) || HasComp<BeingCarriedComponent>(patient) || !CanHold(ent, patient)
            || !_carrying.WgNeedsBothArms(ent, patient))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, patient),
            Text = Loc.GetString("wg-oni-one-arm-verb"),
            Message = Loc.GetString("wg-oni-one-arm-verb-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Whether someone is light enough for one of this carrier's arms.</summary>
    public bool CanHold(Entity<WGOneArmCarrierComponent> ent, EntityUid patient)
    {
        return _config.GetCVar(CharacterSizeCVars.Handling) && HasComp<CarriableComponent>(patient)
               && TryComp<PhysicsComponent>(ent, out var actor) && TryComp<PhysicsComponent>(patient, out var body)
               && body.Mass > 0f && actor.Mass >= body.Mass * ent.Comp.Ratio;
    }

    /// <summary>Begins to pick someone up on one arm, or says why not.</summary>
    public bool TryStart(Entity<WGOneArmCarrierComponent> ent, EntityUid patient)
    {
        if (!TryComp<HandsComponent>(ent, out var hands) || hands.CountFreeHands() < 1)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-one-arm-hands"), ent, ent);
            return false;
        }

        if (CanHold(ent, patient) && _carrying.WgStartOneArm(ent, patient))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-oni-one-arm-no"), ent, ent);
        return false;
    }

    /// <summary>Runs once the usual pickup has: the choice holds for this carry only.</summary>
    private void OnPickedUp(Entity<WGOnOneArmComponent> ent, ref CarryDoAfterEvent args)
    {
        if (!ent.Comp.Lifted && !args.Cancelled && TryComp<BeingCarriedComponent>(ent, out var carried)
            && carried.Carrier == ent.Comp.Carrier)
            ent.Comp.Lifted = true;
        else
            RemComp<WGOnOneArmComponent>(ent);
    }
}
