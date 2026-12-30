wg-trait-category-allergies = Allergies
wg-trait-group-allergy-severity = Severity (moderate if you pick none)
wg-trait-group-allergy-food = Food and Drink
wg-trait-group-allergy-medicine = Medicine

trait-wg-allergy-mild-name = Mild Allergies
trait-wg-allergy-mild-desc = Your allergies stop at itching, hives and sneezing. Moderate ones would make you vomit as well.
trait-wg-allergy-severe-name = Severe Allergies
trait-wg-allergy-severe-desc = Your allergies make you itch, sneeze, break out in hives and vomit, and they can kill you. After about 20 seconds with an allergen in your blood your throat swells shut and you suffocate, or after 10 if you took 20 u or more. It stays shut for 3 minutes. Epinephrine, as in the emergency medipen, holds it open, and diphenhydramine ends the reaction.

trait-wg-allergy-dairy-name = Dairy
trait-wg-allergy-dairy-desc = Milk, cream and butter set off a reaction.
trait-wg-allergy-egg-name = Egg
trait-wg-allergy-egg-desc = Raw egg, cooked egg and eggnog set off a reaction.
trait-wg-allergy-wheat-name = Wheat Flour
trait-wg-allergy-wheat-desc = Anything with flour still in it sets off a reaction.
trait-wg-allergy-soy-name = Soy
trait-wg-allergy-soy-desc = Soy milk and soy sauce set off a reaction.
trait-wg-allergy-chocolate-name = Theobromine
trait-wg-allergy-chocolate-desc = Chocolate, coffee and tea set off a reaction.
trait-wg-allergy-garlic-name = Onion and Garlic
trait-wg-allergy-garlic-desc = Onion, garlic and what is cooked with them set off a reaction.
trait-wg-allergy-chilli-name = Chilli
trait-wg-allergy-chilli-desc = Chilli and hot sauce set off a reaction.
trait-wg-allergy-citrus-name = Citrus
trait-wg-allergy-citrus-desc = Lemon, lime and orange juice set off a reaction.
trait-wg-allergy-alcohol-name = Alcohol
trait-wg-allergy-alcohol-desc = Any alcoholic drink sets off a reaction.
trait-wg-allergy-nicotine-name = Nicotine
trait-wg-allergy-nicotine-desc = Smoking, or a nicotine patch, sets off a reaction.
trait-wg-allergy-bicaridine-name = Bicaridine
trait-wg-allergy-bicaridine-desc = The usual medicine for wounds sets off a reaction.
trait-wg-allergy-kelotane-name = Kelotane and Dermaline
trait-wg-allergy-kelotane-desc = The usual medicines for burns set off a reaction.
trait-wg-allergy-dylovene-name = Dylovene
trait-wg-allergy-dylovene-desc = The usual antitoxin sets off a reaction.
trait-wg-allergy-inaprovaline-name = Inaprovaline
trait-wg-allergy-inaprovaline-desc = This common first aid medicine sets off a reaction.
trait-wg-allergy-tricordrazine-name = Tricordrazine
trait-wg-allergy-tricordrazine-desc = This common all-round medicine sets off a reaction.
trait-wg-allergy-antibiotic-name = Spaceacillin
trait-wg-allergy-antibiotic-desc = The usual antibiotic sets off a reaction.
trait-wg-allergy-painkiller-name = Analgesic
trait-wg-allergy-painkiller-desc = The mildest of the medical painkillers sets off a reaction.
trait-wg-allergy-opiate-name = Opiate
trait-wg-allergy-opiate-desc = The strong medical painkiller sets off a reaction.
trait-wg-allergy-omnizine-name = Omnizine
trait-wg-allergy-omnizine-desc = The rare cure-all sets off a reaction, and so does a warm donk-pocket, which has some in it.

trait-wg-theobromine-tolerance-name = Theobromine Tolerance
trait-wg-theobromine-tolerance-desc = Chocolate, coffee and tea don't poison you or make you sick, whatever they do to the rest of your species. It changes nothing for a species that can already have them.

## The reaction

wg-allergy-hives = Your skin breaks out in hives!
wg-allergy-sick = Your stomach cramps. You're having an allergic reaction!
wg-allergy-over = The itching stops.
wg-allergy-airway-shut = Your throat is swelling shut! You can't breathe!
wg-allergy-airway-open = Your throat opens up. You can breathe again.
wg-allergy-itch-1 = You itch all over.
wg-allergy-itch-2 = Your lips are tingling.
wg-allergy-itch-3 = Your eyes are watering.

wg-allergy-examine-hives = [color=#e08080]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BE($target) } covered in red hives.[/color]
wg-allergy-examine-airway = [color=crimson]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BE($target) } covered in hives, and { POSS-ADJ($target) } face and throat are badly swollen.[/color]

wg-analyzer-allergy-title = Allergic Reaction
wg-analyzer-allergy-hives = Hives: something in the blood is an allergen.
wg-analyzer-allergy-sick = Hives and vomiting: something in the blood is an allergen.
wg-analyzer-allergy-airway = AIRWAY SWELLING: the patient will suffocate. Give epinephrine to open the airway.
wg-analyzer-allergy-hint = Diphenhydramine ends the reaction. So does getting the allergen out of the blood, but a shut airway stays shut for 3 minutes.

wg-reagent-effect-condition-guidebook-not-tolerated = the target has no tolerance for { $name }
