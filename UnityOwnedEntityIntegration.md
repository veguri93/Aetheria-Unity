# Aetheia — Unity owned entity integration

Phase 15 connects server-owned units to Unity’s existing secure session, targeting, metadata and combat systems. It adds no permanent skill trees, models, animations, effects, gameplay formulas or database changes. The server still decides when a unit exists, what it can do and which actions succeed.

## Files

Paths are relative to `Assets/Scripts`. New scripts have Unity-generated .meta files.

| Area | Files |
|---|---|
| New runtime components | Server/OwnedFrame.cs, Server/OwnedRegistry.cs, Character/OwnedActor.cs, Character/OwnedPanel.cs |
| Negotiation and routing | LoginManager.cs, Server/GameplayChannel.cs, Server/GameServerConnection.cs |
| Target selection and identity | Character/PlayerInputController.cs, Character/PlayerInteraction.cs, Character/TargetManager.cs, Character/TargetInfoUI.cs, Character/PlayerManager.cs |
| Eligibility and UI | SkillS/SkillDatabase.cs, Server/Packets/PartySnapshotPacketHandler.cs, UI/PersistentUIPosition.cs |
| Correlated presentation | Server/CombatSession.cs, Server/CombatCues.cs |
| Editor fixtures | OwnedChecks.cs (new), PhaseNineRunner.cs |

The implementation follows roadmap Task 15, AdvancedSkillMechanicsPhase3.md, SkillContentAuthoringGuide.md, ServerExtendedCombatPresentation.md, ServerMetadataArchitecture.md and the Unity Phase 10, 12 and 14 reports. The identity reference available here was UnityCharacterCatalog.md. The requested UnityCharacterCatalogAndIdentity.md was absent. The server’s EntityService, EntityBrain, OwnedUnit, EntityCatalog, SkillArea and targeting code were inspected read-only.

## Session and protocol

LoginManager.requestOwnedEntities defaults on for the current server. **Disable it before connecting to an older server without 133–135.** This opt-in is independent of 146. There is no feature probe, automatic retry or separate ACK.

After 109 Accepted, the selection budget includes one request for 133. Its complete frame is `03 00 85 00 01`. The combined configuration reserves eight optional requests plus 110. The same reader checks 134 during entry, including snapshots before 111, and routes later events only on the admitted session. Server frames use a little-endian u16 body length including the two-byte ID. The 134 version 1 ASCII vocabulary is validated as a subset of UTF-8. The decoder checks size, field counts, positive IDs, positive Int64 generation, finite poses, resource bounds, mode, kind, time and end reason. Protocol errors enter the existing connection failure path.

```text
1|spawn|id|generation|ownerSessionId|templateId|kind|model|x|y|z|yaw|hp|maxHp|mp|maxMp|remainingMs|mode|destructible
1|state|id|generation|x|y|z|yaw|hp|maxHp|mp|maxMp|mode
1|cast|id|generation|skillId|targetKind|targetId|windupMs
1|hit|id|generation|skillId|targetKind|targetId|0
1|trigger|id|generation|skillId|targetKind|targetId|0
1|end|id|generation|reason
```

A missing unit capability leaves deployment and unit targeting unavailable. Existing ordinary player, NPC, monster, potion, skill book and shortcut routes stay in place. Without 146, unit cast and attempt cues come from 134. The existing legacy combat feedback path remains independent.

## Registry and visual presentation

Only spawn creates a shell. The session registry retains the greatest generation seen for each object ID, including retired actors. A repeat spawn does not reset position or lifetime. Incompatible owner, type, model, template or destructibility for the same live generation is a protocol error. State, cast, attempt and end require the matching live generation. Combat U keys additionally require the matching owner. A replacement disposes of the previous selection, health binding, visual and combat state before creating a new shell. Separate object IDs with the same owner coexist.

| Server kind | Supported owner controls |
|---|---|
| Creature, Spirit, Companion, Guardian, Support | Follow, Stay, Attack, Assist, Defend, Passive, Return, Dismiss |
| Turret, Ward, Healer, Rune, Device, Trap | Dismiss only |

Spawn snaps to the received world pose. A bounded queue interpolates timestamped state samples with the same 150 ms playback delay used for remote players. Yaw follows the shortest angular path, including stationary turns. The final pose is held without extrapolation. Follow, return, leash behavior, placement, pathfinding and AI are exclusively server decisions. No unit teleport packet exists in v1. Owner relocation retires units through server end events. The player pose path remains independent.

The numeric model ID is a presentation key. The client looks for a visual-only prefab under `Resources/OwnedEntities/<modelId>` and caches the lookup per session. The inspected player, monster, environment and test prefabs have no verified unit model mapping. Ordinary monster template IDs are a separate namespace. No bindings were invented. The current fallback uses the existing neutral sprite, world nameplate, selection indicator and non-blocking trigger collider. The label identifies a missing model. Kind and object ID serve as the display name. No server-authored unit names or dedicated unit artwork were available. Future visual prefabs should have no autonomous gameplay scripts or movement logic.

## Owner interface and commands

A draggable HUD panel appears for local units only. The arrows cycle all local units. Selecting a local unit also selects its controls. Selecting a foreign unit leaves the active command unit unchanged. The panel shows kind, runtime ID, active index, current mode, destructibility, HP and MP bars and numbers, lifetime and model/template information or the current action. Countdown uses the sampled spawn lifetime and a monotonic clock. Zero on this display does not create a despawn or invent a new lifetime. No CP, private ability timers or charges are assumed.

Packet 135 goes through the existing serialized writer. The maximum payload is 96 bytes. Command names are case-sensitive. Example requests for object 700, generation 101 follow.

```text
1|700|101|Follow|0|0
1|700|101|Attack|0|72
1|700|101|Attack|1|901
1|700|101|Attack|3|701
1|700|101|Dismiss|0|0
```

