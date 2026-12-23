using System.Text.RegularExpressions;
using Content.Server.Speech;
using Content.Server.Temperature.Components;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;

namespace Content.Server._WG.RaceReptilian;

/// <summary>What a properly cold lizard sounds and looks like: dragged-out words and slow blinks.</summary>
public sealed partial class WGColdBloodedSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGReptilianLookSystem _look = default!;

    /// <summary>The first vowel of a word that has at least two more letters after it.</summary>
    private static readonly Regex LongVowel =
        new(@"\b([^\W\d_aeiou]*)([aeiou])(?=[^\W\d_]{2})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGColdBloodedComponent, AccentGetEvent>(OnAccent);
        SubscribeLocalEvent<WGColdBloodedComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Whether the body is alive and cold enough for it to show.</summary>
    public bool ShowsCold(Entity<WGColdBloodedComponent> ent)
    {
        return _mobState.IsAlive(ent) &&
               TryComp<TemperatureComponent>(ent, out var temperature) &&
               temperature.CurrentTemperature <= ent.Comp.ShowsBelow;
    }

    /// <summary>Slow speech: the first vowel of each longer word stretches, and commas become pauses.</summary>
    public static string Drag(string message)
    {
        return LongVowel.Replace(message, "$1$2$2$2").Replace(", ", "... ");
    }

    private void OnAccent(Entity<WGColdBloodedComponent> ent, ref AccentGetEvent args)
    {
        if (ShowsCold(ent))
            args.Message = Drag(args.Message);
    }

    private void OnExamined(Entity<WGColdBloodedComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ShowsCold(ent) && _look.ShowsEyes(ent))
            args.PushMarkup(Loc.GetString("wg-reptilian-cold-examine", ("target", Identity.Entity(ent, EntityManager))));
    }
}
