# Aetheia Unity Phase 3 — Skill points and progression

20 December 2026

## Changes

All paths below are relative to C:\My project.

| File | Change |
| --- | --- |
| Assets/Scripts/LoginManager.cs | Request skill points for secure selection through the existing capability and request budget. |
| Assets/Scripts/Server/GameplayChannel.cs | Negotiate 128, classify opted-in 129, stage SP through world entry and discard the session on close. |
| Assets/Scripts/Server/SkillPointSession.cs and its .meta | New typed session state and packet validation. |
| Assets/Scripts/Server/GameServerConnection.cs | Publish installed SP, dispatch live updates and reset the progress view during secure connection cleanup and character installation. |
| Assets/Scripts/Character/PlayerProgressUI.cs | Track nullable signed Int64 SP, disabled status and decimal level progress. Clear name, level, XP and SP together. |
| Assets/Scripts/Character/CharacterInfoUI.cs | Show SP, XP percentage and a non-interactive XP bar in the existing Level row and divider gap. |
| Assets/Scripts/Server/Packets/CharacterStatsPacketHandler.cs | Accept ASCII hyphen and U+2014 em dash for each unavailable attribute. |
| Builds/Progression/ProgressionChecks.cs | Isolated Unity Editor fixture stored outside shipping assets. |

## Behavior

The secure client sends 03 00 80 00 01 after character selection and before 110. With potion and monster synchronization enabled, the batch is 126, 130, 122, 128, 110. The selection budget reserves all five requests. Summons remain off. Legacy connections do not request SP.

The single reader validates version 1 of packet 129. A balance or disabled snapshot is required before accepted 111. The staged state can receive updates while waiting for the owner baseline. Only the admitted session publishes the result. Rejection, cancellation and disposal discard staged state. The view displays Disabled for disabled mode and a dash for unavailable data.

Monster and quest rewards, learn, upgrade and insufficient events all use the transmitted absolute balance. No local credit, deduction or chat message is generated. Existing server messages continue through their original handlers.

The existing packet 26 handler already supplied all four values. The view subtracts the current XP floor from cumulative XP and divides by the distance between floors using decimal precision. Percentages truncate to two decimals. Invalid intervals or XP outside the interval hide the bar and show a dash. Level 99 always displays a full bar. No client multiplier is applied. Packet 20 retains the remaining fields and leaves unavailable attributes unknown.

## Verification

Unity 6000.5.7f1 compiled Assembly-CSharp for Editor and Windows development player with Unity Roslyn and Bee response files. Both exited 0. Existing obsolete API warnings remain in OverheadChatBubble and the Editor-only BearContactRun. Unity also refreshed after removal of temporary test runners. No standalone executable was built.

| Suite | Passed | Evidence under Builds/Progression |
| --- | ---: | --- |
| Secure entry | 91/91 | entry.txt |
| Movement | 29/29 | movement.txt |
| Monster | 29/29 | monster.txt |
| Potion | 132/132 | potion.txt |
| Phase 3 | 38/38 | progression.txt |
| Total | 319/319 | E.log and PDev.log contain compiler results |

Existing assertions were replayed with redirected logs. Potion screenshots and end-of-frame capture waits were skipped. Secure entry ran in Edit Mode. Each gameplay suite used a separate simulated Play Mode session in Assets/_Recovery/0.unity. The prior intermittent movement installation failure did not recur. Both initial and reconnect diagnostics showed an enabled component, no installed channel, no connection attempt and an open fixture stream. The earlier cause remains unconfirmed. Movement code was unchanged.

New checks include fragmented early snapshots, capability bytes and budget, rejection and missing state, updates between 111 and 115, all seven SP kinds, malformed events, Int64 limits, late window opening, single-line TMP fit, XP bar geometry, invalid floors, level changes, level 99, mixed missing attribute tokens, vitals and combat values, disconnect and a different character in disabled mode.

To rerun Phase 3 alone, temporarily copy Builds/Progression/ProgressionChecks.cs into Assets/Scripts. In an Editor script set SessionState.SetBool("ProgressionChecks", true) and call EditorApplication.EnterPlaymode() with the recovery scene open. The fixture exits Play Mode and replaces progression.txt. Remove the temporary copy and its generated metadata afterward.

## Boundaries

No authenticated gameplay, live awards, purchases, persistence, chat delivery or visual inspection across screen resolutions was performed. The layout check used Unity text and transform measurements. Trainer metadata remains limited. GameServer was inspected read-only and its regression groups were not rerun. Its configuration still enables SP and sets experience to 5000.0. No server, database, permanent catalog, skills, equipment, scene or summon changes were made.
