# Aetheia • Phase 17 Unity integration and verification

23 December 2026 · Windows · Unity 6000.5.7f1 · Recovery scene

## Decision and evidence

The current client integrates the Phase 16 contracts. Keep the legacy catalog active. Authoring and closed-alpha gates appear in Aetheia-Final-Unity-Readiness-Audit.html. This is an isolated engineering review. Authenticated accounts, live multiplayer, production data and production performance remain outside its evidence.

The read-only GameServer tree contains ServerOwnedEntityProtocolCompletion.md, EntityProtocol.cs, CombatInterest.cs and the 150–154 allocation in PacketType.cs. The server report records 119 passing groups, a clean Release build and loopback TCP/TLS. These are server-side handoff results. No server suite was rerun or changed here. Task 17's authenticated two-account scenario is deferred under the explicit testing restriction. The character reference is UnityCharacterCatalog.md. The existing Phase 10, 12, 14 and 15 reports and corresponding server metadata, identity, training and combat contracts remain the base references.

## Changed files

Relative to Assets/Scripts. New scripts include Unity .meta files.

| Area | Files |
|---|---|
| Login, session and validation | LoginManager.cs, Server/SecureLoginClient.cs, Server/GameplayChannel.cs, Server/ClientPacketReader.cs, Server/GameServerConnection.cs |
| Metadata and views | Server/PublicMetadata.cs, Server/CharacterViews.cs |
| Unit definitions and orders | Server/OwnedFrame.cs, Server/EngineeringFrame.cs (new), Server/OwnedRegistry.cs |
| Runtime display | Character/OwnedActor.cs, Character/OwnedPanel.cs, Character/TargetInfoUI.cs, SkillS/SkillsWindowUI.cs |
| Wind-up and observer state | Server/CombatWire.cs, Server/CombatSession.cs, Server/CombatCues.cs |
| Editor-only tooling | EngineeringChecks.cs (new), OwnedChecks.cs (shared fragmented duplex fixture), PhaseNineRunner.cs, PhaseSeventeenBuild.cs (new) |

## Secure session and catalog

* Use the serialized requestEngineering switch only with compatible deployments. It is enabled by default here and depends on requestOwnedEntities and requestCombatPresentation. Disable it before connecting to pre-16 servers. Legacy traffic remains independently configurable. Older servers must also have any other unsupported extensions disabled.
* The secure client requests schema 16 once before roster selection when metadata and engineering are enabled. The request is 136 with version byte 16 plus the prior 32-byte SHA-256 or zeros. Validate the 44-byte manifest body, status, revision, 4 MiB maximum, 4,091-byte chunk capacity, ordered indices and final digest. The cache is per certificate, world and schema. Unsupported status skips the transfer without a second request. Invalid content cannot overwrite a valid cache. With metadata explicitly off, runtime frames remain usable with category and numeric fallbacks.
* **Cross-contract finding.** Server CharacterView emits world.Metadata.Digest in 140 even for an extended connection. It is the hash of schema 1. A direct comparison to schema 16 would detach every valid extended catalog. PublicMetadata reconstructs the exact schema 1 envelope in ServerMetadata.Build order from the original raw JSON values. The 140 check uses that projected hash, while 136–138 always use the complete transferred hash. A mismatched 140 still detaches gameplay metadata. Revisit this projection if the server changes serialization or supplies a negotiated digest.
* After successful 109 the complete option sequence is 126, 130, 122, 128, 133, 139, 142, 146, 150, then 110. Options have one binary byte 01. The full entry reserve is ten frames, plus one for 108. The 32-request allowance excludes the metadata exchange and post-111 pose probe. Packet 150 has no acknowledgement. Session routing rejects inbound 150/151, unnegotiated frames and pre-entry results. The reader preserves order through 111 and the 115 baseline, with a 64 MiB staging limit. The existing writer serializes batches and drops busy movement samples. Connection disposal clears pending state and stale callbacks cannot write through a replacement channel.
* Frame lengths are little-endian unsigned 16-bit including the two-byte ID. The gameplay reader now rejects malformed UTF-8 in text ranges before handlers can replace invalid bytes. Binary selection, admission and chunk frames retain their dedicated checks. Engineering payloads use bounded printable ASCII, exact arity, positive identities, non-negative canonical integers and strict enum values.

## Entity metadata and presentation

