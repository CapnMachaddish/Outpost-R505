using Content.Shared._WG.Moyo;
using Content.Shared.Cuffs.Components;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The menu a Moyo picks its lights' mood from, and what a close look at them says. The mood stays until the Moyo
/// changes it. The client draws it (WGMoyoMoodGlowVisualsSystem).
/// </summary>
public sealed partial class WGMoyoMoodGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGMoyoMoodSystem _mood = default!;

    private static readonly WGMoyoMood[] Moods = Enum.GetValues<WGMoyoMood>();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoMoodGlowComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGMoyoMoodGlowComponent, ExaminedEvent>(OnExamined);
    }

    private void OnGetVerbs(Entity<WGMoyoMoodGlowComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User != ent.Owner)
            return;

        var category = new VerbCategory("wg-moyo-mood-menu", null);
        foreach (var mood in Moods)
        {
            args.Verbs.Add(new Verb
            {
                Category = category,
                Text = Loc.GetString($"wg-moyo-mood-{Key(mood)}"),
                Disabled = mood == ent.Comp.Mood,
                Priority = -(int) mood,
                Act = () => TrySetMood(ent, mood),
            });
        }
    }

    /// <summary>Gives the lights a mood, if the Moyo is up, free and not changing it too fast.</summary>
    public bool TrySetMood(Entity<WGMoyoMoodGlowComponent> ent, WGMoyoMood mood)
    {
        if (TerminatingOrDeleted(ent) || !Enum.IsDefined(mood) || mood == ent.Comp.Mood)
            return false;

        if (!_mobState.IsAlive(ent) || _standing.IsDown(ent) ||
            TryComp(ent, out CuffableComponent? cuffs) && !cuffs.CanStillInteract)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-mood-refused"), ent, ent);
            return false;
        }

        var now = _timing.CurTime;
        if (now < ent.Comp.NextChange)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-mood-wait"), ent, ent);
            return false;
        }

        ent.Comp.NextChange = now + ent.Comp.Cooldown;
        ent.Comp.Mood = mood;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString(_mood.IsLit(ent) ? $"wg-moyo-mood-{Key(mood)}-set" : "wg-moyo-mood-dark"), ent, ent);
        return true;
    }

    private void OnExamined(Entity<WGMoyoMoodGlowComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _mood.IsShowing(ent))
        {
            args.PushMarkup(Loc.GetString($"wg-moyo-mood-{Key(ent.Comp.Mood)}-examine",
                ("target", Identity.Entity(ent, EntityManager))));
        }
    }

    private static string Key(WGMoyoMood mood) => mood.ToString().ToLowerInvariant();
}