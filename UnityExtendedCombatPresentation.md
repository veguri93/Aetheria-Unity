# Aetheia — Unity extended combat presentation

Phase 14 implements server presentation version 1 for the existing Unity gameplay scene. The client renders action milestones and applied outcomes. Server resource, movement, death, progression, cooldown and equipment packets keep their existing responsibilities.

## Files

All script paths are relative to `Assets/Scripts`. The four new scripts have Unity-generated .meta files.

| Area | Files |
|---|---|
| Negotiation and routing | LoginManager.cs, Server/GameplayChannel.cs, Server/GameServerConnection.cs |
| New parser, session and presentation hooks | Server/CombatWire.cs, Server/CombatSession.cs, Server/CombatCues.cs |
| Input, attacks and lifecycle | Character/PlayerCombat.cs, Character/PlayerMovement.cs, Character/PlayerInteraction.cs, Character/PlayerHealth.cs, Character/PlayerManager.cs, Character/TargetManager.cs, Monsters/Monster.cs, Monsters/MonsterManager.cs |
| Skill metadata and hover previews | SkillS/SkillDatabase.cs, SkillS/SkillEntryUI.cs |
| Effect and offer UI | Character/BuffBarUI.cs, Character/BuffSlotUI.cs, Character/RespawnWindow.cs |
| Legacy feedback routing | Server/Packets/MonsterFeedbackPacketHandler.cs, Server/Packets/SystemMessagePacketHandler.cs |
| Isolated checks | PresentationChecks.cs (new), PhaseNineRunner.cs |

## Entry and compatibility

The serialized LoginManager setting `requestCombatPresentation` defaults on for the Phase 13 deployment. **Disable it before connecting to older builds.** There is no feature probe or automatic downgrade. Selection reserves one additional ordinary request for 146, sent once after accepted 109 and before 110. The complete binary frame is `03 00 92 00 01`. There is no ACK. Metadata has a separate budget. The same session reader buffers entry through accepted 111 and the initial pose. Initial 148 must include a complete local state matching the player session in 7. The existing writer serializes requests including resurrection answers. Capability 133 remains off.

CombatWire validates version 1 ASCII text, exact field counts, invariant numeric ranges, keys, masks, effect columns, reason vocabulary, page order and complete private or redacted outcomes. Invalid frames throw into the existing entry or gameplay connection failure path. Stale revisions and sequences are ignored. Buffered presentation is installed on the Unity thread. Exiting a session discards its listeners, masks, cast records, effects, offer state and history.

Without 146 the existing 126/127, 130/131 and 52–55 paths continue. With 146, 147 owns impact feedback. Legacy 12 and 16 still update health, 32 retains target health and 88 handles local basic acceptance. The client suppresses duplicate 127 outcomes, aggregate icons, indexed 131 add/end events, 131 resist/interrupt echoes and redundant system messages 3, 18, 19 and 56. Aggro, strip and offer notices remain available via 131. Packet 39 owns toggle state and packet 37 owns reuse starts.

## Action lifecycle and timing

147 carries one event per frame.

`1|sequence|actionId|elapsedMs|sourceKey|targetKey|rootSkillId|concreteSkillId|kind|effectIndex|ordinal|durationMs|flags|hp|mp|cp|absorbed|shieldPrevented`

Actor keys use kind, runtime ID, life or generation, and owner session. P and M occupy separate namespaces. X is unavailable. Historical sources supply attribution only. U keys are decoded without enabling unit rendering or commands. Discovery and removal stay with the existing world registries. New lives clear previous presentation. Actor status revisions are tracked separately from the action sequence so late replay can carry earlier revisions. World sequence gaps are normal. A bounded history of 4,096 recent action IDs checks source and skill continuity. Multiple targets, ordinals and periodic events can share one ID.

- Start records the anchor, receipt time, elapsed time and server duration. The local HUD shows progress on the unscaled session clock. Reaching 100% waits for an authoritative result. A matching complete, cancel or interrupt ends the wind-up. A ten-second grace interval after the expected duration bounds abandoned visuals without creating a hit or a completion.
- Complete means activation succeeded. Only individual outcome events report strikes, restoration and transfers. Toggle transitions, resistance and revival are separate cues. A first observed impact needs no prior cast.
- Physical and magical hits, ticks, misses, criticals, effective shield blocks and lethal outcomes use bits 1, 2, 4 and 8. The combat panel keeps signed applied HP, MP and CP deltas separate from consumed absorption and the pre-scaling shield difference. Drain and transfer may have different amounts. Zero-gain heals do not claim success. Observer dashes stay unknown. Packets 20, 31, 34 and party updates remain authoritative for resources.

## Animation and future visuals

CombatCues publishes action events with resolved endpoints, skill animation and VFX keys and available packet 140 player identity and equipment templates. Subscribers can use Published for activation, trails, projectiles, individual impacts, healing and area effects, Casting for normalized progress and current blocking, EffectsChanged for persistent statuses, and Removed for cleanup. Subscribers must use the active session and actor life. Never complete a cast, apply an effect or send damage from an animation callback.