The optional entities table supports all eleven kinds, stable template ID, nullable name and description, numeric model, model and icon keys, mobility, order bit mask and up to sixteen ordered skill references. Each reference must resolve to the published root and concrete skill. Targets are Auto, Owner, Self, LowestHealth or Nearest with ally information. The verified template must agree with the 134 spawn kind and model. Definitions never create instances. Runtime generation, owner, transform, vitals, command mode and duration remain on the separate registry actor.

The owner panel uses template names, descriptions, icon and ability paging. Order bits in ascending order are Follow, Stay, Attack, Assist, Defend, Passive, Return and Dismiss. A support-only mobile mask omits Attack. Stationary constructs expose only Dismiss. Missing metadata preserves Phase 15 validation and the server rechecks every order. Resources/OwnedEntities resolves explicit safe local keys and the legacy numeric binding when no key exists. Missing artwork uses the existing neutral marker and numeric identity. Player shells, body registry, NPC and monster registries, equipment sockets, SkillDatabase, combat cues and neutral UI fallbacks remain separate by asset type. No unrelated bindings or new art were assigned.

## Correlated orders and private ability state

* 151 sends `1|request|object|generation|order|targetKind|targetId|targetLife` in at most 128 bytes. Only one pending order per session. Short duplicate suppression also applies after a fast reply. Non-Attack orders have three zero target fields. Legacy 135 is mutually exclusive per click.
* 152 returns `1|request|object|generation|order|result`. All four echoed identity fields must match, even if end preceded the result. The panel and system chat distinguish accepted, unavailable, ownership, generation, unsupported, target, restricted and replay. Acceptance does not imply a hit. There is no automatic retry. After ten seconds a missing result is reported as unknown and pending input unlocks. A late unmatched result cannot overwrite a newer command. Mode and resources change from server updates only.
* Attack uses 0 player, 1 monster or 3 owned actor. A visible unit supplies its positive 134 generation. P/M require an observed 147 or 148 life with a resolved actor. Explicit zero is valid. Discovery alone, a pending snapshot alone and an estimated next value never authorize Attack. Death and removal invalidate the proof. A retired life remains a rejection boundary until a newer life is seen. There is no fallback to 135 when proof is absent. **Limitation** — some otherwise valid targets may remain unavailable until qualifying combat traffic arrives.
* 153 is `1|object|generation|mp|maxMp|nextMs|castActionId|castConcreteId|castRemainingMs|rows`. Each semicolon-separated row is `root,concrete,mpCost,cooldownMs,mask`. Replace the entire owner list for the current generation. The panel displays timed values relative to receipt, shared gate, MP, casting and the authoritative cooldown, gate, casting, MP, control, mode and fear flags (1 through 64). Zero flags promise no listed restriction only. Countdown expiry does not clear flags or trigger a cast. There is no manual ability command. The registry ignores foreign and stale availability.

## Combat scope, visibility and cleanup

154 pending carries action ID, two actor keys, root, concrete ID, duration and remaining milliseconds. Resume at duration minus remaining, progress an existing compatible Casting clip and publish no historical start or impact. A clear removes only that wind-up. Re-entry can restore the same ID until a terminal 147. Generation checks, target loss and teardown cancel visual references. No deadline deals damage. Only ordinary authoritative resource packets update character vitals.

Engineering sessions rely on server scope around either endpoint. An interpolated source outside 64 units cannot independently erase a cast still in target scope. A fresh 148 revision replaces indexed effects. Empty zero-mask pages invalidate the observer display. Target detail shows cast progress, remaining effects and stacks. The local buff bar retains its existing ownership rules. Legacy sessions retain the previous distance cleanup. The server's interest index and movement hooks were inspected read-only. Simulations deliver the resulting packets explicitly, without running the server movement scheduler.

Public, Owner and RevealOnTrigger visibility require no local detection. Only 134 discovery creates a selectable unit. Concealed instances stay absent, X attribution reveals no inferred unit, and an authorized reveal may precede a trigger and Spent end immediately. The documented server has no separate hide packet or re-conceal transition. Despawn, replacement and disconnect remove visuals, selection and effects. The client never infers a deployment from metadata, ability state, an effect or a cast.

## Fresh verification

The final run on 23 December 2026 ran from 21:45:24 to 21:47:20 local time. Checked the end marker, contiguous numbered checks and PASS for all fourteen logs. Earlier runs and archived logs were excluded.

