using Content.Server._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Biotype;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Synthetics;

/// <summary>
/// Gives a body converted to the Synthetic biotype the Encoded Audio Language on top of its own, and takes it from one
/// made flesh again. IPCs, Synths, Protogens and cyborgs have it on their prototype, so they keep it whatever they are.
/// </summary>
public sealed partial class WGMachineLanguageSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private LanguageSystem _language = default!;

    private static readonly ProtoId<LanguagePrototype> Machine = "Machine";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBiotypeAppliedEvent>(OnBiotypeApplied);
    }

    private void OnBiotypeApplied(ref WGBiotypeAppliedEvent args)
    {
        // A body without languages of its own is understood by everyone, and would lose that by getting one.
        if (TerminatingOrDeleted(args.Mob) || !HasComp<LanguageKnowledgeComponent>(args.Mob))
            return;

        if (args.Biotype == WGBiotype.Synthetic)
            _language.AddLanguage(args.Mob, Machine);
        else if (!BornToIt(args.Mob))
            _language.RemoveLanguage(args.Mob, Machine);
    }

    /// <summary>Whether the mob's own prototype speaks the language, whatever its biotype.</summary>
    private bool BornToIt(EntityUid mob)
    {
        return Prototype(mob) is { } proto
               && proto.TryComp<LanguageKnowledgeComponent>(out var born, _factory)
               && born.SpokenLanguages.Contains(Machine);
    }
}
