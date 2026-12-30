ent-WGActionSayItBack = Say It Back
    .desc = Repeat the last thing someone near you said, in their voice. It has to be a line of up to 80 characters from the last two minutes, said aloud with nothing between you. Everyone sees that you repeat it.

# "repeats" stands inside the bubble's header too, so the line never passes for the words of whoever the name belongs to
wg-harpy-say-back-wrap = [BubbleHeader][bold][Name]{ $entityName }[/Name][/bold] repeats[/BubbleHeader] what someone said, [font={ $fontType } size={ $fontSize }]"[BubbleContent][font="{ $fontType }" size={ $fontSize }][color={ $color }]{ $message }[/color][/font][/BubbleContent]"[/font]
wg-harpy-say-back-nothing = You haven't heard anything to repeat in the last two minutes.
wg-harpy-say-back-long = The last thing you heard was too long to remember.
wg-harpy-say-back-soon = You can't do that again so soon.
wg-harpy-say-back-mute = You can't make yourself heard.