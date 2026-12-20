# Aetheia Unity Phase 5 — Authoritative combat feedback

20 December 2026

## Behavior

The existing secure entry batch requests packet 126 with the monster synchronization option. The single reader retains its existing stage and session checks. Opted-in sessions use the 127 outcome exclusively for combat text. The handler parses the current version, both namespaced positive IDs, skill ID, three binary flags and nonnegative Int32 losses. It resolves P through the local world session or remote player dictionary and M through the active runtime monster dictionary. Template IDs are never used as player or monster identities.

| Direction | Current senders | Presentation |
| --- | --- | --- |
| Player to monster | Basic attacks, direct damage and periodic ticks | Local basic swing stays with matching packet 88. Remote basic attacks request the existing Attacking state when present. Skill effects do not restart attack animations. |
| Player to player | Direct skill damage and periodic damage | One log line per outcome with HP and CP separated. |
| Monster to player | Basic monster scheduler | One existing swing per valid attempt, including misses. The actor does not turn toward the observing client. |

The existing combat panel shows plain text with resolved participants, skill ID when nonzero, hit or miss, critical and shield block flags and actual losses. A zero-loss hit remains a hit. Existing message colors distinguish outgoing, incoming, critical and observed outcomes. Only the latest 128 impact rows are retained and reused. The separate system messages are unaffected by recycling. There are no new popups.

## Ownership and overlap

- Packets 12 and 16 still apply server HP. Packets 31 and 32 remain authoritative for player vitals and monster HP. Existing death and respawn handling remains in charge. Packet 127 never writes vitals, target, aggro or pose.
- The current server uses 88 for the basic attack attempt result, including accepted misses. It is not evidence that damage occurred. No hit is synthesized from skill requests or acknowledgements.
- When 127 is enabled, suppress the damage lines from 12 and 16, the duplicate swing from 16 and only packet 25 message IDs 3, 19 and 56. These are PvP damage echoes and the attacker miss message in current server code. Other system messages keep their original route. Without negotiation the original paths remain active.
- No comparison by value or elapsed time is performed. Each valid 127 is independent, including identical multi-hit and periodic events. Basic attacks may send 127 before 12. Skills and ticks can send lethal 12 before 127, so the registered corpse can still receive the final positive skill damage line. No corpse animation is started.
- Unresolved participants suppress the log line. A live monster can still play its source-only swing when its victim model is missing, preserving prior observer behavior. Despawned monsters and removed players cannot be resolved. Packet 131 still controls local aggression and packet 38 controls monster facing. Secure cleanup removes the impact rows. There is no pending event cache to cross sessions.

## Files

Paths are relative to C:\My project.

- Assets/Scripts/Character/PlayerManager.cs and RemotePlayer.cs — session lookup and guarded remote basic swing.
- Assets/Scripts/Server/ChatManager.cs and GameServerConnection.cs — bounded chat presentation, session cleanup and negotiated routing.
- Assets/Scripts/Server/Packets/MonsterFeedbackPacketHandler.cs — 127 interpretation with existing 131 behavior.
- Assets/Scripts/Server/Packets/MonsterDamagePacketHandler.cs, PlayerDamagePacketHandler.cs and SystemMessagePacketHandler.cs — keep legacy state and suppress overlapping presentation only for opted-in sessions.
- Builds/CombatFeedback/CombatChecks.cs — isolated Editor fixture. Compiler output and per-suite logs are alongside it.

## Verification

Unity 6000.5.7f1 compiled the final Editor and Windows development player Assembly-CSharp scripts with the Unity Roslyn compiler and Bee response files. Both exited 0. Existing obsolete API warnings remain in OverheadChatBubble and the Editor-only BearContactRun. No executable was built. The refreshed Editor source list excludes temporary runners.

| Suite | Passed | Log in Builds/CombatFeedback |
| --- | ---: | --- |
| Secure entry | 91/91 | entry.txt |
| Movement | 29/29 | movement.txt |
| Monster synchronization | 29/29 | monster.txt |
| Potion synchronization | 132/132 | potion.txt |
| Progression | 38/38 | progression.txt |
| Item and skill visibility | 38/38 | visibility.txt |
| Combat feedback | 39/39 | combat.txt |
| Total | 396/396 | E.log and PDev.log contain compilation results |

Secure entry ran in Edit Mode. Gameplay suites used isolated Play Mode runs in Assets/_Recovery/0.unity. Prior assertions were retained with redirected logs and potion screenshot waits omitted. The combat fixture used a fragmented memory stream for entry and the gameplay dispatcher for outcome sequences. It checked actual log rows, actor lookup with identical numeric player and monster IDs, HP and CP authority, remote monster triggers, misses, combined critical and block flags, equal-value hits, periodic ordering, malformed events, despawn, paired respawn, bounded reuse and reconnect to a session without 126. The remote player Animator exposed the Attacking state. Animation quality was not visually assessed.

To replay just combat, temporarily copy Builds/CombatFeedback/CombatChecks.cs into Assets/Scripts. From an Editor script with the recovery scene open in Edit Mode, set UnityEditor.SessionState.SetBool("CombatChecks", true) and call UnityEditor.EditorApplication.EnterPlaymode(). The fixture exits automatically and replaces combat.txt. Remove the temporary copy and its generated metadata afterward.

## Limitations

- The server broadcasts 127 world-wide. Resolved remote fights can make the log busy. The row limit bounds retained UI, not incoming event volume. A visibility policy or scoped observer delivery would require server support for private encounters.
- Version 1 has no event sequence, attack correlation, hit index, life generation or periodic marker. Unity cannot distinguish a repeated 127 from another legitimate attack, reconstruct a dropped outcome, or reliably place a late frame after ID reuse. A source-only monster swing remains possible when a victim has left. No missing outcome is synthesized from legacy packets.
- There is no wind-up timing, damage school, absorption amount, healing attribution or dedicated summon identity in 127. These require future protocol support. Skill IDs are shown as IDs, without guessing damage type or replaying a cast on every tick.
- No authenticated testing, live two-client run, server regression run or production load benchmark was performed. GameServer was read-only. No server, database, combat formula, packet format, catalog, summon or later roadmap changes were made.
