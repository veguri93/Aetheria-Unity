# Unity Server Defence Integration — Phase 5B

30 December 2026. This supersedes previous instructions to unlock administration changes through history.

## Operator workflow

The compact Main, Character, NPC and Server tabs retain their three-column layout. Server has Announce and Online Players. Check Status appears only for a pending recovery UUID with status permission. History windows, pagination, search and the history, lowerlogs and logs routes have been removed. Only the server owner can inspect Admin and Suspicious files.

Unity matches the 49 registered server commands. Prefix a command with // in chat. Current authorization still comes from the server.

- Panel and lookup — admin, status, character, directory, inspect, record, inventory, equipment, skills, quests, warehouse, online.
- GM and travel — invul, invisible, heal, res, mp, coords, teleport, goto, summon.
- World — npc, npcs, kill, spawn, delete, respawn.
- Character — healplayer, resplayer, level, xp, setxp, sp, setsp, additem, removeitem, gender, class, rename, grantskill, removeskill.
- Moderation and server — mute, unmute, kick, ban, permban, unban, announce, access.

The server aliases help and remove are excluded from this count. Unity generates the once prefix internally. Enter the underlying durable command directly.

## Scoped recovery and authorization

Packet 155 carries `1|sequence|once UUID command arguments` for the 18 durable command names, including typed changes. The 240-character and 256-byte limits include the prefix and framing respectively. Runtime operations and reads remain unkeyed. Before sending, Unity exclusively creates and flushes `gm-<characterId>.pending` under Application.persistentDataPath. It contains only the action and UUID. A missing writable store or conflicting marker blocks durable submission. A subsequent session on the same installation loads the acting character's marker without sending anything.

Packet 156 matches sequence, original command and durable envelope UUID. A confirmed response ends that intent. Pending requests block double clicks. Timeout, unconfirmed, duplicate, partial and oversized outcomes never trigger replay. Use Server → Check Status or `//status <operation-UUID>`. Status has its own sequence and envelope UUID. Only matching data.operation and state committed resolve the held durable write. A mismatched UUID, unknown result, timeout or access error leaves the hold intact. Refresh the affected inspection after recovery. Closing the panel discards old presentation callbacks while correlated results still reach System Chat. Permission pushes clear stale windows and powers. A delayed self-demotion reply cannot restore capabilities.

The server checks the same acting account and character, OpenAdmin and current permission for the original action. Runtime-only timeouts have no durable receipt and block further changes in that session. Ask the server owner to reconcile unknown results before any further action. Keep server recovery holds in place. Local markers do not follow a GM to another computer or coordinate different installations. Do not delete a marker to retry a grant.

## Notifications and skill state

Private packet 25 carries `61|[Suspicious] ... [incident UUID]`. Unity passes the entire plain-text body directly to the existing System Chat scroll area, even with no panel. It sends nothing back. Active-channel checks exclude delayed reads from a replaced connection. Session teardown clears private rows. The server controls recipients and delivery. Unity makes no judgment from skill names or missing ranks.

Existing packets 40 and 36 stage effective skills and shortcuts until complete ownership pages 143 arrive. The skill book prunes lost toggle IDs before notifying subscribers. Packet 39, cast and effect updates 147–148, entity events, resources and final ratings 141 continue to control their respective state. Unrelated effects and cooldowns remain server-driven. A zero reuse sample clears the timer. Unity does not infer effect removal from a missing skill or recalculate passives.

A changed owner class in 140 invalidates obsolete trainer offers. Reopen the authorized NPC dialogue for fresh 144 options. Self-inspection refreshes or invalidates when ownership or class changes. Periodic character inspection now checks class ID. A successful class edit reloads the profile. A skill-unverified rejection defers the change for server review and refreshes the selected profile and permitted skills without reporting removal.

## Files under Assets/Scripts

- Server/AdminSession.cs, Server/GameServerConnection.cs, UI/AdminPanel.cs, UI/AdminWorld.cs and UI/AdminCharacter.cs handle authorization, commands, recovery and inspection.
- Server/Packets/SystemMessagePacketHandler.cs and Server/ChatManager.cs handle private delivery and cleanup.
- Server/ClientSkillBook.cs, SkillS/SkillToggleTracker.cs and Monsters/NpcHtmlWindow.cs reconcile owner state and trainer presentation.
- AdminChecks.cs, TrainingChecks.cs and PhaseNineRunner.cs provide regression coverage. The optional Builds/Catalog/defence selector runs the combined inventory/administration fixture and training fixture. The normal runner remains available.

## Fresh verification

The existing Unity 6000.5.7f1 Editor ran isolated fixtures in Assets/_Recovery/0.unity. Each suite counts once across the full pass and focused rerun. An initial stale Editor run, an interrupted fixture session and a cooldown fixture that supplied zero while expecting a running timer were excluded. The corrected snapshot reports 7,500 ms remaining on an 8,000 ms cooldown.

| Area | Passed |
| --- | ---: |
| Administration | 361 |
| Training | 105 |
| Import, quest inventory, tooltips, mouse | 17 + 45 + 40 + 49 |
| Entry, catalog, gear | 91 + 78 + 136 |
| Presentation, owned entities, engineering | 144 + 153 + 379 |
| Movement, monsters, potions | 29 + 29 + 132 |
| Progression, visibility, combat, effects | 38 + 38 + 39 + 63 |
| Total across 19 suites | 1,966 |

Previous total 1,947. Retired 26 administration assertions covering three advertised commands, twelve history recovery checks and eleven history-window steps. Added 38 administration and seven training checks, net +19. Administration changed from 349 to 361. Registry 51 − 3 + status = 49/49 matched. Separate class paths passed 111/111 (23 active, 88 preview).

Simulations covered UUID persistence, duplicate rejection, scoped status, closed-panel results, all five notification outcomes, disconnect cleanup, 3→2/1/0 reductions, skill-unverified inspection, corrected ownership, temporary grants, shortcuts and cooldowns. Existing suites tested class/profile display, interrupt, cleanse and rating updates separately. End-to-end class transition ordering, server recipient filtering and reconnect under real transport loss remain unverified live.

Editor and Windows development player script compilation succeeded with zero errors and respectively five and one pre-existing warnings in the project response-file builds. The full Windows x64 development build succeeded with zero errors and one warning. Output is `Builds/Phase17/Client-20261230-224432/Aetheia.exe`. The directory name comes from the existing builder.

## Activation

Run the Phase 5A GameServer with existing administration enabled and a working private log directory. Use the complete new client folder or refreshed Editor with secure entry and the existing training, views and combat capabilities. Skill notifications require server-authorized OpenAdmin, ViewCharacter and ViewSkills. No Inspector wiring, new network protocol, database migration or permanent catalog activation is required. No server deployment, live login, multiplayer test or MySQL change was performed. GameServer and LoginServer remained read-only.
