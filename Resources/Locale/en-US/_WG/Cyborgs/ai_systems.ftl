ent-WGActionAiSystems = Ship Systems
    .desc = List the consoles you can use on this ship, and its latest alarms.
ent-WGActionAiViewAlarm = View Alarm
    .desc = Move your view to the latest alarm.

wg-ai-systems-title = Ship Systems
wg-ai-systems-alarms = Alarms
wg-ai-systems-mute = Mute
wg-ai-systems-mute-tooltip = No chat lines or sound. New alarms still appear here.
wg-ai-systems-no-alarms = No alarms.
wg-ai-systems-consoles = Consoles
wg-ai-systems-refresh = Refresh
wg-ai-systems-no-consoles = No console with power, a camera on it and a whole AI wire.
wg-ai-systems-view = View
wg-ai-systems-view-unplaced = No camera shows where this is.

wg-ai-systems-alarm-breach = Venting to space, { $minutes } min ago
wg-ai-systems-alarm-fire = Fire, { $minutes } min ago
wg-ai-systems-alarm-power = Power lost ({ $count ->
        [one] 1 APC
       *[other] { $count } APCs
    }), { $minutes } min ago
wg-ai-systems-alarm-boarding = Boarding, { $minutes } min ago

wg-ai-alarm-breach = Ship alarm: { $count ->
        [one] a room is venting to space.
       *[other] { $count } rooms are venting to space.
    }
wg-ai-alarm-fire = Ship alarm: { $count ->
        [one] fire aboard.
       *[other] fire aboard in { $count } places.
    }
wg-ai-alarm-power = Ship alarm: { $count ->
        [one] an APC has lost its power supply.
       *[other] { $count } APCs have lost their power supply.
    }
wg-ai-alarm-boarding = Ship alarm: { $count ->
        [one] a stranger has come aboard, and a camera shows where.
       *[other] { $count } strangers have come aboard, and a camera shows where one is.
    }
wg-ai-alarm-boarding-unseen = Ship alarm: { $count ->
        [one] a stranger has come aboard. No camera shows them.
       *[other] { $count } strangers have come aboard. No camera shows them.
    }
wg-ai-alarm-boarding-shown = Ship alarm: a camera shows a stranger who came aboard unseen.
