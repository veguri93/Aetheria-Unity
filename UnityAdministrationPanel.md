# Aetheia compact GM panel

Enter the world and type `//admin` in chat. Drag the title bar to move the panel. The client remembers its position and keeps it on screen. The leftmost tab is Main. Each tab uses three columns and the 334 px window grows with the number of authorized rows. The footer follows the world target, except on Character where it identifies the inspected character.

Click an action to open its form beside the panel. Drag the form independently, scroll long lists and close it with its own **X**. Switching tabs dismisses the form. Close the whole panel with its title-bar **X** or `//admin`. The rest of the world remains interactive. **Refresh** requests the current permissions and personal power states.

The four images are captures from the playable scene in Unity Play Mode with simulated server responses. The fictional characters and UI messages belong to isolated tests.

## Main

![Main](Documentation/Administration/Main.png)

Invincible, Invisible and Unlimited MP show confirmed personal states. Heal Self and Revive Self affect the administrator only. Inspect or kill the current target, teleport by X/Y/Z, go to or summon a player, get coordinates or browse online players. Invisibility limits commands until you reveal yourself.

## Character

![Character](Documentation/Administration/Character.png)

Use **Select Player** for an online name, your character, a world selection or an offline character ID. An inspected character stays selected across ordinary world target changes. Use **Find another character** to switch.

- Online inspection covers statistics, active effects, inventory, equipment, skills, warehouse and quests. Item rows use the existing icons and tooltips without drag or transfer. Record the instance ID before removing an item.
- For corrections wait for logout, load the saved record, then choose the relevant button. Enter a reason and review the exact target and values. Set XP and Set SP take a desired value. Unity shows the signed adjustment and rechecks the balance before submission. The existing server commands apply deltas and enforce limits. Set Class filters eligible direct advancements in the active catalog by name or ID.
- Set level, name or gender, search items by name, ID or category, remove an unequipped instance, or grant and remove permanent skills. Only online characters have storage pages. Inspect again after login to verify the inventory.
- Heal, revive, kick, mute, unmute, timed or permanent ban and unban use the existing commands. Access Level requires level 3 and the advertised permission. The server enforces hierarchy and last-administrator protection.

## NPC

![NPC](Documentation/Administration/NPC.png)

Spawn and NPC List request `npcs all 1` automatically when catalog access is allowed. Search by one name fragment or template ID, or clear the field and press Search to restore the full list. The server returns up to ten templates per page. Select a template to spawn 1–10 temporary instances here or at the specified coordinates. No local NPC entries are maintained.

Inspect the world selection for runtime details. Kill awards no rewards. Delete removes the runtime instance. Respawn requires a retained despawned monster ID. Owned entities are excluded.

## Server

![Server](Documentation/Administration/Server.png)

Announce, Online Players and Admin Logs are permission-filtered. History scopes include own actions, lower levels and all actions. World Settings, Server Status, Maintenance and other reserved commands have no active buttons.

## Protocol and safeguards

- Level 0 is Player, 1 Game Master, 2 Senior Game Master and 3 Administrator. The supported vocabulary covers 47 advertised command names across 45 implemented permissions. Five permissions are reserved. Unity requires the advertised command/permission pair and panel access. No account is privileged locally. Custom permission sets may also need inspection rights for controls that verify a target.
- Packet 155 carries UTF-8 `1|sequence|command` on the existing serialized gameplay writer. Positive session sequences increase monotonically. Commands use the server's ASCII subset, at most 240 characters and 256 bytes in the full payload. The panel limits itself to 30 requests per rolling ten seconds. Chat also counts toward the server's shared limit.
- The existing reader bounds packet 156 at 16,384 payload bytes. Version 1 JSON uses `version, seq, id, action, code, data`. Only correlated `ok` results drive success. Responses are matched by sequence and action with recent server UUID suppression. Sequence-zero permission changes discard pending callbacks, rebuild controls and close the panel on loss of access. Session teardown drops the panel and all authority.
- One request at a time. Closing discards the UI callback without resending a mutation. The write timeout is eight seconds and the response deadline is fourteen seconds. Failures go to System Chat. An uncertain result does not imply rollback. No automatic mutation retry, local relocation or local inventory change occurs. No administration traffic is sent on ordinary entry. Older servers have no capability probe and an explicit open may fail or time out.
- Confirmation blocks underlying controls. Character changes recheck identity, account and access. NPC actions recheck local selection where applicable and compare runtime ID, template, life and spawn state against a second inspection. Monster kill uses the server's current target. Packet 155 cannot bind an expected generation to the final mutation. The server remains responsible for races after the last inspection.

## Verification

Fresh Unity results on 28 December 2026 total **1,716/1,716**. The 1,598 gameplay and UI checks plus 118 administration checks include the previous 1,691 and 25 additional checks for the compact UI. The first in-world fixture waited for the camera before checking the opening frame, allowing unrelated traffic into the buffer. The corrected fixture waits after checking the frame. The affected suites passed on rerun and each check is counted once. Separate class paths passed **111/111** (23 active and 88 preview labels).

Editor and Windows development player scripts compiled with zero errors and respectively five and one existing warnings. Testing used an in-memory connection and the Unity playable scene. No packaged build, live multiplayer test or live administrative operation was performed.

## Redesign files

Under `Assets/Scripts` the redesign changes `UI/AdminPanel.cs`, `UI/AdminCharacter.cs`, `UI/AdminWorld.cs` and `AdminChecks.cs`. The existing session, permissions, chat and gameplay connection are reused. The four current screenshots are in `Documentation/Administration`.