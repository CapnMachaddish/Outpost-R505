using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.Wolfmed.Wounds;

/// <summary>Says roughly how damaged a chassis part is while it is off its body.</summary>
public sealed partial class WolfmedLoosePartExamineSystem : EntitySystem
{
    /// <summary>What a part without a damage cap of its own is measured against; most limbs have this one.</summary>
    private const float DefaultCap = 100f;

    [Dependency] private WolfmedBodyPartSystem _parts = default!;
    [Dependency] private WolfmedWoundTraitSystem _traits = default!;
    [Dependency] private WoundSystem _wounds = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WoundableComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<WoundableComponent> part, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryComp(part, out BodyPartComponent? bodyPart) || bodyPart.Body != null ||
            !_traits.IsMechanical(part.AsNullable()))
            return;

        args.PushMarkup(Loc.GetString(DamageLine(part), ("target", part.Owner)));
    }

    /// <summary>The line for how much of what a part can hold its damage fills. An open wound alone counts as slight.</summary>
    private string DamageLine(Entity<WoundableComponent> part)
    {
        var cap = _parts.Get(part).MaxDamage;
        var damage = CompOrNull<DamageableComponent>(part)?.TotalDamage ?? FixedPoint2.Zero;
        var share = damage.Float() / (cap > FixedPoint2.Zero ? cap.Float() : DefaultCap);

        return share switch
        {
            <= 0f when !_wounds.GetWounds(part.AsNullable()).Any() => "wolfmed-loose-part-intact",
            < 0.25f => "wolfmed-loose-part-slight",
            < 0.5f => "wolfmed-loose-part-moderate",
            < 0.8f => "wolfmed-loose-part-heavy",
            _ => "wolfmed-loose-part-wrecked",
        };
    }
}