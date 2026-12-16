wg-quick-signal-affirmative = Affirmative
wg-quick-signal-affirmative-label = YES
wg-quick-signal-negative = Negative
wg-quick-signal-negative-label = NO
wg-quick-signal-stand-by = Stand by
wg-quick-signal-stand-by-label = WAIT
wg-quick-signal-attention = Pay attention
wg-quick-signal-attention-label = LOOK
wg-quick-signal-warning = Warning
wg-quick-signal-warning-label = DANGER
wg-quick-signal-concern = Concern
wg-quick-signal-concern-label = UNEASY
wg-quick-signal-help = Need assistance
wg-quick-signal-help-label = HELP
wg-quick-signal-rally = Rally on me
wg-quick-signal-rally-label = ON ME
wg-quick-signal-hold-fire = Hold fire
wg-quick-signal-hold-fire-label = CEASE
wg-quick-signal-greetings = Greetings
wg-quick-signal-greetings-label = HELLO
wg-quick-signal-thanks = Thanks
wg-quick-signal-thanks-label = THANKS

wg-quick-signal-wheel-locates = { $signal } (tells everyone where you are)
wg-quick-signal-wheel-everyone = To: everyone nearby
wg-quick-signal-wheel-crew = To: crew only
wg-quick-signal-wheel-crew-tooltip = Choose who your signals go to
wg-quick-signal-to-crew = { $sender }, to crew
wg-quick-signal-channel-crew = { $channel }, crew only
wg-quick-signal-from-ship = { $sender } ({ $ship })
wg-quick-signal-count = x{ $count }
wg-quick-signal-distance = { $distance } m
wg-quick-signal-busy = { $count ->
    [one] Busy channel: 1 more signal
   *[other] Busy channel: { $count } more signals
}
wg-quick-signal-radar = { $signal }: { $sender }

wg-quick-signal-chat = [color={ $color }]{ $channel } [bold]{ $sender }[/bold] signals: [color={ $signalColor }][bold]{ $signal }[/bold][/color][/color]
wg-quick-signal-chat-located = [color={ $color }]{ $channel } [bold]{ $sender }[/bold] signals: [color={ $signalColor }][bold]{ $signal }[/bold][/color] from { $x }, { $y }[/color]

wg-quick-signal-fail-disabled = Quick signals are switched off.
wg-quick-signal-fail-incapacitated = You are in no state to signal.
wg-quick-signal-fail-cuffed = You can't reach your radio with your hands bound.
wg-quick-signal-fail-no-hands = You have no working hand to signal with.
wg-quick-signal-fail-no-radio = You need a headset or built-in radio with shortband to signal.
wg-quick-signal-fail-no-crew = You have no crew to signal.
wg-quick-signal-fail-too-soon = You are signalling too fast.
wg-quick-signal-fail-no-signal = Your signal doesn't get out.

ui-options-function-wg-open-quick-signals = Open the signal wheel
ui-options-wg-quick-signals = Quick signals
ui-options-wg-quick-signals-receive = Receive quick signals over shortband
ui-options-wg-quick-signals-receive-tooltip = Off, nobody's signals reach you: no notice, no tone and no chat line. You can still send them.
ui-options-wg-quick-signals-place = Notice position
ui-options-wg-quick-signals-place-top = Top of the screen
ui-options-wg-quick-signals-place-hands = Above the hands
ui-options-wg-quick-signals-place-chat = Beside the chat
ui-options-wg-quick-signals-sound = Play a tone with a quick signal
ui-options-wg-quick-signals-chat = Write quick signals in the chat log
