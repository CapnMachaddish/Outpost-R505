// How the editor words each HTN node on its cards. A condition is a clause read after "if", an action an order.
//
// {field} puts the field's value in (a key as its chip), {field%} a share as a percent, and {field?yes|no} picks a
// wording by whether the field is set (true, non-zero, non-empty); both sides may hold more fields. A condition with
// an invert field gives [met, inverted]. Fields a wording uses leave the card's field list. A node not listed here
// shows its type name.
export const LABELS = {
  // ---------- conditions ----------
  ActiveHandEntityPrecondition: "active hand occupied",
  CoordinatesInRangePrecondition: "{targetKey} is within {rangeKey}",
  GunAmmoPrecondition: "ammo between {minPercent%} and {maxPercent%}",
  HandcuffedPrecondition: "{reactOnlyWhenFullyCuffed?fully cuffed|at least one hand cuffed}",
  HasOrdersPrecondition: "order is {orders}",
  KeyBoolEqualsPrecondition: "{key} is {value}",
  KeyFloatEqualsPrecondition: "{key} equals {value}",
  KeyFloatGreaterPrecondition: "{key} exceeds {value}",
  KeyFloatLessPrecondition: "{key} is below {value}",
  KeyNotExistsPrecondition: "{key} is unset",
  TargetInLOSPrecondition: "{targetKey} is in sight",
  FaunaInflatedPrecondition: "{inflated?inflated|deflated}",
  FaunaHealthBelowPrecondition: "health below {fraction%}",
  MobRallyPrecondition: "rally posture is {posture}",
  HungryPrecondition: "hunger is {minHungerState} or worse",
  ThirstyPrecondition: "thirst is {minThirstState} or worse",
  MobOffDutyPrecondition: "worker is on break",
  MobMayTreatPrecondition: "self-care available {calm?outside combat|in combat}",
  ActiveHandComponentPrecondition: ["it holds {components}", "it doesn't hold {components}"],
  ActiveHandFreePrecondition: "it has a free hand",
  BuckledPrecondition: "{isBuckled?it is buckled|it isn't buckled}",
  CoordinatesNotInRangePrecondition: "{targetKey} is farther than {rangeKey}",
  InContainerPrecondition: "{isInContainer?it is in a container|it isn't in a container}",
  KeyEqualsPrecondition: "{key} is {value}",
  KeyExistsPrecondition: "{key} is set",
  MobAdvanceAllowedPrecondition: "it may advance",
  MobChancePrecondition: "{chance%} chance",
  MobCommandPrecondition: "order is {kinds}",
  MobDrawnPrecondition: ["a weapon is drawn", "weapons are holstered"],
  MobDormantPrecondition: "{returning?returning home to rest|dormant}",
  MobFireBlockedPrecondition: "line of fire stays blocked",
  MobGunReadyPrecondition: ["holding a loaded gun", "no loaded gun in hand"],
  MobHasComponentPrecondition: ["it has {components}", "it lacks {components}"],
  MobHasGunPrecondition: ["it has a gun", "it has no gun"],
  MobHasSlotPrecondition: ["attack slot available", "no attack slot available"],
  MobHoldingPrecondition: ["it holds {key?{key}|a {whitelist}}", "it doesn't hold {key?{key}|a {whitelist}}"],
  MobHauntPrecondition: "the area is calm",
  MobHostileClosePrecondition: ["a hostile is too close", "hostiles are at a safe distance"],
  MobHostilePointBlankPrecondition: "close target in sight and gun loaded",
  MobHurtPrecondition: ["damage exceeds {above%} of crit", "damage is at most {above%} of crit"],
  MobInContactPrecondition: ["{sensedOnly?hostile detected|hostile or recent threat}", "{sensedOnly?no hostile detected|no hostile or recent threat}"],
  MobInHazardPrecondition: "{burningOnSafe?burning on safe ground|in danger from the environment}",
  MobJobPrecondition: "{job?{job}|current job} {stages?at {stages}|is active}",
  MobMayFightPrecondition: "engagement rules allow combat",
  MobLurkPrecondition: "hiding from the target",
  MobMeleeAllowedPrecondition: "melee allowed",
  MobMoralePrecondition: ["morale is {state}{orWorse? or worse}", "morale {orWorse?better than|isn't} {state}"],
  MobNeedsCoverPrecondition: "it should take cover",
  MobOnGuardPrecondition: "it is still on guard",
  MobPackPrecondition: "its pack is shadowing the hostile",
  MobRefillPrecondition: "empty gun, no spare and a matching ammo box",
  MobReloadPrecondition: "{dry?gun empty{stow? and can be stored}|gun can be reloaded or readied}",
  MobSearchPrecondition: "{pending?alert pending|{role?search role is {role}|search active or alert pending}}",
  MobSquadOrderPrecondition: "its squad order is {kind}",
  MobSquadRolePrecondition: "its squad role is {role}",
  MobTargetHiddenPrecondition: "target unseen{maxHidden? for {minHidden}-{maxHidden} s|{minHidden? for over {minHidden} s}}",
  MobTargetVisiblePrecondition: ["it sees a hostile{clearShot? with a clear shot}", "it sees no hostile{clearShot? with a clear shot}"],
  MobThreatWeaponPrecondition: ["the hostile holds a {weapon}", "the hostile holds no {weapon}"],
  MobUnarmedPrecondition: "{gun?it has lost its gun|it has no usable weapon}",
  MobUnderFirePrecondition: ["it is under fire", "it isn't under fire"],
  MobUnreachableHostilePrecondition: "it can't reach its hostile",
  MobWaitingPrecondition: "waiting for an ally",
  MobWaryPrecondition: "its wary state is {states}",
  PulledPrecondition: "{isPulled?it is being pulled|it isn't being pulled}",
  TargetInRangePrecondition: "{targetKey} is within {rangeKey}",
  TargetReachablePrecondition: "it can reach {targetKey}{allowLineOfSight? or sees it}",
  WGCrewAtStationsPrecondition: "battle stations and no console duty",

  // ---------- actions ----------
  AddFloatOperator: "Add {amount} to {targetKey}",
  AltInteractOperator: "Use alternate action on {targetKey}",
  ContainerOperator: "Store outer container in {targetKey}",
  EquipOperator: "Pick up {target}",
  EscapeOperator: "Escape from {targetKey}",
  MedibotInjectOperator: "Treat {targetKey}",
  PickAccessibleComponentOperator: "Find a reachable match within {rangeKey}",
  PickAccessibleOperator: "Find a reachable spot within {rangeKey}",
  PickNearbyInjectableOperator: "Find a patient within {rangeKey}",
  PickPathfindPointOperator: "Choose a random pathfinding marker",
  PickRandomRotationOperator: "Set {targetKey} to a random heading",
  PlaySoundOperator: "Play sound",
  SayKeyOperator: "Say the text in {key}",
  SetBoolOperator: "Set {targetKey} to {value}",
  SetFloatOperator: "Set {targetKey} to {amount}",
  ShipFireGunsOperator: "Fire at {targetKey}",
  ShipMoveToOperator: "Pilot ship to {targetKey}",
  SpeakOperator: "Say {speech}",
  SwapToFreeHandOperator: "Switch to a free hand",
  WGWildSlimeHomeOperator: "Find the way home",
  WGSkirmishOperator: "Skirmish with {targetKey}",
  WGReanimateOperator: "Revive {targetKey}",
  WGPickWallOperator: "Find a wall",
  WGPickCoverOperator: "Choose cover",
  WGPickCorpseOperator: "Find a corpse within {range} tiles",
  WGLeapOperator: "Leap at {targetKey}",
  WGHoldOperator: "Hold position",
  WGHideOperator: "Hide from {targetKey}",
  SlimeLatchOperator: "Latch onto {latchKey}",
  PickSlimeLatchTargetOperator: "Find a latch target",
  PickFleePointOperator: "Find an escape route",
  FaunaGunOperator: "Use {gun}",
  FaunaEmoteOperator: "Emote {emote}",
  FaunaEatCorpseOperator: "Eat {targetKey}",
  MobPickRallyPlaceOperator: "Find the squad rally position",
  MobOverwatchOperator: "Watch the approach",
  MobHolsterWeaponOperator: "Holster weapon",
  MobDrawWeaponOperator: "Draw{ready? and ready} a weapon",
  MobConjureTreatOperator: "Heal without supplies",
  DropOperator: "Drop what it holds",
  GunOperator: "Shoot {targetKey}",
  InteractWithOperator: "Interact with {targetKey}",
  JukeOperator: "Juke ({jukeType})",
  MeleeFootworkOperator: "Use melee footwork",
  MeleeOperator: "Melee {targetKey}",
  MobClaimAdvanceOperator: "Reserve an advance slot",
  MobClaimOperator: "Reserve {key}",
  MobConsumeOperator: "Eat or drink {key}",
  MobFaceOperator: "Face the {what}{step?, within {step}°}{cornered?, cornered}",
  MobFindAmmoOperator: "{refill?Find an ammo box to refill from|Find ammo for its gun}",
  MobFindPlaceOperator: "Find {kind}{range? within {range} tiles}",
  MobFindEntityOperator: "Find nearest {whitelist}{claim? and reserve it}",
  MobFindItemOperator: "Find a matching item{sources? in {sources}}",
  MobFindSeatOperator: "Find a free seat",
  MobFindVendorOperator: "Find a {sells} vendor",
  MobFireMoveOperator: "Move to {targetKey}, firing on the way",
  MobGiveUpOperator: "Give up the {what}",
  MobGrenadeOperator: "Throw {itemKey?{itemKey}|a grenade} at the hidden target",
  MobInjectSelfOperator: "Inject itself with {key}",
  MobJoinSearchOperator: "Turn its alert into a search",
  MobJobStepOperator: "Run {job?{job}|current job} step{inPlace? in place}",
  MobPickAdvanceOperator: "Pick a path to the hostile",
  MobPickApproachOperator: "Pick a tile closer to the threat",
  MobPickBoltOperator: "Pick a path away from the threat",
  MobPickClearPointOperator: "Pick a tile with a clear shot",
  MobPickCommandPointOperator: "Find the next order waypoint",
  MobPickCoverOperator: "Pick a tile hidden from the threat",
  MobPickEscapeOperator: "Pick the nearest safe tile",
  MobPickFirePointOperator: "Pick a firing tile in its squad's line",
  MobPickFlankOperator: "Pick a flanking tile",
  MobPickHauntOperator: "Find a nearby landmark",
  MobPickHomeOperator: "{returning?Return home to rest|Return inside the leash}",
  MobPickInvestigateOperator: "Pick the alert to investigate",
  MobPickJobGoalOperator: "Find {job?{job}|current job} destination",
  MobPickLurkOperator: "Pick a spot out of the target's sight",
  MobPickPatrolOperator: "Choose a patrol point",
  MobPickRegroupOperator: "Pick the nearest ally to regroup on",
  MobPickSearchOperator: "Pick the next tile to search",
  MobPickShadowOperator: "Pick a path towards its pack slot",
  MobPickTargetOperator: "Set {key} to the current hostile",
  MobPickWaitPointOperator: "Pick a hidden tile to wait at",
  MobPickWanderOperator: "Choose a roaming route",
  MobRefillOperator: "Refill the magazine from {key}",
  MobReloadOperator: "Reload with {key}",
  MobResistFireOperator: "Stop, drop and roll",
  MobShadowOperator: "Shadow the pack's target for {time} s",
  MobSitOperator: "Sit down in {key}",
  MobStandFireOperator: "Fire in place at {targetKey}, up to {timeout} s",
  MobStowGunOperator: "Stow its gun in a bag",
  MobSuppressOperator: "{blocked?Suppress through the obstacle|{visible?Suppress the target|Suppress the last known position}}",
  MobTakeItemOperator: "Pick up {key}",
  MobUseOnOperator: "Use {key} on {targetKey}",
  MobDisposeMealOperator: "Discard the wrapper or empty drink",
  MobFreeOperator: "Get free to move",
  MobPatternOperator: "Run the next pattern step",
  MobRouteOperator: "Select the current route stop",
  MobArriveOperator: "Wait at the stop and advance",
  MobTraitPrecondition: "Has any trait in {traits}",
  MobAlertLevelPrecondition: "Alert level {min} to {max}",
  MobTakeSlotOperator: "Take an attack slot",
  MobUseInHandOperator: "Use {key} in hand",
  MobVendOperator: "Buy {itemKey} from {targetKey}",
  MobWaitOperator: "Wait {minKey?{minKey}|{min}}–{maxKey?{maxKey}|{max}} s",
  MobWaitSlotOperator: "Wait up to {time} s for an attack slot",
  MoveToOperator: "Move to {targetKey} within {rangeKey}",
  NoOperator: "Do nothing",
  RandomOperator: "Set {targetKey} to a random {minKey}–{maxKey}",
  RotateToTargetOperator: "Turn to {targetKey}",
  SetRandomFloatOperator: "Set {targetKey} to a random {minAmount}–{maxAmount}",
  UnPullOperator: "Break free of a pull",
  UnbuckleOperator: "Unbuckle",
  UtilityOperator: "Set {key} to the best {proto} match",
  WaitOperator: "Wait for {key}",
  WGCleanTileOperator: "Clean the tile at {targetKey}",
  WGCrewFindKitOperator: "Locate missing gear",
  WGCrewWearOperator: "Put {key} back on",
  WGPickConsoleOperator: "Find {any?any|assigned} {console} console{seat? with a seat}",
  WGPickDirtyTileOperator: "Pick a dirty tile within {range}",
  WGTakeConsoleOperator: "Man the {console} console",
};

