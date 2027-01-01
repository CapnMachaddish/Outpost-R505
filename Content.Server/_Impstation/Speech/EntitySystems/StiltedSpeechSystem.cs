// WOLFGATE(Speech): ported from Impstation (AGPL-3.0)

using System.Text.RegularExpressions;
using Content.Server._Impstation.Speech.Components;
using Content.Server.Speech; // the accent event is server-side here

namespace Content.Server._Impstation.Speech.EntitySystems;

public sealed partial class StiltedSpeechSystem : EntitySystem
{
    // @formatter:off
    private static readonly Regex RegexStartOfWord = new(@"(?:^|\s)([a-z])");
    // @formatter:on

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StiltedSpeechComponent, AccentGetEvent>(OnAccent);
    }

    private void OnAccent(Entity<StiltedSpeechComponent> entity, ref AccentGetEvent args)
    {
        var message = args.Message;

        // Capitalize the first letter of every word
        message = RegexStartOfWord.Replace(message, match => match.Value.ToUpper());

        args.Message = message;
    }
}
