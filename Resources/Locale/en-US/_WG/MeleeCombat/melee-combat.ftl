wg-melee-too-tired = Your stamina is too low.
wg-melee-cell-drained = Your power cell is too low to swing.
wg-melee-evaded = { CAPITALIZE(THE($target)) } dodges the attack!
wg-melee-guard-broken-self = Your guard breaks!
wg-melee-guard-broken = { CAPITALIZE(THE($target)) }'s guard breaks!
wg-melee-interrupted-self = A hit stops your heavy attack!
wg-melee-interrupted = A hit stops { THE($target) }'s heavy attack!
wg-melee-parried = { CAPITALIZE(THE($target)) } parries { THE($attacker) }!
wg-melee-deflected = { CAPITALIZE(THE($target)) } deflects { THE($attacker) }'s heavy attack!
wg-melee-clash = { CAPITALIZE(THE($attacker)) } and { THE($target) } clash!
wg-melee-clash-won = { CAPITALIZE(THE($winner)) } wins the clash against { THE($loser) }!
wg-melee-no-grip = You have nobody in your grip.
wg-melee-feint-cooldown = You cannot feint again yet.
wg-melee-feint-committed = Your attack is committed. You cannot feint now.
wg-melee-feinted = { CAPITALIZE(THE($target)) } reacts to a feint from { THE($user) }!
wg-melee-mode-single = This weapon has only one attack mode.
wg-melee-mode-mid-windup = You cannot change the attack mode during a heavy attack.
wg-melee-mode = { $mode }: { $description }
wg-melee-mode-hud-caption = { $count ->
    [1] Attack mode
   *[other] Attack mode { $index }/{ $count }
}
wg-melee-mode-hud-tooltip = { $mode }: { $description }
    Modes: { $modes }.
    { $count ->
        [1] This weapon has only one attack mode.
       *[other] Press { $key } or click here to change it.
    }
wg-melee-mode-hud-unbound = (no key)
wg-melee-mode-examine = Attack mode: [color=yellow]{ $mode }[/color]. { $description }{ $count ->
    [0] {""}
   *[other] {" "}Other modes: { $others }.
}

wg-melee-mode-slash = Slash
wg-melee-mode-slash-desc = Hits in a wider arc. Cuts arteries and tendons more easily.
wg-melee-mode-stab = Stab
wg-melee-mode-stab-desc = Hits farther in a narrow line. Goes through some armor, hits organs more easily and drains guards less.
wg-melee-mode-blunt = Strike
wg-melee-mode-blunt-desc = Each hit also causes stamina damage. Causes concussions and dislocations more easily.
wg-melee-mode-sunder = Sunder
wg-melee-mode-sunder-desc = Heavy attacks go through armor and drain guards fast. A guard cannot deflect them. Light attacks do not change.

ui-options-header-wg-melee = Melee Combat
ui-options-function-wg-melee-guard = Guard (hold to guard, tap to parry, tap during a windup to feint)
ui-options-function-wg-melee-dodge = Dodge (While You Move)
ui-options-function-wg-melee-cycle-mode = Change Attack Mode

guide-entry-wg-melee-combat = Melee Combat

wg-blocking-fraction-raised = Raised in your guard, it blocks [color=lightblue]{$value}%[/color] of the damage from the front and:
