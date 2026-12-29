# Aetheia compact GM panel

Enter the world and type `//admin` in chat. Drag the title bar to reposition the panel. The 334 px panel remembers its position, keeps three columns and adjusts to the authorized rows. Refresh requests the current permissions and personal power states. A second `//admin` or the main X closes the panel.

Open one secondary form at a time. Drag it independently, scroll longer results and use its X to close it. Switching tabs dismisses the form. Back returns to inspection. Escape leaves a focused field, cancels a review or steps back. The wheel scrolls the GM form without zooming the camera. The rest of the world stays interactive. System Chat reports server decisions. After a timeout or uncertain outcome, check history and reload the target before trying again.

## Main

[Main tab](Documentation/Administration/Phase7/Main.png) shows personal Invincible, Invisible and Unlimited MP states. Heal Self and Revive Self always apply to the administrator. Inspect and Kill Target start from the world selection. Online Players can pin a character. Go To and Summon use online players.

**Teleport** opens [registered destinations](Documentation/Administration/Phase7/Destinations.png). Choose a territory and category or leave both unrestricted. Search, select a result and check its details. Use Self or an authorized lower-level online character. Moving another player requires a reason. Coordinates mode is for manual self travel. The separate Coordinates button reads your position.

## Character

Open [Database](Documentation/Administration/Phase7/Database.png) from the [Character tab](Documentation/Administration/Phase7/Character.png). Filter by presence, sort and direction. Search by partial name, !exact name or numeric character ID. Press Enter or Search / Refresh after typing. Change in the footer opens selection from any tab. Clear search resets the query. Clear selection unpins the character. Select a row, yourself or a world player. Starting an operation without a character opens this selector and returns to the requested form. Check the pinned identity before confirming. Selecting a monster does not change the pinned character.

- [Inspect](Documentation/Administration/Phase7/Profile.png) shows the current profile. Inventory, Equipment, Skills, Warehouse, Quests and Effects open separate views. Live details are unavailable offline.
- Use Set Level, Set Class, Change Sex or Rename. Online rename requires signing in again. XP and SP each support Set for totals and Modify for signed changes.
- Use [Give Item](Documentation/Administration/Phase7/Items.png) to search by name, template ID or category. To remove, select the specific object in [Inventory](Documentation/Administration/Phase7/Inventory.png) or Equipment. Equipped removal explicitly includes unequipping.
- [Give Skill](Documentation/Administration/Phase7/GrantSkill.png) searches the metadata catalog by name or concrete ID. To remove, select a permanent row in [Skills](Documentation/Administration/Phase7/Skills.png). Filter this page checks only the displayed page. Search permanent skills reads up to four pages per pass. Use Continue search until the last page or the 100-page limit. The server decides eligibility and dependencies.
- Go To, Summon, Kill, Heal and Revive require online targets. Moderation groups kick, mute, unmute, timed or permanent ban and unban. Access Level changes account authority. Check both character and account before confirming.

## NPC

Use [Spawn or NPC List](Documentation/Administration/Phase7/NPC.png) to load [templates](Documentation/Administration/Phase7/Templates.png). Choose filters, sort and search. [Spawn](Documentation/Administration/Phase7/Spawn.png) creates temporary instances at your position or specified coordinates with optional facing. Inspect, Kill, Respawn and Delete open [runtime inspection](Documentation/Administration/Phase7/Runtime.png). Use a runtime ID for a retained despawned monster. A stale life requires another inspection and a new decision.

## Server

[Server](Documentation/Administration/Phase7/Server.png) includes Announce, Online Players and Admin Logs with personal history and authorized audit views. Account controls are under Character. Reserved world configuration, status and maintenance functions remain absent.

All captures use isolated Play Mode data. See [Phase 7 usability and verification](UnityAdministrationUsabilityAndSynchronization.md).
