using Content.Server.Speech;
using Robust.Shared.Random;

namespace Content.Server._WG.MeridianTraits;

/// <summary>The squawks of the Avian Traits quirk.</summary>
public sealed partial class WGSquawkAccentSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>How many squawks there are to pick from (<c>wg-squawk-1</c> and up).</summary>
    private const int Squawks = 3;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSquawkAccentComponent, AccentGetEvent>(OnAccent);
    }

    private void OnAccent(Entity<WGSquawkAccentComponent> ent, ref AccentGetEvent args)
    {
        if (args.Message.Length > 0 && _random.Prob(ent.Comp.Chance))
            args.Message = $"{args.Message} {Loc.GetString($"wg-squawk-{_random.Next(1, Squawks + 1)}")}";
    }
}