The existing player Attacking and monster Attack paths handle swings. Packet 88 supplies the local interval. A basic 147 resolves directly and carries no invented wind-up. The extended path does not wait on an animation state exit to unlock gameplay. Physical activations can fall back to Attacking. Existing death, idle, movement and respawn handling stays in place. Optional Casting, Skill, Interrupted, Hit and Resurrection states are checked before playback. The inspected controllers lack dedicated states for these actions. The HUD, log and hooks still work. No permanent clips, controller edits, particles or art were added. Clip-specific retiming, detailed remote reactions and projectile travel need authored assets.

Skill book hover uses the validated cast range, radius and angle. Single-target previews show range and an anchor line. A self marker, self and target circles, party radius, cone and line footprints are projected from current scene transforms. Line radius is half-width. These flat guides do not test terrain, enumerate targets or send requests.

## Effects and controls

148 uses `1|revision|actorKey|blockedMask|pageIndex|pageCount|rows`. Pages carry up to 12 rows. Each complete revision replaces that actor's state. The registry retains source, action ID, stable and concrete skill IDs, index, kind, stacks, sampled time, capacity, actions, slow factor and interrupt policy. Owner slots reconcile by concrete ID and index. Reapplication updates the action identity and deadline. Expiring a displayed row never independently lifts the server mask. New revisions handle cleanse, dispel, barrier consumption and all overlapping restrictions.

| Bits | Unity behavior |
|---|---|
| 1, 2 | Stop voluntary travel and constrain facing. Suppress the shared movement request while locked. Incoming 115 corrections, teleports and respawns keep their revision checks. |
| 4 | Stop basic attack requests. |
| 8, 16, 32 | Gate A1, A2 and toggle activation. Active toggle shutdown retains the server exception outside dead lockout. |
| 64 | Block potion submission before reserving an item. |
| 128 | Check the metadata weapon requirement. |
| 256 | Restrict hostile choice, preserve friendly exceptions and allow an unambiguous forced player target. No automatic target switch. |
| 512 | Mark the current cast blocked while waiting for its terminal event. |
| 1023 | Dead player lockout. |

The mask controls input independently of icon names. Packet 141 already contains effective speed. Unity does not multiply it by the slow factor. Forced fear movement remains on the server pose path.

Observer effects retain only public controls and expire outside the 64-unit horizontal scope. An empty observer list reveals no private barrier or passive information. **Crossing into combat range during an existing effect does not by itself trigger a new snapshot.** The client waits for a published change or a new session replay. It sends no snapshot request. There is no historical cast replay or continuous remote health subscription.

## Resurrection

Keep 130 enabled for 131 offers. Confirm or decline once via the existing 132 payload `1|token|1` or `1|token|0`. The visible panel closes on submission. A separate pending token survives an earlier respawn packet. Private 149 uses `1|token|result` with accepted, declined, expired, stale, replaced or rejected. Only matching tokens dismiss an offer. A dash for invalid token text never clears another request. Immediate revival can have no visible offer. Duplicate results are ignored. Packets 19, 115, 31 and 34 restore pose and resources. No experience recovery or penalty is inferred.

## Phase 15 boundary

Future integration requires opt-in 133 and independent 134 discovery keyed by object ID and generation. Resolve owners separately, retire visuals on unit end and use 134 for placement, vitals and commands. Keep 147 impact cues distinct from transient unit messages. Historical source references must never spawn units. Unit targeting and commands remain disabled.

## Verification

Unity 6000.5.7f1 compiled both Editor and Windows development player scripts with zero errors. The project Roslyn response files included the new runtime sources and the Editor fixture. Five pre-existing warnings appeared in the Editor script compile and one in the Windows compile. This was script compilation only. No standalone player was packaged.

The batch Editor process exited during startup. The existing Unity Editor completed the isolated Recovery scene runs. Historical logs and preliminary attempts were moved aside before the final run. Each new file was checked for contiguous assertion numbers and a final PASS marker.

| Fresh suite | Passed |
|---|---:|
| Entry | 91/91 |
| Catalog | 78/78 |
| Movement | 29/29 |
| Monsters | 29/29 |
| Potions | 132/132 |
| Progression | 38/38 |
| Visibility | 38/38 |
| Legacy combat | 39/39 |
| Advanced effects and resurrection | 63/63 |
| Equipment and ratings | 136/136 |
| Training, skills and shortcuts | 98/98 |
| Previous checks | **771/771** |
| Extended combat | **144/144** |
| Combined Unity checks | **915/915** |

Separate class path verification against the newly compiled assembly passed **111/111**, comprising 23 active and 88 preview paths. The permanent character catalog remains inactive.

The final logs are in Builds/Catalog, Builds/Phase10/gear.txt, Builds/Phase12/training.txt and Builds/Phase14/presentation.txt. Builds/Phase14 also holds E.log, PDev.log, paths.txt and the compiler response files. The focused fixture exercises fragmented entry, malformed input, multi-page and late state, multi-hit and multi-target outcomes, controls, forced movement, UI and resource separation, lifecycle, token correlation, preview geometry and disconnect. It uses simulated frames. The counters do not include preliminary runs, server tests or authenticated gameplay.

Visual fit at different resolutions, actual network latency, controller transitions on every body, dense observer scenes and live multiplayer remain unverified. No server, database or permanent gameplay content was changed.

