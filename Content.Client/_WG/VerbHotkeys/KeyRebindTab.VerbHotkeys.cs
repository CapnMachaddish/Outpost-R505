using Content.Shared._WG.VerbHotkeys;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Options.UI.Tabs;

/// <summary>A box for the verb's name beside each verb hotkey on the Controls tab.</summary>
public sealed partial class KeyRebindTab
{
    private void WgAddVerbHotkeyNames()
    {
        var names = WGVerbHotkeys.Parse(_cfg.GetCVar(WGVerbHotkeyCVars.Verbs));
        for (var i = 0; i < WGVerbHotkeyKeys.Slots.Length; i++)
        {
            // A key row holds one horizontal box: spacer, name, two bind buttons, spacer, reset.
            if (!_keyControls.TryGetValue(WGVerbHotkeyKeys.Slots[i], out var row) || row.ChildCount == 0 || row.GetChild(0) is not BoxContainer box)
                continue;

            var slot = i;
            var edit = new LineEdit
            {
                MinWidth = 170,
                Margin = new Thickness(0, 0, 8, 0),
                Text = names[slot],
                PlaceHolder = Loc.GetString("ui-options-wg-verb-hotkey-placeholder"),
                ToolTip = Loc.GetString("ui-options-wg-verb-hotkey-tooltip"),
                IsValid = text => text.Length <= WGVerbHotkeys.MaxNameLength,
            };

            void Commit(LineEdit.LineEditEventArgs args)
            {
                var saved = WGVerbHotkeys.Parse(_cfg.GetCVar(WGVerbHotkeyCVars.Verbs));
                var name = args.Text.Trim();
                if (saved[slot] == name)
                    return;

                saved[slot] = name;
                _cfg.SetCVar(WGVerbHotkeyCVars.Verbs, WGVerbHotkeys.Format(saved));
                _cfg.SaveToFile();
            }

            edit.OnTextEntered += Commit;
            edit.OnFocusExit += Commit;

            box.AddChild(edit);
            edit.SetPositionInParent(2); // Just after the key's name.
        }
    }
}
