# Aetheia · Unity secure entry reliability

Phase 2 · 19 December 2026 · Unity 6000.5.7f1

## Scope and contracts

Reviewed roadmap task 2 and the current GameServer Network/CharacterSelection.cs, ClientConnection.cs and World.cs. GameServer permits 32 requests after admission, including the final 110. Each enabled extension requests binary version 1 after accepted 109 and before 110. No separate capability acknowledgement exists. The 114 baseline probe belongs to gameplay and costs no selection request.

## Changed runtime files

| Unity path | Change |
| --- | --- |
| Assets/Scripts/LoginManager.cs | Capture capabilities at selection start. Guard selection, creation and Enter callbacks against retired UI and sessions. Disable creation when the remaining budget permits selection only. Transfer the existing pending read into entry. |
| Assets/Scripts/Server/SecureCharacterClient.cs | Charge 106, 112 and 108 at the write site. Charge a second 106 only after a successful 113. Keep idle read, response and refresh under the same turn. |
| Assets/Scripts/Server/GameplayChannel.cs | Centralize the immutable capability plan, request reservation, inbound allowlist and stage rules. Allow only one entry attempt. Close and clear state on failed entry or disposal. |
| Assets/Scripts/Server/ClientPacketReader.cs | Reject overlapping frame reads and release the guard in finally, including after fragmented reads and failures. |
| Assets/Scripts/Server/GameServerConnection.cs | Validate live and replayed routes, check channel ownership during installation, clear the owner pose on teardown and retain the existing gameplay handlers. |

With all supported options on, selection needs five remaining requests (108, 126, 130, 122, 110). Creation needs seven to allow for 112 and the mandatory 106 refresh. The plan derives its cost from the actual frames. A failed creation consumes just 112. A failed selection consumes 108. If another selection cannot fit, the client requests a fresh login.

## Entry behavior

| Stage | Handling |
| --- | --- |
| Before 111 | Stage negotiated 123 and 124 privately. Require potion readiness before inventory and acceptance. Buffer ordered world events, including negotiated 127 and 131. Reject premature poses and unexpected control frames. |
| Accepted 111 through baseline | Write the existing ASCII 1 probe in 114, retain intervening events and require a valid baseline as the first 115. Reject repeated acceptance and late configuration. |
| Installation and play | Replay on Unity's thread in arrival order. Require one local spawn at installation. Route negotiated feedback and ongoing potion state without a second reader. Preserve ordinary pose, equipment and warehouse handlers. |

The 64 MiB pre-entry limit includes a 64-byte allowance per frame, including consumed initialization frames. The existing write semaphore keeps batches together and skips movement when busy. Cancellation closes the owning transport. A failed attempt cannot install its staged state. Late receive completions are checked against the active channel.

128 and 133 stay disabled. Unnegotiated 129 and 134 are rejected. Packet 130 still serves existing monster aggression only. No resurrection, SP, summoning, additional effect UI, catalog activation or packet format changes were made. Phase 1 movement logic is unchanged.

## Verification

Unity's bundled Roslyn compiler returned exit code 0 for both Editor and Windows development player Assembly-CSharp using Unity-generated response settings with the current project source list. Existing obsolete API warnings occurred in OverheadChatBubble for both targets and BearContactRun for Editor. Diagnostics are in Builds/SecureEntry/E.log and PDev.log. No executable was packaged.

| Final checks | Passed | Evidence under Builds/SecureEntry |
| --- | ---: | --- |
| Secure entry, simulated in Editor | 91/91 | entry.txt |
| Movement, simulated Play Mode | 29/29 | movement.txt |
| Monster synchronization, simulated Play Mode | 29/29 | monster.txt |
| Potion synchronization, simulated Play Mode | 132/132 | potion.txt |
| Total | 281/281 | Each assertion counted once |

The new fixture covers four supported option combinations, boundary reservations, successful and rejected creation, delayed UI commands, fragmented reads, pending-read handoff, overlap rejection, early feedback, stage and direction violations, entry rejection, interrupted snapshots, cancellation before and after 111, serialized writes and reconnect isolation. To rerun it, temporarily copy Builds/SecureEntry/EntryChecks.cs into Assets/Scripts, refresh Unity, run Tools → Aetheia → Run secure entry checks in Edit Mode and remove the temporary copy.

The previous suites used the recovery scene and simulated frames. Temporary runners redirected results and skipped potion screenshots and end-of-frame waits. All original assertions were retained. The first combined run stopped in the movement fixture with “Gameplay connection is unavailable” during simulated installation. Two isolated reruns passed with diagnostics confirming an enabled component, no prior channel or pending connection and an open fixture transport. The first failure's cause remains unconfirmed. The remote test object has no Animator. Temporary runners were removed after testing.

## Limits

No authenticated login, actual TLS timing, live multiplayer or production database testing occurred. Delayed UI was simulated by holding commands and frame reads. The buffer cap was reviewed in code without a full memory stress run. Server regression groups were not rerun. GameServer, LoginServer and MySQL remained untouched.