/** Parses a wording into text and { field, pct, yes, no } parts. */
export function parse(text) {
  let i = 0;
  const read = (stops) => {
    const out = [];
    let plain = "";
    while (i < text.length && !stops.includes(text[i])) {
      if (text[i] !== "{") {
        plain += text[i++];
        continue;
      }
      if (plain) out.push(plain);
      plain = "";
      i++;
      const name = /^\w+/.exec(text.slice(i))[0];
      i += name.length;
      const part = { field: name, pct: text[i] === "%" };
      if (part.pct) i++;
      if (text[i] === "?") {
        i++;
        part.yes = read("|}");
        part.no = [];
        if (text[i] === "|") {
          i++;
          part.no = read("}");
        }
      }
      i++; // the closing brace
      out.push(part);
    }
    if (plain) out.push(plain);
    return out;
  };
  return read("");
}

/** Wordings that name a node or field the schema doesn't have, as messages. */
export function checkLabels(schema) {
  const problems = [];
  const fields = (parts) => parts.flatMap((p) => (typeof p === "string" ? [] : [p.field, ...fields(p.yes || []), ...fields(p.no || [])]));
  for (const [type, label] of Object.entries(LABELS)) {
    const spec = schema.nodes[type];
    if (!spec) {
      problems.push(`labels.js words ${type}, which no longer exists`);
      continue;
    }
    for (const text of [label].flat()) {
      for (const field of fields(parse(text))) {
        if (!spec.fields.some((f) => f.name === field)) problems.push(`labels.js: ${type} has no field ${field}`);
      }
    }
  }
  return problems;
}
