cmd-wg_bioaugments_add-desc = Grant a mutation or set its stage.
cmd-wg_bioaugments_add-help = { $command } <character> <mutation> <stage> [--persist]
cmd-wg_bioaugments_all-desc = Set every mutation to the specified stage.
cmd-wg_bioaugments_all-help = { $command } <character> <stage> [--persist]
cmd-wg_bioaugments_remove-desc = Remove one mutation without a refund.
cmd-wg_bioaugments_remove-help = { $command } <character> <mutation> [--persist]
cmd-wg_bioaugments_clear-desc = Remove all mutations and the internal reserve without a refund.
cmd-wg_bioaugments_clear-help = { $command } <character> [--persist]
cmd-wg_bioaugments_serum-desc = Set the live serum reserve to 0–150 whole units.
cmd-wg_bioaugments_serum-help = { $command } <character> <units>
cmd-wg_bioaugments_bank-desc = Set the saved black goo bank to 0–1000 whole units. Always persistent.
cmd-wg_bioaugments_bank-help = { $command } <character> <units>
cmd-wg_bioaugments_status-desc = Show mutation stages, live serum, upkeep, rejection and banked goo.
cmd-wg_bioaugments_status-help = { $command } <character>

wg-bio-admin-character = Press Tab to select a deployed character and their current body.
wg-bio-admin-id = Mutation prototype ID
wg-bio-admin-save-hint = Save this change to the original character slot.
wg-bio-admin-target = Select a currently deployed character with Tab. Quote names containing spaces.
wg-bio-admin-unknown = Unknown mutation “{ $id }”. Use Tab to list mutations.
wg-bio-admin-stage = Choose stage 1, 2 or 3.
wg-bio-admin-units = Enter a whole number from 0 to { $cap }.
wg-bio-admin-no-profile = Saving requires a connected player in their original character body.
wg-bio-admin-inactive = A dead or cryosleeping body cannot be edited.
wg-bio-admin-incompatible = Bioaugments require an organic character without cyberware.
wg-bio-admin-missing = That mutation is not installed.
wg-bio-admin-no-reserve = Install a mutation first.
wg-bio-admin-none = No mutations or internal reserve.
wg-bio-admin-no-bank = unavailable
wg-bio-admin-temporary = temporary changes active
wg-bio-admin-live = live
wg-bio-admin-state = { $state } · Rejection { $seconds }s
    { $stages }
wg-bio-admin-report = { $target } · { $scope } · Black goo bank { $bank }
    { $state }
wg-bio-admin-saved = Applied to the character and submitted for saving.
wg-bio-admin-applied = Applied to this body only.
