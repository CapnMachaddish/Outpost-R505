using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Gives a cyborg that spawned into a job its player's adult cyborg description, behind a button on the examine tooltip
/// that only players who may read adult descriptions get. The text never leaves the server otherwise.
/// </summary>
public sealed partial class WGBorgAdultDescriptionSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<WGBorgAdultDescriptionComponent, GetVerbsEvent<ExamineVerb>>(OnGetExamineVerbs);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (!HasComp<BorgChassisComponent>(args.Mob)
            || !GenitalProfileValidator.IsEligibleClamped(args.Profile.Age, args.Profile.Species, _prototypes))
            return;

        // Markup is stripped, as it is from the adult description.
        var text = FormattedMessage.RemoveMarkupPermissive(args.Profile.Genitals.BorgNsfwText).Trim();
        if (text.Length == 0)
            return;

        var description = EnsureComp<WGBorgAdultDescriptionComponent>(args.Mob);
        description.Text = text;
        description.Author = args.Player.UserId;
    }

    /// <summary>Whether the cyborg is played by whoever wrote its description. A chassis can get another player's brain.</summary>
    public bool IsAuthorAboard(Entity<WGBorgAdultDescriptionComponent> ent)
    {
        return TryComp<ActorComponent>(ent, out var actor) && actor.PlayerSession.UserId == ent.Comp.Author;
    }

    /// <summary>
    /// Whether the examiner may read it: adult content on for both, an adult examiner, and the cyborg's player present.
    /// A chassis has no SSD indicator, so presence is its attached player.
    /// </summary>
    public bool MayRead(EntityUid examiner, EntityUid borg)
    {
        return _consent.ExaminerMayRead(examiner)
               && (examiner == borg || _consent.HasMaster(borg) && HasComp<ActorComponent>(borg));
    }

    private void OnGetExamineVerbs(Entity<WGBorgAdultDescriptionComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        if (!IsAuthorAboard(ent) || !MayRead(args.User, ent) || Identity.Name(ent, EntityManager) != Name(ent))
            return;

        var user = args.User;
        var inRange = _examine.IsInDetailsRange(user, ent);
        args.Verbs.Add(new ExamineVerb
        {
            Act = () => _examine.SendExamineTooltip(user, ent, FormattedMessage.FromUnformatted(ent.Comp.Text), false, false),
            Text = Loc.GetString("wg-cyborg-adult-description-verb"),
            Category = VerbCategory.Examine,
            Disabled = !inRange,
            Message = inRange ? null : Loc.GetString("detail-examinable-verb-disabled"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/_WG/FontAwesome/Solid/eye-low-vision.svg.192dpi.png")),
        });
    }
}

/// <summary>A cyborg's adult description from its player's character. Server only.</summary>
[RegisterComponent, Access(typeof(WGBorgAdultDescriptionSystem))]
public sealed partial class WGBorgAdultDescriptionComponent : Component
{
    [DataField]
    public string Text = string.Empty;

    /// <summary>The player whose text it is. Shown only while they are the one in the chassis.</summary>
    [ViewVariables]
    public NetUserId Author;
}
