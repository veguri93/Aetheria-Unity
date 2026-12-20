# Unity Phase 6 — Advanced effects and resurrection

## Scope and changed files

Paths below are relative to Assets/Scripts unless stated otherwise. Only the Unity project changed. Packet formats, server data, summon negotiation, character catalog and combat rules are unchanged.

- Server/Packets/MonsterFeedbackPacketHandler.cs and new Server/Packets/AdvancedEffects.cs with its .meta route negotiated v1 packet 131. Packet 130 stays in the central capability flow. Existing aggro acquisition and release retain their monster handling. The other events are add, end, resist, interrupt, strip and offer. Resistance, interrupted casts and effects removed by dispel or cleanse use system chat.
- Character/BuffBarUI.cs keeps indexed effects by (skill ID, effect index). Add refreshes or replaces that key. End removes only that key. Indexed effects supersede aggregate icons for the same skill. Legacy packets 52–55 still work independently and cannot erase indexed siblings.
- Character/BuffSlotUI.cs and Inventory/ItemTooltipUI.cs show effect kind, server stacks, receipt-based countdown and source when supplied, including neutral unknown-skill fallback. The positive bar covers Buff, RestoreOverTime, Absorb, Resistance and Immunity. The negative bar covers DamageOverTime, Debuff, Stun, Sleep, Root, Fear, Slow, Disarm, Silence and Taunt. No local crowd control, movement modifiers, healing, absorption math or diminishing returns.
- Character/RespawnWindow.cs adds an offer panel above village respawn, with source name or player ID, remaining time and Accept/Decline. A replacement invalidates old callbacks. Expired, submitted and replayed offers cannot send another answer. Village respawn remains available.
- Server/GameServerConnection.cs sends 132 on the current negotiated gameplay channel through its serialized writer. Payload is 1|token|1 for accept and 1|token|0 for decline. The original 32 hex characters retain their case. The 36-byte payload yields header 26 00 84 00 in hex. Village requests dismiss the offer. Disconnect and session cleanup clear effects and respawn UI. An active-instance check avoids refreshing destroyed equipment UI during scene teardown.
- Server/Packets/PlayerRespawnPacketHandler.cs and Character/PlayerHealth.cs preserve partial HP from 19 instead of setting full HP. Sending an answer never restores resources or relocates the player. Packet 19 and the following 115 kind 2 retain the pose revision gate. Resource updates continue through 31 and 34.
- Builds/Effects/EffectsChecks.cs in the project root contains the isolated Phase 6 fixture. Temporary runner copies and their metadata were removed from Assets.

## Verification

Unity 6000.5.7f1. Final production Assembly-CSharp script compilations used Unity Roslyn with Editor and Windows development player response files. Both exited 0. Existing obsolete API warnings remain in OverheadChatBubble and the Editor-only BearContactRun. No executable build or authenticated gameplay was performed.

| Log in Builds/Effects | Checks passed |
|---|---:|
| entry.txt | 91 |
| movement.txt | 29 |
| monster.txt | 29 |
| potion.txt | 132 |
| progression.txt | 38 |
| visibility.txt | 38 |
| combat.txt | 39 |
| effects.txt | 63 |
| Total | 459 |

All 396 prior checks and 63 new checks passed in the final run. Entry checks ran in Edit Mode. Seven isolated Play Mode runs used the recovery scene and simulated traffic. Temporary copies redirected output and omitted potion screenshot capture and associated frame waits while preserving assertions.

Coverage includes all 15 timed kinds, independent expiry events, replacement and stacks, both legacy and negotiated handling, fallback icons and tooltips, malformed input, system feedback, monster aggression and packet 127. Offer tests invoked Unity buttons programmatically and checked exact frames, replacement, replay, timeout, decline, acceptance, silent rejection simulated by withholding success, village choice, partial HP, pose sequencing, disconnect and stale callbacks across characters.

An initial timeout assertion counted unrelated packet 114 movement traffic. The corrected check inspects packet IDs and verified no expired 132 answer. A destroyed EquipmentSlotUI exception observed during earlier teardown did not recur on the full rerun after guarding the refresh.

To replay the new fixture, temporarily copy Builds/Effects/EffectsChecks.cs into Assets/Scripts, open Assets/_Recovery/0.unity in Edit Mode and let Unity compile. From an Editor script run UnityEditor.SessionState.SetBool("EffectsChecks", true) followed by UnityEditor.EditorApplication.EnterPlaymode(). After automatic exit inspect Builds/Effects/effects.txt and remove the temporary source and its generated meta file.

## Protocol limits

- The event stream provides no full indexed snapshot, generation or synchronized absolute deadline. Network delay can offset receipt-based timers. Reaching zero does not generate a removal. Aggregate packets cannot recover missing indexed stacks or source details.
- Strip has no cleanse versus dispel flag. Strip and resist lack target namespace. End has no removal reason. Interrupt has no unique cast identity. Feedback uses only transmitted information.
- No dedicated offer cancellation or answer acknowledgement distinguishes silent invalidation from rejection. The client waits for authoritative state and leaves village respawn available. No server-side acceptance was tested.
- Live network timing, real multiplayer and visual layout across resolutions remain unverified.
