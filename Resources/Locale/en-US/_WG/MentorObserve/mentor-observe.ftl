wg-mentor-watch = Watch
wg-mentor-watch-prompt = A Mentor would like to watch what you see, to help you. Allow?
wg-mentor-watch-allow = Allow
wg-mentor-watch-deny = Not Now
wg-mentor-watch-denied = They said not now.
wg-mentor-watch-active = A Mentor is watching.
wg-mentor-watch-stop = Stop Watching
wg-mentor-watch-staff-start = { $staff ->
    [yes] Staff
   *[other] Mentor
    } { $mentor } { $kind ->
    [critter] joined { $character } as a critter.
   *[other] started watching { $character }.
    }
wg-mentor-watch-staff-end = { $staff ->
    [yes] Staff
   *[other] Mentor
    } { $mentor } { $kind ->
    [critter] left { $character } as a critter.
   *[other] stopped watching { $character }.
    }
wg-mentor-watch-refused-trainee = Trainees can't step out yet. You can orbit as a ghost.
wg-mentor-watch-refused-danger = You can't step out while you're hurt, critical or restrained.
wg-mentor-watch-refused-antag = You can't step out while you hold an antagonist role.
wg-mentor-watch-refused-cooldown = Wait { $seconds } seconds before stepping out again.
wg-mentor-unbind = Stop Following
wg-mentor-action-return = Return to Body
wg-mentor-action-return-desc = Go back to your body.
wg-mentor-away-examine = They're away helping someone.

# DRAFT: the body lines ([body]) are the approved text; the ghost and follow lines are new, for Mentors who came as a
# ghost and are a ghost again, or were following and have stopped.
wg-mentor-return-time = { $back ->
    [ghost] Time's up. You're a ghost again.
    [follow] Time's up. You've stopped following them.
   *[body] Time's up. You're back in your body.
    }
wg-mentor-return-hurt = Your body was hurt, so you're back in it.
wg-mentor-return-closed = { $back ->
    [ghost] The question closed, so you're a ghost again.
    [follow] The question closed, so you've stopped following them.
   *[body] The question closed, so you're back in your body.
    }
wg-mentor-return-withdrawn = { $back ->
    [ghost] They stopped the visit, so you're a ghost again.
    [follow] They stopped the watch, so you've stopped following them.
   *[body] They stopped the watch, so you're back in your body.
    }

ent-WGActionMentorReturn = { wg-mentor-action-return }
    .desc = { wg-mentor-action-return-desc }
ui-options-function-wg-mentor-return = { wg-mentor-action-return }

# DRAFT: not on the strings page yet; Moon to confirm or rewrite before the PR.
ent-WGMentorObserver = Mentor observer
    .desc = A Mentor watching to help.
wg-mentor-watch-refused-ticket = You can only do that on a question you hold.
wg-mentor-watch-refused-busy = You're already with someone, or waiting for their answer.
wg-mentor-watch-refused-asker = They aren't in the round right now.
wg-mentor-watch-refused-lobby = Join the round or observe first.

# DRAFT: added with the test-merge fixes, not on the strings page.
wg-mentor-watch-force = Watch Now (Staff)
wg-mentor-watch-staff-start-forced = Staff { $mentor } { $kind ->
    [critter] joined { $character } as a critter
   *[other] started watching { $character }
    }, without asking them.
wg-mentor-visit-failed = That didn't work. Try again in a moment.
wg-mentor-forced-watch = A member of Staff is watching what you see, to help with your question.
wg-mentor-forced-critter = A member of Staff joined you as a critter, to help with your question.
wg-mentor-visit-section = Visit
wg-mentor-visit-section-asker = Mentor Visit

# DRAFT: from the PR #800 review fixes, not on the strings page.
wg-mentor-watch-started = { $ghost ->
    [yes] Watching { $character }. Move away or press Stop Following to stop.
   *[other] Watching { $character }. Use Return to Body to come back.
    }
wg-mentor-return-key-hint = Press { $key } to { $ghost ->
    [yes] stop following.
   *[other] go back.
    }
wg-mentor-return-key-tooltip = Or press { $key }.
wg-mentor-return-unclaimed = { $back ->
    [ghost] The question isn't yours any more, so you're a ghost again.
    [follow] The question isn't yours any more, so you've stopped following them.
   *[body] The question isn't yours any more, so you're back in your body.
    }
wg-mentor-return-asker-gone = { $back ->
    [ghost] They left that body, so you're a ghost again.
    [follow] They left that body, so you've stopped following them.
   *[body] They left that body, so you're back in your body.
    }
wg-mentor-return-restrained = Someone is handling your body, so you're back in it.
wg-mentor-watch-refused-asker-away = They're away helping someone themselves right now.
wg-mentor-visit-refused-cooldown = Wait { $seconds } seconds before visiting again.
wg-mentor-request-refused-denied = They said not now. You can ask again in { $seconds } seconds.
wg-mentor-request-expired = They didn't answer, so your request was dropped.
wg-mentor-request-unclaimed = The question isn't yours any more, so your request was dropped.
wg-mentor-request-replaced = A member of Staff went to them at once, so your request was dropped.
wg-mentor-visit-waiting = Waiting for their answer.
wg-mentor-visit-cancel = Withdraw Request
wg-mentor-visit-staff-label = Staff, Without Asking:
wg-mentor-visit-staff-hint = These start at once. The player is told a member of Staff came.
wg-mentor-watch-active-staff = A member of Staff is watching.
wg-mentor-visit-stop-all = End the Visits
wg-mentor-visit-scan = Medical Scan
wg-mentor-visit-scan-tooltip = Open a health scan of the player you're with. They're told you looked.
wg-mentor-visit-scanned = The Mentor ran a medical scan on you.
wg-mentor-visited-alert-name = A Mentor Is with You
wg-mentor-visited-alert-desc = A Mentor is watching or with you as a critter. Open Mentor Help to stop it.
