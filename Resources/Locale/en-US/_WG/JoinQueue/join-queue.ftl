join-queue-title = WOLFGATE // QUEUE
join-queue-leave = LEAVE QUEUE
join-queue-leave-reason = Left the queue.

join-queue-server = SERVER FULL
join-queue-server-value = { $players } / { $cap } PLAYERS
join-queue-place = YOUR PLACE
join-queue-place-value = { $position } OF { $total }
join-queue-place-next = NEXT IN LINE
join-queue-entering = SLOT OPEN. ENTERING THE GAME.
join-queue-waited = WAITED
join-queue-estimate = ESTIMATED WAIT
join-queue-estimate-unknown = NOT KNOWN YET
join-queue-estimate-soon = UNDER A MINUTE
join-queue-estimate-minutes = ABOUT { $minutes } MIN

join-queue-note-auto = KEEP THE GAME OPEN. YOU'LL JOIN AUTOMATICALLY WHEN A SLOT OPENS.
join-queue-note-hold = IF YOU DISCONNECT, YOUR PLACE IS HELD FOR { $time }.
join-queue-hold-seconds = { $seconds } SECONDS
join-queue-hold-minutes = { $minutes } MINUTES

join-queue-arcade = PLAY WHILE YOU WAIT. ONLY YOU CAN HEAR THE GAME. NO PRIZES.
join-queue-arcade-play = PLAY { $game }

join-queue-admin-waiting = Player {$name} is waiting in the join queue.
join-queue-admin-admitted = Player {$name} joined from the join queue.
join-queue-admin-idle = Player {$name} was disconnected to make room for the join queue after { $minutes ->
    [one] 1 inactive minute
   *[other] { $minutes } inactive minutes
} in the lobby.

join-queue-idle-warning = The server is full and players are waiting to get in. You seem to be away: move your mouse over the game or press a key within { $seconds ->
    [one] 1 second
   *[other] { $seconds } seconds
}, or you will be disconnected to make room.
join-queue-idle-disconnected = The server is full, and you were inactive in the lobby for { $minutes ->
    [one] 1 minute
   *[other] { $minutes } minutes
}. You were disconnected so a waiting player could join. If you connect again, you wait in the queue.
