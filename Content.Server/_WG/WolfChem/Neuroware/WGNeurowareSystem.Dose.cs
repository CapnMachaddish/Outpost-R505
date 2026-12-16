using Content.Shared._WG.WolfChem.Neuroware;
using Content.Shared.Verbs;

namespace Content.Server._WG.WolfChem.Neuroware;

/// <summary>How much of a load a stick gives in one use, set from its verbs like a syringe's transfer amount.</summary>
public sealed partial class WGNeurowareSystem
{
    private void InitializeDose()
    {
        SubscribeLocalEvent<WGNeurowareStickComponent, GetVerbsEvent<AlternativeVerb>>(OnDoseVerbs);
    }

    private void OnDoseVerbs(Entity<WGNeurowareStickComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || ent.Comp.Profile == null)
            return;

        var options = ent.Comp.DoseOptions;
        if (options.Count < 2)
            return;

        var user = args.User;

        // The first verb is what an alt-click runs, so it steps to the next size up and round to the smallest.
        var next = options[(options.IndexOf(ent.Comp.DoseFraction) + 1) % options.Count];
        var priority = 0;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-neuroware-dose-verb-next", ("percent", Percent(next))),
            Category = VerbCategory.SetTransferAmount,
            Act = () => SetDose(ent, next, user),
            Priority = priority--,
        });

        foreach (var option in options)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("wg-neuroware-dose-verb", ("percent", Percent(option))),
                Category = VerbCategory.SetTransferAmount,
                Act = () => SetDose(ent, option, user),
                Priority = priority--,
            });
        }
    }

    /// <summary>Sets the share of a load one use gives. Only the stick's own options are taken.</summary>
    public bool SetDose(Entity<WGNeurowareStickComponent> stick, float fraction, EntityUid? user)
    {
        if (!stick.Comp.DoseOptions.Contains(fraction))
            return false;

        stick.Comp.DoseFraction = fraction;
        if (user != null)
            _popup.PopupEntity(Loc.GetString("wg-neuroware-dose-set", ("percent", Percent(fraction))), stick, user.Value);
        return true;
    }

    private static int Percent(float fraction)
    {
        return (int) MathF.Round(fraction * 100f);
    }
}
