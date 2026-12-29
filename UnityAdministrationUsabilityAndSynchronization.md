# Aetheia Administration Phase 7

The compact panel still opens with `//admin` in the existing gameplay scene. Main, Character, NPC and Server retain their 334-pixel, three-column grid. Change sits in a separate footer. Permissions determine the available rows.

## Daily workflow

- **Selection.** The footer shows the pinned character across tabs. Use Change, Database, Select Self, World player or an online row. Clear selection returns to world targeting. Picking a monster never retargets a character edit. Selecting a character resumes a deferred form without executing it.
- **Directory.** Enter or Search / Refresh submits once. Clear search resets the text. Presence, sort, direction and previous page survive a trip to an inspection. A different query or filter restarts at page one. Counts and pages come from the server.
- **Inspection and edits.** General groups live vitals, position, guild and moderation. Unknown values stay unavailable. Back returns to the prior inspection, re-reading a server page where applicable. Escape first leaves a field, cancels a review or closes a selector, then navigates back or dismisses the window. X dismisses details independently. Correctable errors keep form values. Numeric fields filter keystrokes, and server validation remains final.
- **Items.** Search by metadata name, template ID or category. Selection is highlighted. Removal shows template, object ID, available quantity and equipped state. Confirmation distinguishes full and partial removal and explicit unequipping. Authoritative inventory refresh and fresh equipment reads remain separate from the GM reply.
- **Skills.** Give Skill searches verified metadata. In Skills, Filter this page remains local. Enter or Search permanent skills starts at authoritative page one. Each pass reads at most four pages of ten, deduplicates matching permanent concrete IDs and shows ten matches at a time. Continue search resumes while more pages exist. The 100-page safety limit remains explicitly partial. Automatic and temporary-only rows cannot be removed. Search pages are independent reads. Changes during a scan can shift rows. Restart after concurrent edits. A server-side name/ID ownership filter and snapshot revision would allow consistent searches beyond this bound.
- **Travel and NPCs.** Territory and category choices survive reopening Teleport. Registered travel uses destination IDs. Manual coordinates stay self-only. NPC List opens the spawn form on template selection without executing. Adjust count, position or rotation before confirming. Runtime actions use the inspected generation and operation flags. Kill and respawn re-inspect. A stale generation clears the action without replay.

## Synchronization and safety

Packet 155 remains serialized with a single pending request. Packet 156 matches sequence and action, checks audit IDs and ignores stale form callbacks. Power-only pushes update the three personal indicators independently of pending work. Authority changes invalidate the view. Session disposal clears selection and capabilities. The client checks an idle profile only while the character window is active. Writes use existing server authorization, including hierarchy and level 3 self rules.

Reads such as teleport browsing do not announce a move. Confirmed writes still produce System Chat feedback after the window closes or permissions change. Phase 8B requires explicit review under Server > Admin Logs > My actions. Find the matching final audit row, choose Review outcome and confirm after checking the result. Loading a page alone cannot unlock mutations. If necessary, browse earlier entries to establish the preceding request, then return to the matching page. Check authoritative state before any new submission. See [UnityAdministrationFinalCorrections.md](UnityAdministrationFinalCorrections.md).

## Visual verification

The editor fixture uses the existing scene, an in-memory channel and simulated responses. It sets the Game view rendering size and restores the previous size selection. The reusable Aetheia GM fixture preset may remain in the editor. Native captures below are isolated Play Mode images. They do not represent live characters or permanent server content.

- [Main](Documentation/Administration/Phase7/Main.png)
- [Character](Documentation/Administration/Phase7/Character.png)
- [NPC](Documentation/Administration/Phase7/NPC.png)
- [Server](Documentation/Administration/Phase7/Server.png)
- [Database](Documentation/Administration/Phase7/Database.png)
- [Profile](Documentation/Administration/Phase7/Profile.png)
- [Items](Documentation/Administration/Phase7/Items.png)
- [GrantSkill](Documentation/Administration/Phase7/GrantSkill.png)
- [Destinations](Documentation/Administration/Phase7/Destinations.png)
- [Templates](Documentation/Administration/Phase7/Templates.png)
- [Spawn](Documentation/Administration/Phase7/Spawn.png)
- [Runtime](Documentation/Administration/Phase7/Runtime.png)
- [Inventory](Documentation/Administration/Phase7/Inventory.png)
- [Skills](Documentation/Administration/Phase7/Skills.png)
- [Database1280](Documentation/Administration/Phase7/Database1280.png)
- [Database1600](Documentation/Administration/Phase7/Database1600.png)
- [Database1920](Documentation/Administration/Phase7/Database1920.png)
- [Database2560](Documentation/Administration/Phase7/Database2560.png)

The smaller viewport originally kept each panel in bounds but allowed overlap. On opening or changing resolution, the client now places them side by side where space permits. The checks cover screen bounds and separation at 1280×720, 1600×900, 1920×1080 and 2560×1440. Ordinary gameplay pointer blocking still uses PlayerInputController. CameraController checks the active GM rectangles before zooming. Users can still drag the forms manually. Long lists scroll inside the detail form.

## Changed files

- Assets/Scripts/UI/AdminPanel.cs handles the footer, focus, navigation, fields and screen layout.
- Assets/Scripts/UI/AdminCharacter.cs handles directory state, inspection, confirmation and bounded skill search.
- Assets/Scripts/UI/AdminWorld.cs handles travel state, NPC template selection and feedback.
- Assets/Scripts/Server/AdminSession.cs handles correlation, pushes, uncertain outcomes and result messages.
- Assets/Scripts/CameraController.cs isolates GM window scrolling.
- Assets/Scripts/AdminChecks.cs contains the simulated responses, interaction checks and captures.
- UnityAdministrationPanel.md and UnityCompleteAdministrationIntegration.md link to the current workflow. Documentation/Administration/Phase7 contains the images.

## Final verification · 29 December 2026

All 19 suites executed in this phase. After the full run, the affected fixture group was rerun with the corrected singular item label assertion, profile and Escape changes. The latest passing result per suite gives **1,896/1,896** including **298/298** administration checks and 1,598 other checks. Earlier failed attempts and duplicate runs are excluded.

| Suites | Checks passed |
|---|---:|
| Entry, catalog, movement, monsters | 91 + 78 + 29 + 29 |
| Potions, progression, visibility, combat, effects | 132 + 38 + 38 + 39 + 63 |
| Equipment, training, combat presentation, owned entities, engineering | 136 + 98 + 144 + 153 + 379 |
| Quest inventory, importer, tooltip, mouse | 45 + 17 + 40 + 49 |
| Administration | 298 |

Separate class-path verification passed 111/111 (23 active and 88 preview). The 51 command mappings matched the read-only server registry. Its 50 permission entries have 19, 12 and 19 minimum-level assignments respectively. The client consumes advertised capabilities. Level, access revocation and filtered-action fixtures exercise this behavior without impersonating live accounts.

Editor and Windows development player script compilation completed with zero errors. Five Editor warnings and one player warning remain in unchanged scripts. No standalone executable was built. The isolated fixtures include a fifth-page permanent match, a ten-territory page, seven category counts, a simulated 500-result catalog and a single destination. Tests exercise panel controls, simulated packet delivery, correlation, timeout recovery, stale generation rejection and input guards. Real packet delivery across multiple authenticated clients, real database persistence and physical input on separate monitors remain untested.

No blocking server change was found. There is still one shipped destination. Offline live statistics, temporary ownership and last login remain unavailable where the server supplies no value. No changes to GameServer, LoginServer, server XML or live MySQL. Phase 8 was not started.