All non-Attack commands use 0 and 0. Attack requires a current registered player, live monster or current destructible hostile unit. Ownership, connection, life, actor reference and target identity are checked before queuing. Party membership comes from packet 77 even when the party window is inactive. Repeating an identical consecutive order to the same generation within 250 ms is suppressed. A different order or target can proceed immediately. This is a local duplicate-click guard. Sending never edits the displayed mode or removes a unit. Only 134 state or end can confirm an observable change. The server decides ability compatibility, range, control restrictions and final legality.

## Skill targeting and combat

A learned Summon self skill uses the existing packet 33 payload `skillId|2|0|False`. Explicit owned targets use `skillId|3|objectId|False`. The skill must support a single selected anchor and explicitly include owned units. The client checks allied versus hostile choice, excludes monster-only and resurrection ranks and respects destructibility. Existing server validation still applies. Ordinary basic attacks remain monster-only. Selecting a unit clears the legacy numeric target subscription and uses 134 for unit vitals.

The Phase 14 action stream resolves U through object, generation and owner session. Packet 147 carries correlated start, completion, interruption, cancellation and each actual outcome. Packet 134 hit and trigger describe attempts, including misses. They can label the panel but never produce damage, duplicate animation playback or a second combat log entry. A trap attempt spends no client-side charge. Packet 148 keeps private effects, controls and barrier capacity for the owner’s units separate from the player. Foreign views retain public controls only. Unit effects never constrain player input. Packet 149 remains a player resurrection result. No independent unit revive path exists.

The registry handles Owner, Dismiss, Death, Replace, Expired, Leash, Spent, Shutdown and Fault. Server Owner retirement covers owner death, class change and relocation. Owner departure also clears its registry entries. Disconnect drops session state, panel, targets, references and generation history, including when Unity has already destroyed a scene object. Reconnect builds only from the new connection’s snapshots.

## Phase 16 readiness assessment

| Gap observed in the current contracts | Priority | Recommendation |
|---|---|---|
| No owner ability list, command capability mask, available actions or cooldown snapshot. One template can have multiple abilities. | Required before permanent content development | Publish stable entity definitions, owner-visible ability IDs, supported orders and per-ability readiness. A mobile support unit cannot be assumed to have an offensive ability. |
| 135 has no correlation or acceptance/rejection message. A repeated mode and a rejected order may be indistinguishable. | Recommended improvement | Add a versioned sequence and private result with the unit generation, accepted order and reason. Retain authoritative state updates. |
| The source generation is on 135. Target generations are absent from 33, 135 and 134 action anchors. | Recommended improvement | Add a target generation to a negotiated revision if IDs can be reused while commands are in flight. The current client checks identity at submission only. |
| A late observer receives current spawn state without pending cast, original action ID or time remaining. | Recommended improvement | Replay the current action and remaining wind-up with discovery. Never reconstruct earlier hits. |
| Every opted-in observer receives trap discovery. There is no concealment or detection policy. | Required before permanent content development for concealed traps | Enforce visibility on the server before publishing hidden traps. Hiding an already transmitted model is insufficient. Visible traps work today. |
| Crossing the combat radius does not replay existing public effects. | Recommended improvement | Send current public 148 state on scope entry and invalidate on scope exit. Unity sends no speculative request. |
| No authoritative entity display name or model manifest. | Required before permanent content development | Extend public metadata for stable names and models. |
| No charge count, designated target or command expiry. | Safe to defer | Publish private charges and order details only when required by the UI. |
| No prediction, navigation mesh, obstacle or terrain validation and no dedicated unit clips. | Safe to defer for protocol integration | Evaluate traversal against the actual maps and bind authored assets separately. |

**Recommended Phase 16 scope** is a server-only, backwards-compatible extension for definition discovery, owner capabilities and command results. Include server visibility rules if any permanent traps must be hidden. Follow with scoped replay improvements before a separate Unity integration. No Phase 16 changes were made.

## Verification

Fresh Unity run on 23 December 2026, 00:15–00:17 local time. The Editor and Windows development player script assemblies compiled with Unity's Roslyn compiler. Both had zero errors. Five existing Editor warnings and one existing player warning remain. Response files, compiler logs and assemblies are under `Builds/Phase15` (E and PDev). This was script compilation only. No player was packaged.

| Suite | Passed |
|---|---:|
| Entry and catalog | 91 + 78 |
| Movement and monsters | 29 + 29 |
| Potions and progression | 132 + 38 |
| Visibility, combat and effects | 38 + 39 + 63 |
| Equipment, training and combat presentation | 136 + 98 + 144 |
| **Previous checks** | **915/915** |
| **New owned entity checks** | **153/153** |
| **Combined Unity checks** | **1,068/1,068** |
| Class paths, reported separately | **111/111** (23 active, 88 preview) |

The final Play Mode run used isolated fixtures and simulated protocol traffic. Each suite produced a fresh, consecutively numbered log ending in PASS. The completion marker is in `Builds/Catalog/done`. The first nine suites are logged under `Builds/Catalog`, with gear, training, presentation and units under `Builds/Phase10`, `Builds/Phase12`, `Builds/Phase14` and `Builds/Phase15` respectively. Separate class checks are in `Builds/Phase15/paths.txt`. Earlier attempts are excluded.

The focused suite exercises admission and pre-entry replay, event decoding, categories, command and target validation, party membership with inactive UI, generation replacement, interpolation, resources, missing assets, combat attribution and deduplication, lifetime and owner transitions, malformed traffic, reconnect and scene teardown. The final run includes the fix for scene objects destroyed before channel cleanup. No authenticated gameplay, live multiplayer testing, authored summon animation review or server regression run was performed.

