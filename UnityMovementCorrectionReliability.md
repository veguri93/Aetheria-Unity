# Aetheia · Unity movement correction reliability

Phase 1 · 19 December 2026 · Unity 6000.5.7f1

## Failure and correction

The pre-fix replay used the actual PlayerPose decoder and OwnerPoseState. Baseline `1|0|42|5|0|0|0|0` succeeded. Standalone `1|3|42|6|2|0|1|90` threw `InvalidDataException: Unexpected owner pose sequence.` GameServerConnection.ReceiveGameplay ends the channel on this exception.

GameServer's World.Flee advances the revision through PlayerSession.ForcedStep and sends pose-enabled owners 115 kind 3 alone. PlayerSession.TryWalk sends 51 then 115 kind 3 for rejected movement. Unity previously required 51 in both cases.

The only runtime change is in `Assets/Scripts/Server/PlayerPose.cs`. OwnerPoseState.Accept now separates corrections from teleport. After a baseline, a strictly newer kind 3 may arrive alone or after 51. Pending 19 still requires kind 2. Kind 1 still requires 51. A 51 alone cannot distinguish a teleport from a rejected walk. Both are legal continuations by design. Stale or duplicate poses cannot consume the pending transition.

GameServerConnection still validates local identity before owner acceptance. Existing SetSpawnPosition applies position and yaw, retains the floor overlap safeguard and resets movement destination, vertical velocity and network sampling. The next 114 uses the accepted revision. GameplayChannel skips movement while its writer is busy. An already transmitted frame cannot be recalled and World.TryMovePlayer rejects obsolete revisions. Remote interpolation and secure entry are unchanged.

## Verification

Unity Editor compiled and returned to Edit Mode after the checks. Separate Assembly-CSharp compilations using Unity's bundled Roslyn compiler, current source list and Unity-generated Editor and Windows development player settings both exited 0. Existing obsolete API warnings were in OverheadChatBubble (both) and BearContactRun (Editor). No standalone executable was built.

The batch launch exited before testing. The following runs used the open Editor in `Assets/_Recovery/0.unity`, simulated packets and memory streams. No authenticated gameplay was performed.

| Suite | Passed | Evidence under Builds/MovementReliability |
| --- | ---: | --- |
| Owner and remote movement | 29/29 | movement.txt |
| Monster synchronization | 29/29 | monster.txt |
| Potion synchronization | 132/132 | potion.txt |
| Total | 190/190 | Final runs only |

The movement run covered a moving and stationary owner, 20 consecutive forced steps, invalid frames and identities, busy writer, stationary yaw in packet 114, pending gates, teleport, rejected walk, death, respawn, camera follow, remote interpolation and snap, disposal and a fresh lower revision on reconnect. An initial camera assertion failed with an ambiguous controller lookup. The final fixture selects CameraRoot during a game frame. It checks follow direction numerically. The simulated remote has no Animator, so only transforms were verified. Potion replay kept the assertions and skipped screenshots and end-of-frame rendering waits.

## Reproduction and limits

The retained Editor fixture is `Builds/MovementReliability/MovementChecks.cs`. To rerun, temporarily copy it into Assets/Scripts, refresh Unity, open the recovery scene in Edit Mode and choose Tools → Aetheia → Run isolated movement checks. Check movement.txt for PASS and remove the temporary copy. The fixture uses private members for isolated dispatch. Temporary runners were removed from Assets after verification. E.log and PDev.log contain compiler diagnostics.

Real TLS timing, actual server-applied Fear, camera appearance and two-client gameplay remain unverified. No server, database, wire format, character content, Slow prediction or capability negotiation changes were made.
