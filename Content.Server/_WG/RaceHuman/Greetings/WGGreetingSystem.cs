using System.Linq;
using Content.Server._WG.Headshot;
using Content.Server._WG.PlayerAsk;
using Content.Shared._WG.RaceHuman.Greetings;
using Content.Shared._WG.Traits;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceHuman.Greetings;

/// <summary>Greets people by their race's custom. It is only text: nobody gains anything by it.</summary>
public sealed partial class WGGreetingSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private HeadshotSystem _headshot = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How long before the same two people can greet each other again.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(5);

    /// <summary>How long a greeting can be returned.</summary>
    private static readonly TimeSpan ReturnTime = TimeSpan.FromSeconds(30);

    private static readonly ProtoId<WGGreetingPrototype> Wave = "WGGreetingWave";
    private static readonly ProtoId<AlertPrototype> ReturnAlert = "WGGreetingReturn";

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/users.svg.192dpi.png"));

    private readonly Dictionary<ProtoId<SpeciesPrototype>, WGGreetingPrototype> _bySpecies = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HumanoidAppearanceComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGGreeterComponent, WGAskAcceptedEvent>(OnReturned);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadGreetings();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGGreetingPrototype>())
            LoadGreetings();
    }

    private void LoadGreetings()
    {
        _bySpecies.Clear();
        foreach (var greeting in _prototypes.EnumeratePrototypes<WGGreetingPrototype>())
        {
            if (greeting.Species is { } species)
                _bySpecies[species] = greeting;
        }
    }

    /// <summary>The custom of someone's race, or a wave if it has none or they hide who they are.</summary>
    public WGGreetingPrototype GetGreeting(EntityUid person)
    {
        return _headshot.IsFaceVisible(person) && TryComp<HumanoidAppearanceComponent>(person, out var humanoid) && _bySpecies.TryGetValue(humanoid.Species, out var greeting)
            ? greeting
            : _prototypes.Index(Wave);
    }

    private void OnGetVerbs(Entity<HumanoidAppearanceComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User
            || !HasComp<HumanoidAppearanceComponent>(args.Target) || !_mobState.IsAlive(args.Target))
            return;

        var target = args.Target;
        if (IsConcealed(ent, target))
        {
            args.Verbs.Add(MakeVerb("wg-greeting-verb", _prototypes.Index(Wave), null));
            return;
        }

        var own = GetGreeting(ent);
        var theirs = GetGreeting(target);
        if (!HasComp<WGMannersComponent>(ent) || own.ID == theirs.ID)
        {
            args.Verbs.Add(MakeVerb("wg-greeting-verb", own, null));
            return;
        }

        var category = new VerbCategory("wg-greeting-verb-category", null);
        args.Verbs.Add(MakeVerb("wg-greeting-verb-theirs", theirs, category));
        args.Verbs.Add(MakeVerb("wg-greeting-verb-own", own, category));

        InnateVerb MakeVerb(string text, WGGreetingPrototype greeting, VerbCategory? group)
        {
            return new InnateVerb
            {
                Text = Loc.GetString(text, ("greeting", Loc.GetString(greeting.Name))),
                Icon = Icon,
                Category = group,
                Act = () => TryGreet(ent, target, greeting.ID),
            };
        }
    }

    /// <summary>Greets someone, unless the two did so lately.</summary>
    public bool TryGreet(EntityUid user, EntityUid target, ProtoId<WGGreetingPrototype> greeting)
    {
        var greeter = EnsureComp<WGGreeterComponent>(user);
        if (greeter.Again.TryGetValue(target, out var again) && _timing.CurTime < again)
        {
            _popup.PopupEntity(Loc.GetString("wg-greeting-too-soon", ("target", Identity.Entity(target, EntityManager))), user, user);
            return false;
        }

        // Only the race's own custom, or anyone's for someone who knows them. A custom would give away a hidden race.
        if (IsConcealed(user, target))
            greeting = Wave;
        else if (greeting.Id != GetGreeting(user).ID && !HasComp<WGMannersComponent>(user))
            return false;

        SetCooldown(user, target);
        SetCooldown(target, user);
        greeter.Given[target] = greeting;
        ShowGreeting(user, target, greeting);
        _ask.TryAsk(user, target, ReturnAlert, ReturnTime, queue: true);
        return true;
    }

    private void OnReturned(Entity<WGGreeterComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ReturnAlert || !ent.Comp.Given.Remove(args.Asked, out var greeting))
            return;

        if (!_interaction.InRangeUnobstructed(args.Asked, ent.Owner) || !_blocker.CanInteract(args.Asked, ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-greeting-far", ("target", Identity.Entity(ent, EntityManager))), args.Asked, args.Asked);
            return;
        }

        ShowGreeting(args.Asked, ent, greeting);
    }

    private void SetCooldown(EntityUid person, EntityUid other)
    {
        var comp = EnsureComp<WGGreeterComponent>(person);
        var now = _timing.CurTime;
        foreach (var old in comp.Again.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
        {
            comp.Again.Remove(old);
            comp.Given.Remove(old);
        }

        comp.Again[other] = now + Cooldown;
    }

    private void ShowGreeting(EntityUid user, EntityUid target, ProtoId<WGGreetingPrototype> id)
    {
        var greeting = _prototypes.Index(id);
        if (IsConcealed(user, target) || greeting.Touch && (IsTouchAverse(user) || IsTouchAverse(target)))
            greeting = _prototypes.Index(Wave);

        var userName = ("user", (object) Identity.Entity(user, EntityManager));
        var targetName = ("target", (object) Identity.Entity(target, EntityManager));
        _popup.PopupEntity(Loc.GetString($"{greeting.Name}-self", userName, targetName), user, user);
        _popup.PopupEntity(Loc.GetString($"{greeting.Name}-target", userName, targetName), user, target);

        var others = Filter.PvsExcept(user, entityManager: EntityManager).RemovePlayerByAttachedEntity(target);
        _popup.PopupEntity(Loc.GetString($"{greeting.Name}-others", userName, targetName), user, others, true);
    }

    /// <summary>Whether either of the two hides who they are.</summary>
    private bool IsConcealed(EntityUid user, EntityUid target)
    {
        return !_headshot.IsFaceVisible(user) || !_headshot.IsFaceVisible(target);
    }

    private bool IsTouchAverse(EntityUid person)
    {
        return TryComp<WGTouchComponent>(person, out var touch) && touch.Averse;
    }
}
