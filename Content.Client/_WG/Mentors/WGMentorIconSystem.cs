using Content.Shared._WG.Mentors;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Mentors;

/// <summary>
/// Draws the tier's crown plate over an on-duty mentor's head for a player who turned Mentor icons on, unless the
/// mentor turned their crown off.
/// </summary>
public sealed partial class WGMentorIconSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private static readonly ProtoId<SsdIconPrototype> Trainee = "WGMentorIconTrainee";
    private static readonly ProtoId<SsdIconPrototype> Mentor = "WGMentorIconMentor";
    private static readonly ProtoId<SsdIconPrototype> Senior = "WGMentorIconSenior";

    private bool _showIcons;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMentorMarkComponent, GetStatusIconsEvent>(OnGetStatusIcons);
        Subs.CVar(_cfg, MentorCVars.ShowIcons, show => _showIcons = show, true);
    }

    private void OnGetStatusIcons(Entity<WGMentorMarkComponent> ent, ref GetStatusIconsEvent args)
    {
        if (!_showIcons || !ent.Comp.ShowCrown || _mobState.IsDead(ent))
            return;

        var id = ent.Comp.Tier switch
        {
            MentorTier.Senior => Senior,
            MentorTier.Mentor => Mentor,
            _ => Trainee,
        };

        if (_prototypes.TryIndex(id, out var icon))
            args.StatusIcons.Add(icon);
    }
}
