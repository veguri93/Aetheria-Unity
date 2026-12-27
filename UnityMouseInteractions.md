# Unity mouse interactions

## Cursor assets

The existing playable and enabled build scene is `Assets/_Recovery/0.unity`. Its PlayerInputController and shared ItemTooltipUI handle the new presentation without scene edits or Inspector assignments. Unity includes the four PNGs under `Assets/Resources/Aetheia/Cursors/`. Each matches the original file byte for byte. All use the Unity Cursor import type, readable 32×32 RGBA, transparency, point filtering, no mipmaps and no texture compression.

| File | Hotspot (x, y) | Where it appears |
| --- | --- | --- |
| cursor_default.png | 1, 1 | Arrow tip. Terrain, ordinary UI and selection-only targets |
| cursor_attack.png | 1, 1 | Sword tip. Living monster eligible for a basic attack |
| cursor_pickup.png | 1, 1 | Index fingertip. Active, permitted ground drop |
| cursor_talk.png | 1, 1 | Bubble tip. Dialogue NPCs including merchants, trainers and teleporters |

Coordinates follow the supplied Hotspots.csv, measured from the top left starting at zero. CursorMode.Auto uses Unity's platform cursor support. The texture is reassigned only on a state transition. Mouse movement and clicks use the same nearest-target resolver, skip the local player and retain terrain as a fallback. Blocking graphics, item drags and open dialogs take priority. The existing basic-attack route accepts monsters. Remote players and owned actors remain selectable, without suggesting a basic attack or guessing hostility. Camera controls are unchanged.

## Ground items and pickup

The compact panel reuses ItemTooltipUI styling, the existing item visual database and verified name/icon lookup. It shows only the icon and full name with ×quantity above one. It measures wrapped text in canvas coordinates, flips away from screen edges, ignores raycasts and reuses the same panel. Drop removal, UI priority, input disable and session teardown clear hover. The existing orb and ground visuals remain unchanged.

Packet 28 carries `objectId|itemId|quantity|x|y|z`. The tooltip never reads bag quantities. The formatter omits unknown counts. Incomplete spawn packets remain invalid. Packet 30 still requests the object by ID and packet 29 removes it. Disconnect also clears the session's drop registry.

Packet 25 system message 9 reaches the committed recipient. Its single argument is the template name or a decimal count followed by a space and the name. Unity renders this once as “You picked up Iron Ore ×20.” or “You picked up Steelpoint.” Message 10 stays a rejection and 47 stays a party notice. Clicks, bag snapshots and despawn never generate success. There is no pickup transaction identifier or separate numeric field. A future name beginning with a number and space could be ambiguous. Distinct confirmations are preserved even for identical stacks.

## Changed files

- `Assets/Resources/Aetheia/Cursors/` — the four files above and Unity import and folder metadata.
- `Assets/Scripts/Character/PlayerInputController.cs` and `PlayerInteraction.cs` — shared picking, cursor state and pending drop identity.
- `Assets/Scripts/GroundItemManager.cs` and `Assets/Scripts/Server/GameServerConnection.cs` — drop lookup, despawn and session cleanup.
- `Assets/Scripts/Inventory/ItemTooltipUI.cs` — shared frame style and compact ground panel.
- `Assets/Scripts/Server/Packets/SystemMessagePacketHandler.cs` and `Assets/Scripts/Server/ChatManager.cs` — confirmed pickup formatting and plain text.
- `Assets/Scripts/MouseChecks.cs`, its Unity metadata and `Assets/Scripts/QuestInventoryChecks.cs` — isolated scene fixtures.

## Verification

On 27 December 2026 a fresh isolated Unity run passed **1,598/1,598** checks, comprising all 1,549 prior cases and 49 mouse checks. Class paths separately passed 111/111 (23 active, 88 preview). The new checks exercise resource loads, transparent cursor settings and hotspots, overlapping physics hits, NPC and monster states, UI priority, dropped stack labels and icons, long wrapping, four screen edges, protected transfers, pickup and party chat, despawn and reconnect with reused IDs. The project had unsaved scene state, so the runner used the open Recovery scene without reopening or saving it. The standard runner was restored afterward.

Editor and Windows development player script compilations passed with zero errors and existing warnings. Evidence is in Builds/Mouse including checks.txt, assets.txt, paths.txt, E.log and PDev.log. No packaged Windows runtime or live multiplayer test was performed. Actual hardware cursor appearance on individual Windows DPI settings remains unverified. No requested cursor artwork was missing. No server, database, source art, scene or ground model changes were made.
