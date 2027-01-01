wg-dial-default = its default
wg-dial-no-bound = any
wg-dial-undo-note = Undoes change { $id }
wg-dial-refused-loading = The changes made before are still being read. Try again in a moment.
wg-dial-refused-unknown = There is no dial called { $dial }.
wg-dial-refused-twice = This dial was given twice.
wg-dial-refused-length = It can't be longer than { $most } characters.
wg-dial-refused-choice = It has to be one of: { $choices }.
wg-dial-refused-kind = { $kind ->
    [bool] It has to be true or false.
    [int] It has to be a whole number.
    [float] It has to be a number.
    *[other] It can't be that.
}
wg-dial-refused-range = It has to be from { $least } to { $most }.

wg-dial-effect-now = At Once
wg-dial-effect-restart = Next Round

wg-dial-group-side-server = Side Server
wg-dial-wg-side-wallet-start = New Wallet
wg-dial-wg-side-wallet-start-help = What a character has in this server's own wallet the first time they use it. Only counts while the server has money of its own.

cmd-wgdial-desc = List the settings staff can change while the server runs, change them, and undo changes.
cmd-wgdial-help = Usage: { $command } <list [group] | show <dial> | set <dial> <value> | reset <dial> | history [dial] | undo <change>>
cmd-wgdial-invalid-args = Expected one of: list [group], show <dial>, set <dial> <value>, reset <dial>, history [dial], undo <change>.
cmd-wgdial-server = the server's console
cmd-wgdial-none = There are no dials.
cmd-wgdial-row = { $dial } = { $value }{ $changed ->
    [true] {" "}(changed)
    *[false] {""}
}
cmd-wgdial-show = { $name }: { $value }
    { $help }
    Default: { $default }. A change counts: { $effect }.
cmd-wgdial-change = { $id } | { $at } | { $by } | { $dial }: { $old } -> { $new }
cmd-wgdial-same = It is that already.
cmd-wgdial-again = It was set to that already, but something else had changed it. It is that again.
cmd-wgdial-no-change = There is no change { $id } on this server.
cmd-wgdial-failed = That didn't work: { $error }
cmd-wgdial-hint-sub = <list|show|set|reset|history|undo>
cmd-wgdial-hint-group = <group>
cmd-wgdial-hint-dial = <dial>
cmd-wgdial-hint-change = <change>
