using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.Body.Part;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Wolfmed.Wounds;

/// <summary>
/// A broken arm or hand gives out now and then and drops what that hand holds, more often the worse the break.
/// A splint (a reduced fracture) holds it.
/// </summary>
public sealed partial class WolfmedFractureGripSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const float TickSeconds = 1f;

    private float _accumulator;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        _accumulator += frameTime;
        if (_accumulator < TickSeconds)
            return;

        var elapsed = _accumulator;
        _accumulator = 0f;

        var chance = _config.GetCVar(WolfmedCVars.FractureDropChance);
        if (chance <= 0f)
            return;

        // Buffered: a drop raises container events while the wound query is open.
        var drops = new List<(EntityUid Body, BodyPartSymmetry Side, BodyPartType Type)>();
        var query = EntityQueryEnumerator<WoundFractureComponent, WoundComponent>();
        while (query.MoveNext(out _, out var fracture, out var wound))
        {
            if (fracture.Treatment != FractureTreatment.None ||
                !TryComp(wound.HoldingPart, out BodyPartComponent? part) ||
                part.Body is not { } body ||
                part.PartType is not (BodyPartType.Arm or BodyPartType.Hand))
                continue;

            var grade = fracture.Grade switch
            {
                FractureGrade.Simple => 1f,
                FractureGrade.Displaced => 2f,
                FractureGrade.Comminuted => 3f,
                _ => 0f,
            };

            if (grade > 0f && _random.Prob(Math.Clamp(chance * grade * elapsed, 0f, 1f)))
                drops.Add((body, part.Symmetry, part.PartType));
        }

        foreach (var (body, side, type) in drops)
        {
            TryDropSide(body, side, type);
        }
    }

    private void TryDropSide(EntityUid body, BodyPartSymmetry side, BodyPartType type)
    {
        if (TerminatingOrDeleted(body) || !TryComp(body, out HandsComponent? hands))
            return;

        var location = side switch
        {
            BodyPartSymmetry.Left => HandLocation.Left,
            BodyPartSymmetry.Right => HandLocation.Right,
            _ => HandLocation.Middle,
        };

        foreach (var hand in hands.Hands.Values.ToArray())
        {
            if (hand.Location != location || hand.HeldEntity is not { } held ||
                !_hands.TryDrop(body, hand, checkActionBlocker: false, handsComp: hands))
                continue;

            var limb = Loc.GetString(type == BodyPartType.Hand ? "wolfmed-fracture-grip-hand" : "wolfmed-fracture-grip-arm");
            _popup.PopupEntity(Loc.GetString("wolfmed-fracture-grip-self", ("limb", limb), ("item", held)),
                body, body, PopupType.SmallCaution);
            _popup.PopupEntity(Loc.GetString("wolfmed-fracture-grip-others",
                    ("user", Identity.Entity(body, EntityManager)), ("item", held)),
                body, Filter.PvsExcept(body), true, PopupType.Small);
            return;
        }
    }
}