| Suite | Passed |
|---|---:|
| Entry | 91/91 |
| Character catalog | 78/78 |
| Movement | 29/29 |
| Monster synchronization | 29/29 |
| Potions | 132/132 |
| Progression | 38/38 |
| Inventory and skill visibility | 38/38 |
| Combat feedback | 39/39 |
| Advanced effects | 63/63 |
| Equipment and ratings | 136/136 |
| Training | 98/98 |
| Extended combat | 144/144 |
| Owned units | 153/153 |
| Phase 17 engineering | 379/379 |
| **Combined** | **1,447/1,447** |

Prior suites total 1,068. New checks include 256 combinations of eight client switches, covering prerequisite gating and frame order. These are deterministic assertions, not 256 TLS connections. Remaining checks include fragmented metadata and cache handling, 140 with the v1 digest, private 153 lists, all eight commands and eight replies, malformed packets, multi-actor recovery, scope exits, re-entry, incomplete life information, one-use traps and reconnect. Separate class path verification passed 23 active and 88 preview labels and child-path checks (111/111). No catalog was activated.

The Editor simulation measured **3.497 ms** for 1,024 synthetic state events across 32 additional actors in a single timed loop. This includes formatting, encoding, decoding and registry dispatch. It excludes network, AI, rendering and frame-by-frame interpolation. No production throughput or latency conclusion follows.

Evidence is under Builds/Catalog (entry, catalog, movement, monster, potion, progression, visibility, combat, effects, stages, done), Builds/Phase10/gear.txt, Phase12/training.txt, Phase14/presentation.txt, Phase15/units.txt and Builds/Phase17 (engineering.txt, timing.txt, paths.txt, registry.csv, compiler responses and logs, destination.txt, build.txt and Boot.log). The registry cross-check enumerated 7 login IDs and 154 game IDs. No duplicate within either namespace. Game 6 and 8 are bidirectional. Game 57 is allocated but deliberately ignored directly by SkillLearnRequestHandler. Unity uses authorized 49. The HTML includes the full direction index, static review boundaries and remaining live checks.

## Windows development client

`C:\My project\Builds\Phase17\Client-20261223-214722\Aetheia.exe`

Unity 6000.5.7f1 compiled the Editor and Windows development player script sets with zero errors and five and one existing warnings respectively. The separate batch Editor invocation exited with code 1 while the project was already open. The active Editor then completed BuildPipeline.BuildPlayer for StandaloneWindows64, Development and DetailedBuildReport with **zero errors and one warning**. The player compiler reports the existing obsolete TMP enableWordWrapping call in OverheadChatBubble.cs. Use lowercase build.txt for the successful build summary and packed resources. BUILD.log describes the earlier batch attempt. No older standalone was replaced.

* The enabled Assets/_Recovery/0.unity is the sole build scene. Verified level0, the managed runtime, UnityPlayer, boot and scripting configuration, public World1PlayerTLS.bytes, Human portrait, male Dwarf, remote shell, item and skill databases, and player, monster and NPC controllers. Assembly-CSharp contains EngineeringFrame, OwnedRegistry, CombatSession, LoginManager, GameServerConnection and PublicMetadata. Editor tests are excluded. All direct managed references resolved among 154 DLLs.
* No privileged credentials were found in the reviewed configuration, common private-key file types, or marker scans of level0, game assembly, global managers, resource assets and sharedassets0. The scene GUID points to a public certificate with HasPrivateKey false. These checks are scoped and cannot rule out every possible embedded secret. This development package contains debugging support and is unsuitable for public distribution.
* Headless startup reached GameManager.Awake. The restricted environment could not resolve Unity cloud configuration and telemetry hosts. The smoke process was stopped manually after initialization. No authenticated network path, rendered standalone interaction, graceful exit or platform-wide dependency sign-off was tested.

## Remaining work

Resolve generation-bearing discovery and long-lived session limits before release. Active actors are capped at 2,048, retained action IDs at 4,096 and pre-entry staging at 64 MiB. Per-session ID history can grow with churn, and a serialized write semaphore alone provides no hard backlog bound. Stress-test large observer bursts and reconnects. Owner orders that time out have an unknown result until state reconciles. Panel and targeting summaries may truncate long localized text. Missing creature art, ten body bindings and equipment/skill visuals remain outstanding. Do not treat static checks of guild, quest, pickup, storage, merchant and trade routes as economic or social transaction verification.

Phase 18 should be a separate readiness decision covering catalog dependencies, staged migration and rollback planning, generation discovery and authorized multiplayer evidence. No Phase 18 implementation, database change, server write, live login or permanent content change took place.
