# Changelog
All notable changes to TazUO will be recorded here.

---

## 1/1/27
* ***Fix:*** HTML color tags with extra spaces or different casing, such as `< BASEFONT COLOR =#DCD490>`, now display in the intended color in text boxes and tooltips - [P.R 1357](https://github.com/PlayTazUO/TazUO/pull/1357) ([bittiez](https://github.com/bittiez))

## 12/31/26
* ***Fix:*** Items dropped into containers that the server stacks onto an existing pile no longer leave a pending move that can later restore a ghost item on the ground or in a container - [P.R 1356](https://github.com/PlayTazUO/TazUO/pull/1356) ([bittiez](https://github.com/bittiez))

## 12/30/26
* ***Feature:*** Spells can now show a target cursor as soon as the cast begins with the new `Async spell targeting` option, letting you pick a target before the server requests one - [P.R 1355](https://github.com/PlayTazUO/TazUO/pull/1355) ([bittiez](https://github.com/bittiez))

## 12/27/26
* ***Feature:*** Obsolete top-level Legion gump API methods have been removed, and scripts still using them are offered an automatic conversion to `API.Gumps.*` when played - [P.R 1352](https://github.com/PlayTazUO/TazUO/pull/1352) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Saved health bars now show their heal/cure buttons again once the mobile loads, instead of staying without them after logging in
* ***Fix:*** Fresh global tooltip override settings now start with the default resist and weapon damage rules, with resist rules applying to body-layer items
* ***Feature:*** Containers can now be kept open when you move out of range with a new `Keep containers open when out of range` option in Options > Containers > General - [P.R 1350](https://github.com/PlayTazUO/TazUO/pull/1350) ([bittiez](https://github.com/bittiez))
* ***Feature:*** Container close distance is now configurable per server with the new `Container close distance` slider in Options > Containers > General - [P.R 1354](https://github.com/PlayTazUO/TazUO/pull/1354) ([bittiez](https://github.com/bittiez))

## 12/26/26
* ***Fix:*** Items moved by scripts no longer disappear from their new container until it is reopened when the server confirms the move before the next frame update - [P.R 1349](https://github.com/PlayTazUO/TazUO/pull/1349) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Rejected item moves no longer restore ghost items into old containers after a stack merge or a move that was already confirmed - [P.R 1348](https://github.com/PlayTazUO/TazUO/pull/1348) ([bittiez](https://github.com/bittiez))
* ***Misc:*** Improved performance of `0x20` player updates by skipping redundant tile, event, ability, weather, and gump work when the player state is unchanged
* ***Fix:*** Ranged gumps (containers, trading, paperdolls, maps, spellbooks) now close again when their entity is gone or out of range
* ***Misc:*** Improved performance of repeated `0x6D` play-music packets by skipping settings, filter, and music lookups when the requested track is already active - [P.R 1342](https://github.com/PlayTazUO/TazUO/pull/1342) ([bittiez](https://github.com/bittiez))

## 12/25/26
* ***Feature:*** Profile-backed options now have an `...` menu to apply the current value to your other characters on the same account or server, all profiles, or the default profile for new characters; each target's other settings are preserved, and profiles open in another client are skipped as in use - [P.R 1340](https://github.com/PlayTazUO/TazUO/pull/1340) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Moving your own character off a sailing ship with smooth boat movement on (such as recalling, gating, or being moved by staff) no longer leaves you shown on deck or pulls you back to your old deck spot - [P.R 1339](https://github.com/PlayTazUO/TazUO/pull/1339) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Item drag-and-drop no longer leaves items stuck on the server cursor when a late accept/reject packet arrives after the next item is picked up, when queued item moves are enabled, or when an item is picked up through the scripting API

## 12/24/26
* ***Feature:*** Long EnhancedMap chat messages now wrap in the input box instead of scrolling horizontally, and the input grows up to five lines before scrolling vertically - [P.R 1336](https://github.com/PlayTazUO/TazUO/pull/1336) ([bittiez](https://github.com/bittiez))
* ***Misc:*** Removed the legacy SQL settings database and its remaining one-time migrations now that all settings are stored in JSON - any existing `settings.db` file is left untouched and no longer used - [P.R 1335](https://github.com/PlayTazUO/TazUO/pull/1335) ([bittiez](https://github.com/bittiez))
* ***Feature:*** The login screen's Edit settings window now has a Global scale slider you can adjust without logging in, and launching with `-resetglobalscale` resets the scale to 100% if the login screen becomes unusable - [P.R 1334](https://github.com/PlayTazUO/TazUO/pull/1334) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Gumps placed partly past the left or top edge of the window no longer crash the client on newer FNA builds - [P.R 1333](https://github.com/PlayTazUO/TazUO/pull/1333) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Lights no longer drift away from their source towards the edges of the game window when the screen shake effect is enabled, and they now move with the world while it shakes - [P.R 1332](https://github.com/PlayTazUO/TazUO/pull/1332) ([DavideRei](https://github.com/DavideRei))
* ***Fix:*** Walking on a moving boat now carries you and your pending steps along smoothly instead of making your character jump back and forth or cutting off steps; other players, pets, and monsters on board stay in their deck positions with smooth boat movement on and off - [P.R 1330](https://github.com/PlayTazUO/TazUO/pull/1330) ([bittiez](https://github.com/bittiez))
* ***Misc:*** Item property lists are now parsed in the background when they arrive and cached on the item, so tooltip overrides and grid highlight matching reuse them instead of rebuilding them on the main thread - [P.R 1331](https://github.com/PlayTazUO/TazUO/pull/1331) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Mount state is now derived from the item equipped on the mount layer instead of a separately stored reference, so deleting, replacing, or moving a mount can no longer leave a stale mount drawn or reported as equipped; dying mobiles no longer treat a corpse's mount as their own
* ***Feature:*** EnhancedMap remote panic alerts now flash the world map red for one second when a player enters panic mode and draw a red line from you to that player while on the same map; a new `Toggle Self Panic` macro action broadcasts your own panic state to other players
* ***Fix:*** Pathfinding now follows your always run setting

## 12/23/26
* ***Fix:*** House customization placement and support validation now handle teleporters under walls, lowered and short roofs, story-specific stair collisions, and floors on the entrance step row; committing a design with unsupported pieces names the first flagged piece while still asking the server to confirm - [P.R 1957](https://github.com/ClassicUO/ClassicUO/pull/1957) ([tr1age](https://github.com/tr1age))
* ***Fix:*** House customization perimeter guides now only show on the active story along edges the selected wall can use, while remaining clickable - [P.R 1957](https://github.com/ClassicUO/ClassicUO/pull/1957) ([tr1age](https://github.com/tr1age))
* ***Feature:*** Servers advertising the New Legacy seasonal graphics flag now show alternate seasonal tree art for spring, autumn, and winter, including snowy cedars and evergreen addons; pathfinding still collides with the original tree art so impassable trees never appear walkable - [P.R 1324](https://github.com/PlayTazUO/TazUO/pull/1324) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Logging in no longer crashes with `DirectoryNotFoundException` when a profile folder name ends with a space or dot, such as a custom profiles path ending in a space or a character name ending in a dot - the returned path is now normalized the same way Windows names the folder - [P.R 1323](https://github.com/PlayTazUO/TazUO/pull/1323) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Editing writable books no longer loses pages or lines when closing, pasting, undoing across pages, or receiving server updates, and text from one book no longer leaks into the next - [P.R 1325](https://github.com/PlayTazUO/TazUO/pull/1325) ([bittiez](https://github.com/bittiez))
* ***Feature:*** Gump responses are no longer truncated after 239 characters, and servers can opt into text fields up to 4,096 characters with `longtext` or `longtextlines` on `textentrylimited` controls - [P.R 1325](https://github.com/PlayTazUO/TazUO/pull/1325) ([bittiez](https://github.com/bittiez))

## 12/22/26
* ***Feature:*** Grid containers can now be sorted by weight, heaviest first, from the sort button's menu - [P.R 1316](https://github.com/PlayTazUO/TazUO/pull/1316) ([DavideRei](https://github.com/DavideRei))
* ***Feature:*** House customization now remembers per server whether you last used the classic gump or the modern window and reopens that one next time - [P.R 1319](https://github.com/PlayTazUO/TazUO/pull/1319) ([bittiez](https://github.com/bittiez))
* ***Feature:*** Bulletin boards now have an alternative Myra window with a scrollable message list, read/reply/compose windows, and a button to switch between the classic gump and the modern window - the choice is remembered per server - [P.R 1319](https://github.com/PlayTazUO/TazUO/pull/1319) ([bittiez](https://github.com/bittiez))
* ***Feature:*** The modern paperdoll's top-right menu now uses the standard context menu, so it follows your context menu scale setting and stays on screen - [P.R 1317](https://github.com/PlayTazUO/TazUO/pull/1317) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Auto resync on long pings no longer keeps attempting resyncs and printing "Possible connection hang, resync attempted" while the connection lost popup is showing - it now only runs while the socket is still connected - [P.R 1317](https://github.com/PlayTazUO/TazUO/pull/1317) ([bittiez](https://github.com/bittiez))
* ***Fix:*** UltimaLive hash queries no longer crash with a `NullReferenceException` when the map being hashed is missing its map, staidx, or statics files - [P.R 1317](https://github.com/PlayTazUO/TazUO/pull/1317) ([bittiez](https://github.com/bittiez))
* ***Fix:*** SQLite "disk I/O error" failures now quarantine and recreate the unusable database instead of crashing the client, matching the existing recovery for corrupt or unopenable databases - [P.R 1317](https://github.com/PlayTazUO/TazUO/pull/1317) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Truncated or corrupt `skills.mul`/`Skills.idx` entries no longer crash startup with `EndOfStreamException` - invalid index entries are skipped and oversized entries are clamped to the available file data - [P.R 1317](https://github.com/PlayTazUO/TazUO/pull/1317) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Character creation city selection no longer crashes with `IndexOutOfRangeException` when fewer than six maps are loaded, such as with custom `maps_layouts` - [P.R 1317](https://github.com/PlayTazUO/TazUO/pull/1317) ([bittiez](https://github.com/bittiez))
* ***Fix:*** On servers with encryption, the Last Target macro on a land or static tile now works every time instead of only the first - [P.R 1315](https://github.com/PlayTazUO/TazUO/pull/1315) ([DavideRei](https://github.com/DavideRei))
* ***Fix:*** Gump archives with more than 65,536 entries (custom shards, up to 0x12000 as UOFiddler) are now loaded and shown - equipment whose paperdoll gump falls past 0xFFFF is drawn on the paperdoll, and Equipconv.def rules pointing to such gumps are no longer dropped. The standard client files are unaffected - [P.R 1219](https://github.com/PlayTazUO/TazUO/pull/1219) ([DavideRei](https://github.com/DavideRei))

## 12/21/26
* ***Feature:*** The options window now shows small orange `[G]`, `[S]`, and `[A]` badges beside global, server, and account settings so you can tell at a glance where each setting is saved - [P.R 1313](https://github.com/PlayTazUO/TazUO/pull/1313) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Hues from 3000 up that exist in the loaded `hues.mul` now display as themselves on items, mobiles and overhead messages instead of falling back to hue 1 (black) - [P.R 1312](https://github.com/PlayTazUO/TazUO/pull/1312) ([bittiez](https://github.com/bittiez))
* ***Feature:*** The Legion API now has `API.GetClientGumps(typeFilter)` to list open client-side gumps as wrapped gump objects, with an optional case-insensitive partial match on the gump type name
* ***Feature:*** Wrapped gumps now have `GetGumpType()` to get the underlying gump's type name

## 12/20/26
* ***Feature:*** Global, server, and account settings now reload in other running clients when one client saves them - [P.R 1307](https://github.com/PlayTazUO/TazUO/pull/1307) ([bittiez](https://github.com/bittiez))
* ***Feature:*** `Gargoyles Only` is now in the grid highlight preconfigured properties list
* ***Feature:*** The world map context menu has a new `Only show players on the same map as you` toggle (off by default) that hides party, guild and EnhancedMap players on other facets instead of showing them as edge-pinned gray dots
* ***Feature:*** The world map's Names/Healthbars submenu has a new `Hide names outside the map view` toggle (off by default) that hides names for players and members pinned at the map edge

## 12/19/26
* ***Fix:*** Map pins dragged while plotting a course are now sent to the server, so they keep their new position when the map is reopened - [P.R 1283](https://github.com/PlayTazUO/TazUO/pull/1283) ([DavideRei](https://github.com/DavideRei))

## 12/18/26
* ***Fix:*** Art previews in the Myra house customization window now show at full size instead of being scaled down to fit their cells - [P.R 1305](https://github.com/PlayTazUO/TazUO/pull/1305) ([bittiez](https://github.com/bittiez))

## 12/17/26
* ***Feature:*** Updated Myra/Fork to 1.6.8 and FontStashSharp to 1.6.1 - [P.R 1294](https://github.com/PlayTazUO/TazUO/pull/1294) ([yuval-po](https://github.com/yuval-po))
* ***Feature:*** House customization now has an alternative Myra window that shows every category item in scrollable lists instead of pages, with dropdown story and floor visibility controls - both the classic gump and the new window have a button to switch between them - [P.R 1304](https://github.com/PlayTazUO/TazUO/pull/1304) ([bittiez](https://github.com/bittiez))
* ***Fix:*** First-time floor tile placements on a custom house's front steps row now persist after sync instead of disappearing - [P.R 1303](https://github.com/PlayTazUO/TazUO/pull/1303) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Skill groups in the standard skills window can be deleted with the Delete key again, and clearing a group's name and pressing Enter deletes the group - [P.R 1302](https://github.com/PlayTazUO/TazUO/pull/1302) ([bittiez](https://github.com/bittiez))
* ***Fix:*** Deleting a custom house component on the front steps row (south edge) now sticks instead of reappearing after the next sync - [P.R 1300](https://github.com/PlayTazUO/TazUO/pull/1300) ([bittiez](https://github.com/bittiez))
* ***Fix:*** With `Use large container gumps` on, original-style containers no longer open and close without sounds - the large gump now uses the original gump's open and close sounds - [P.R 1299](https://github.com/PlayTazUO/TazUO/pull/1299) ([bittiez](https://github.com/bittiez))

## 12/15/26
* ***Fix:*** Incorrect validation for SOS Gump ID input - [P.R 1291](https://github.com/PlayTazUO/TazUO/pull/1291) ([yuval-po](https://github.com/yuval-po)) 

## 12/12/26
* ***Fix:*** Corpses respond to hover and clicks over their whole graphic, instead of only the part above their own tile - [P.R 1284](https://github.com/PlayTazUO/TazUO/pull/1284) ([DavideRei](https://github.com/DavideRei))
* ***Feature:*** The EnhancedMap settings window now shows whether it is connected, and a connected session is marked with a green `[E.M]` next to the world map's coordinates - [P.R 1287](https://github.com/PlayTazUO/TazUO/pull/1287) ([bittiez](https://github.com/bittiez))
* ***Fix:*** A book page the client can't place no longer garbles the pages after it, and saving a page with characters that take 3 bytes in UTF-8 no longer fails - [P.R 1282](https://github.com/PlayTazUO/TazUO/pull/1282) ([DavideRei](https://github.com/DavideRei))
* ***Feature:*** Optional Item drag padding (accessiblity feature) - - [P.R 1285](https://github.com/PlayTazUO/TazUO/pull/1285) ([yuval-po](https://github.com/yuval-po)) 
* ***Fix:*** Index Out Of Range crash when a graphic is missing TileData
* ***Fix:*** Players and NPCs that die with equipment on no longer play their death animation naked, with the clothes popping back only once the corpse appears - [P.R 1274](https://github.com/PlayTazUO/TazUO/pull/1274) ([DavideRei](https://github.com/DavideRei))
* ***Fix:*** Text written in one book no longer ends up in the empty pages of another book edited later in the same session, where it was saved on the server - [P.R 1281](https://github.com/PlayTazUO/TazUO/pull/1281) ([DavideRei](https://github.com/DavideRei))

## 12/11/26
* ***Fix:*** Clicking the lower part of a server gump background that is only as tall as its frame corners now hits the background instead of falling through to whatever is drawn over it - [P.R 1280](https://github.com/PlayTazUO/TazUO/pull/1280) ([Jascen](https://github.com/Jascen))
* ***Fix:*** Corpses now show equipment in the version `Equipconv.def` assigns to the wearer's body (for example female-cut armor on a female corpse) instead of the unconverted piece - [P.R 1275](https://github.com/PlayTazUO/TazUO/pull/1275) ([DavideRei](https://github.com/DavideRei))
* ***Feature:*** Two new macro actions: `Pretarget` arms the target that the next target cursor from the server answers automatically - choose `Last Target` or `Selected Target` - and `Clear Pretarget` cancels a pending one - [P.R 1279](https://github.com/PlayTazUO/TazUO/pull/1279) ([bittiez](https://github.com/bittiez))
* ***Fix:*** With multiple clients connected to the web map, each browser tab now shows the client that opened it - its own character, facet, markers and mobiles - instead of the hosting client's, and one client changing facet no longer changes every other tab - [P.R 1278](https://github.com/PlayTazUO/TazUO/pull/1278) ([bittiez](https://github.com/bittiez))
* ***Feature:*** EnhancedMap chat now has its own window, opened from the world map's right-click menu, showing a rolling log of room messages with an input for sending your own - [P.R 1277](https://github.com/PlayTazUO/TazUO/pull/1277) ([bittiez](https://github.com/bittiez))

## 12/10/26
* ***Feature:*** The Gump Position Manager now has an `Auto Close` column - tick it to close a gump automatically whenever the server sends it, and untick it in the saved list to let the gump open again - [P.R 1273](https://github.com/PlayTazUO/TazUO/pull/1273)
* ***Feature:*** The web map now supports multi-clienting: a client that cannot bind the web map port joins the client already hosting it and adds its own character to the map instead of failing on the busy port - if the hosting client disconnects a joined client takes over hosting, and a joined client's browser shows a notice and hides the host's journal - [P.R 1272](https://github.com/PlayTazUO/TazUO/pull/1272) ([bittiez](https://github.com/bittiez))
* ***Feature:*** Server gumps now support `{hitbox x y width height action param buttonID}` and `{onclick buttonID type param}` commands - `hitbox` draws nothing but acts as a button over its rectangle, while `onclick` makes the previously sent control behave as a button, so servers can make any gump art clickable - [P.R 1271](https://github.com/PlayTazUO/TazUO/pull/1271)
* ***Feature:*** Original containers now honour the `Highlight low contrast items` option, drawing the chosen border, spotlight or full highlight behind items that blend into the container art just like grid containers - the option has moved to the general container options since it applies to both styles - [P.R 1269](https://github.com/PlayTazUO/TazUO/pull/1269)
* ***Feature:*** Screenshots are now two rebindable hotkeys in the hotkey manager, under a new Screenshots category - `Take a screenshot` (default `PrintScreen`) captures the full screen and `Screenshot hovered tooltip or window` (default `Ctrl+PrintScreen`) captures the current tooltip or the control under the cursor - [P.R 1270](https://github.com/PlayTazUO/TazUO/pull/1270) ([bittiez](https://github.com/bittiez))
* ***Feature:*** Action hotkeys can now be bound to the mouse wheel (with optional Ctrl/Shift/Alt), not just keys, mouse buttons and controller buttons - this covers action bar and counter cells, script toggle hotkeys and the screenshot hotkeys above - [P.R 1270](https://github.com/PlayTazUO/TazUO/pull/1270) ([bittiez](https://github.com/bittiez))

## 12/09/26
* ***Fix:*** Several bugs in Script Constants Editor Window and missing C# support - [P.R 1265](https://github.com/PlayTazUO/TazUO/pull/1265) ([yuval-po](https://github.com/yuval-po))


## 12/08/26
* ***Fix:*** Spell name display no longer replaces the wrong part of the message when a spell's localized name is the same length as the `{spell}` placeholder, so Bombard shows `Corp Por Ylem [Bombard]` instead of `Bombardr Ylem [{spell}]`
* ***Feature:*** The marker manager now shows a `Convert to correct .map format` button on every UOAM `.map` tab - it raises each marker's facet by one to repair files that were hand-edited while TazUO read that field as a direct map index. The button's tooltip explains the format and warns that a file already in the correct format will be pushed one map too far - [P.R 1268](https://github.com/PlayTazUO/TazUO/pull/1268) ([TazmanianTad](https://github.com/TazmanianTad))
* ***Feature:*** The new status gump styles now have a stat lock button beside the buff button - it opens a quick options window showing whether Strength, Dexterity and Intelligence are free to rise, free to fall or locked, with a dropdown per stat that applies a new choice to the server immediately
* ***Feature:*** The buff gump button on every status bar now has an `Open Buff Gump` tooltip

## 12/06/26
* ***Fix:*** A stopping Legion script no longer blocks for the full `NameAndProps` timeout when waiting on item or mobile properties - `item.NameAndProps(wait=True)` now aborts with the script like `API.ItemNameAndProps` did, since both share one implementation
* ***Fix:*** Stopping a Legion script now reliably tears it down - a thread that exits on its own during the detach grace period no longer leaves the script stuck as a running entry that cannot be restarted, and a failure during teardown (engine shutdown, gump cleanup, stop tokens) can no longer leave the script half-detached

## 12/05/26
* ***Fix:*** Grid highlight rules with `Allow extra properties` turned off now require every recognized property to meet its configured minimum value too - previously a property below its minimum could still let an item match when its rule was optional
* ***Fix:*** Receiving the death screen packet no longer crashes with a `NullReferenceException` when the player is not set or no profile is loaded
* ***Fix:*** Loading a custom or repacked `.uop` file that contains duplicate index entries no longer crashes with `Argument_AddingDuplicateWithKey` (seen with `artLegacyMUL.uop`) - a repeated hash now uses the later entry instead of throwing

## 12/04/26
* ***Feature:*** Auto loot and Scavenger's `Add Manual Entry` now opens in its own dialog instead of expanding a row inside the assistant window, keeping that window uncluttered
* ***Fix:*** Labeled inputs in quick options windows are now aligned to a common label width, so rows with wider input boxes no longer start further right than the others
* ***Feature:*** Auto loot and Scavenger now ask for confirmation before adding an entry that filters nothing (any graphic, any hue, no regex), since such an entry matches every item the agent sees - cancelling leaves the add form filled in so the filters can be narrowed
* ***Feature:*** Auto loot and Scavenger's `Import from Character` control is now a searchable dropdown in the action row, listing each character with their entry count - picking one imports that character's list immediately
* ***Legion:*** Item and mobile wrappers now compare by serial, so `item1 == item2` is true when they refer to the same in-world object even if the two were obtained from separate API calls, and they can be used as set/dict keys - `is` still checks whether they are the same Python object
* ***Fix:*** Party chat now shows the sender's name when the member is out of range or on another facet, including after they relog - the name is remembered from when they were last seen and refreshed from the party status packets the server sends for members that are not loaded

## 12/03/26
* ***Feature:*** Scavenger lists are now per character instead of shared across every character on a server, and the Scavenger tab has an `Import from Character` option to bring another character's entries into the selected list. Existing server-wide lists are copied to every character on the server the first time the client loads them, so nothing is lost
* ***Feature:*** Grid highlight configs can now match item names and properties with regular expressions - prefix an item name, property, disqualifying property or rarity filter with `$` (for example `$ring of`) to match it as a case-insensitive regex, while entries without the prefix still match literally
* ***Fix:*** Grid highlight rules with `Allow extra properties` turned off no longer match items carrying skill bonuses that are not in the rule - skill lines (including skills a server adds or renames) are now counted as item properties, can be configured as properties themselves, and appear in the property suggestion list

## 11/28/26
* ***Legion:*** Script shutdown is now graceful: `API.StopRequested` becomes true while an `OnStop` callback runs, and the main-thread cancellation token is only cancelled when the script is torn down - so `API.SysMsg` and other main-thread calls still work inside `OnStop`, `with` and `try-finally` cleanup
* ***Legion:*** `API.Pause` and blocking API waits now abort when the `OnStop` grace period ends instead of as soon as a stop is requested, letting cleanup code use the API during the grace window (up to 5 seconds)
* ***Legion:*** Exceptions raised by script callbacks now propagate to the script runner instead of being swallowed, so cleanup still runs and C# callback errors report the original exception rather than a reflection wrapper
* ***Fix:*** `API.WaitForTarget` and `API.WaitForGump` now return `false` when a script stop aborts the wait, while still returning `true` when the target or gump is present

## 11/26/26
* ***Legion:*** Added `API.GetWindowTitle()` and `API.SetWindowTitle(title)` to read and set the game window's title bar text - the getter omits the TazUO name/version suffix, an empty or null title restores the default, and the suffix is still appended automatically
* ***Legion:*** Gump controls now expose `Bounds`, a settable `ApiRect` carrying `X`, `Y`, `Width` and `Height` - reading it takes one main-thread call and assigning it applies all four in a single non-blocking task, instead of four separate property accesses
* ***Fix:*** A custom house component can now be erased, replaced or eyedropped on the tile it was just placed on - a press on the last placed tile was being swallowed, so it could only be removed or replaced after placing something else elsewhere
* ***Fix:*** Auto-open corpses no longer wastes an object-delay cycle on a corpse that is out of range or already gone by the time it is dequeued - the queue now runs the next queued corpse the same tick instead
* ***Fix:*** Uncommon crash upon receiving a chat message during shutdown - [P.R 1246](https://github.com/PlayTazUO/TazUO/pull/1246) ([yuval-po](https://github.com/yuval-po))

## 11/23/26
* ***Legion:*** Gump controls now expose `X`, `Y`, `Width`, `Height`, `Alpha`, `Tooltip`, `EntityTooltip` and `AcceptMouseInput` as directly settable properties (e.g. `label.X = 55`), avoiding the returned wrapper per assignment when building or laying out controls
* ***Fix:*** UltimaLive blocks at the end of the map or statics file are no longer resent by the server at each query, removing the last static of a block now removes it from the screen, and a live map update received before a facet's first block query no longer throws a `NullReferenceException` - [P.R 1238](https://github.com/PlayTazUO/TazUO/pull/1238) ([DavideRei](https://github.com/DavideRei))
* ***Fix:*** Blocking Legion API calls that wait on the client (target, gump and pathfinding waits) no longer take up to a full frame to return at high frame rates - the main thread queue is now serviced at the start of each update, again right after network packets are processed, and during the idle time that used to be a plain sleep
* ***Fix:*** The Script Manager's menu bar (Menu, Add, search) now stays pinned at the top of the window - only the script and group list scrolls, instead of the whole window contents including the menu bar
* ***Fix:*** Modern windows only show the reset-to-auto-size button in the title bar once they have been manually resized (or restored with a previously saved size), and it disappears again when clicked so the window is back to auto sizing

## 11/19/26
* ***Feature:*** New `Hovered nameplates follow their mobile` option in the nameplate settings, off by default - when on, a hovered nameplate keeps following its mobile while you or it walks, instead of staying under the mouse - [P.R 1220](https://github.com/PlayTazUO/TazUO/pull/1220) ([DavideRei](https://github.com/DavideRei))
* ***Legion:*** Modern gumps now expose `GetMinWidth`/`SetMinWidth` and `GetMinHeight`/`SetMinHeight`, so the minimum resize size can be read and changed after creation instead of only at creation time
* ***Legion:*** Gump text boxes now expose `MeasuredSize`, returning the renderer-measured text width (`MeasuredSize.X`) and height (`MeasuredSize.Y`) in pixels
* ***Legion:*** Added `API.Gumps.CreateGumpExternalImage` to display an image downloaded from a URL, with `ApiUiExternalUrlImage.LoadImageFromUrl` to change the image after creation
* ***Feature:*** External images (`CreateGumpExternalImage`, poll images) now accept inline `data:` URIs as well as URLs, so an image can be supplied without a web host - both base64 and percent-encoded payloads are supported
* ***Fix:*** Gump external images no longer create their GPU texture from a background thread - downloading and decoding bytes still happen off the game loop, but texture creation is queued to the main thread instead of racing with rendering

## 11/18/26
* ***Fix:*** Scrollbars on the shop and skills gumps no longer sit too far to the right - the bar position was being recomputed every frame from the padded scroll area width, and the offset is now scaled with the gump so scaled gumps stay aligned too

## 11/16/26
* ***Fix:*** Autoloot no longer re-scans every item in a corpse for each item event and no longer re-scans every in-range corpse on every step - opening many corpses no longer causes noticeable stalls
* ***Fix:*** Item moves rejected by the server now report completion for the canceled queued actions, so autoloot no longer leaves items marked as in-flight or gets stuck on its pending count
* ***Feature:*** The sound filter's recently played list now keeps the last 30 sounds instead of 5, shown in a scrollable area with the most recent at the top
* ***Legion:*** Added `API.Gumps.AddGumpOnMoved` to run a callback after a gump is dragged to a new position - the callback is debounced so it fires once the gump settles

## 11/15/26
* ***Fix:*** Changing the size of a Legion API scroll area now resizes and repositions its scrollbar for both the classic and modern scroll areas - previously the bar kept its old position and height after `SetWidth`/`SetHeight`
* ***Fix:*** Autolooter does not recognize the 'Any' (-1) graphic filter sentinel - [P.R 1224](https://github.com/PlayTazUO/TazUO/pull/1224) ([yuval-po](https://github.com/yuval-po)) 
* ***Fix:*** An invalid regex in an auto loot or scavenger entry no longer crashes the client - a pattern that cannot compile is logged and treated as never matching, and entering one in the regex editor now shows an in-game warning and clears the field
* ***Fix:*** Paperdoll equipment no longer crashes the client when an equipped item's graphic is outside the static tile table (e.g. custom art or a PNG art override) - the tiledata lookup now falls back to an empty entry instead of throwing `IndexOutOfRangeException`
* ***Fix:*** Login no longer crashes with `DirectoryNotFoundException` when the `LegionScripts` folder is missing, locked or on an unreachable drive - failed folder scans and unreadable script files are logged as warnings and skipped, so the remaining scripts still load

## 11/14/26
* ***Fix:*** Multiple bug fixes pertaining to marker file loading - [P.R 1222](https://github.com/PlayTazUO/TazUO/pull/1222) ([yuval-po](https://github.com/yuval-po)) 
* ***Fix:*** Overhead texts (speech, the name label shown when a mobile comes into view) no longer slide behind the nameplate when zoomed in with `Scale overheads with zoom` off, and they and the HP percentage now leave a small gap above the nameplate instead of touching its edge - [P.R 1221](https://github.com/PlayTazUO/TazUO/pull/1221) ([DavideRei](https://github.com/DavideRei))

## 11/13/26
* ***Fix:*** The weather start message shows again when the same weather returns after the previous one ended on its own timer or with a zero-intensity packet - those endings now count as a stop. With the classic weather, the same weather arriving after its timer ran out is no longer dropped as still active

## 11/09/26
* ***Fix:*** Item moves rejected by the server now remove the item from the move queue and return it to where it came from - queued loot/organizer/script moves no longer keep retrying a rejected item or leave it stuck after a denied pickup or drop

## 11/07/26
* ***Feature:*** Complete rewrite of options search results page for a vastly improved experience - [P.R 1216](https://github.com/PlayTazUO/TazUO/pull/1216) ([yuval-po](https://github.com/yuval-po)) 

## 11/05/26
* ***Feature:*** The Tinkerer's Art, Land, and Texture tabs now have a Target button - targeting an object jumps straight to its art, land, or texture entry, including land tiles and objects standing on them
* ***Fix:*** `API.CastSpell` no longer crashes the client with a `NullReferenceException` when called with `None` or an empty spell name - the cast is skipped, and spell-name lookup now tolerates missing names
* ***Fix:*** Stopping a Legion script while it was still starting up no longer crashes the client with an unhandled `ThreadInterruptedException` - the stop is now caught during script setup, so the script is not executed and shuts down normally
* ***Feature:*** The grid container loot icon now opens the item selection menu on single click - Alt + Click selects everything, and Ctrl + Click toggles single-click looting
* ***Fix:*** The UseSkill macro list now shows skill names from the client's data files, so custom or renamed skills match the skills menu - the stored macro values keep their existing enum ordering, so saved macros still work

## 11/04/26
* ***Fix:*** Modifier-only inputs not recognized by the `IsKeyPressed` API - [P.R 1207](https://github.com/PlayTazUO/TazUO/pull/1207) ([yuval-po](https://github.com/yuval-po))

## 11/03/26
* ***Fix:*** Overheads above a mobile no longer overlap: the simple healthbar, the name, the nameplate and the HP percentage now stack from the top of the drawn sprite, mounted or not - the HP percentage no longer covers the nameplate's bars or the simple healthbar, and the player's and party members' nameplates no longer sit on the head with the name drawn below the bars - [P.R 1205](https://github.com/PlayTazUO/TazUO/pull/1205) ([DavideRei](https://github.com/DavideRei))
* ***Fix:*** Application crash due to off-thread usage of certain chat related functions - [P.R 1206](https://github.com/PlayTazUO/TazUO/pull/1206) ([yuval-po](https://github.com/yuval-po))

## 11/02/26
* ***Feature:*** The chat window is now a resizable modern (Myra) window, matching the rest of the client UI - channel selection, double-click to join, leave and create all work as before
* ***Fix:*** Running macros now stop when you log out or disconnect - previously a macro could keep firing actions while the logout request was pending and resume after logging back in
* ***Fix:*** Login popup messages can now be dismissed with Enter or numpad Enter, just like clicking the OK button

## 10/31/26
* ***Feature:*** Added Saturation as a VFX technique - [P.R 1195](https://github.com/PlayTazUO/TazUO/pull/1195) ([yuval-po](https://github.com/yuval-po))
* ***Legion:*** Added `OnMapChanged` event - [P.R 1195](https://github.com/PlayTazUO/TazUO/pull/1195) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Improved performance of some VFX techniques - [P.R 1195](https://github.com/PlayTazUO/TazUO/pull/1195) ([yuval-po](https://github.com/yuval-po))

## 10/30/26
* ***Fix:*** The client no longer disappears without a crash report (SIGSEGV on the audio thread) after a few hours of play on Linux - the bundled FAudio mixer had a resampling bug that wrote past its output buffer when the 10ms audio updates were resampled, corrupting the heap until the audio thread faulted; FNA and FAudio are updated to 26.10, which fixes the resample tap overrun
* ***Fix:*** Duplicate world map marker icons no longer leak GPU memory each time the map is opened - icons with the same name in multiple `MapIcons` folders are now de-duplicated, with the server-specific icon taking precedence and the replaced texture disposed

## 10/27/26
* ***Fix:*** Modern windows no longer resize when dragging over whilst holding an item - [P.R 1193](https://github.com/PlayTazUO/TazUO/pull/1193) ([yuval-po](https://github.com/yuval-po))
* ***Legion:*** `API.Profile.GetSavedMountSerial()` returns the serial saved by `API.SetMount` and the `Set mount` macro, or 0 if none is set - [P.R 1193](https://github.com/PlayTazUO/TazUO/pull/1193) ([yuval-po](https://github.com/yuval-po))

## 10/26/26
* ***Fix:*** Fixed the nameplate options gump not reopening after it was closed with right-click while `Stay active` was on - holding the nameplate hotkey now brings it back

## 10/25/26
* ***Fix:*** A denied step (e.g. walking into a mobile) no longer clears the weather - the server doesn't resend it, so rain or snow vanished until the weather changed
* ***Feature:*** Lightning lights up the night with a double flash, without changing the server or custom light level - can be turned off in Video > Lighting (`Lightning flash`)
* ***Legion:*** `API.RequestTarget` and `API.RequestAnyTarget` can now target a world map location - the selected coordinates are available through `API.LastTargetPos` (the returned serial is 0 for a location)
* ***Feature:*** Added VFX/Shake support to LegionAPI - [P.R 1179](https://github.com/PlayTazUO/TazUO/pull/1179) ([yuval-po](https://github.com/yuval-po))
* ***Fix:*** Crash on shutdown due to setting NRE - [P.R 1179](https://github.com/PlayTazUO/TazUO/pull/1179) ([yuval-po](https://github.com/yuval-po))
* ***Feature:*** The Mount, Toggle mount and Set mount macros now accept mount items as well as creatures, supporting servers that mount by double-clicking a mount item in your inventory
* ***Feature:*** Grid container searches support regular expressions when the query begins with `$` (the `$` is not part of the pattern), matched case-insensitively against item names and tooltips
* ***Feature:*** Spell indicators can start tracking a cast as soon as the client sends the cast packet, instead of waiting for the server's power words - new off-by-default `Begin spell indicator on cast` option in the Spells options and the Assistant spell indicators tab
* ***Feature:*** Graphic replacement filters have a per-entry `Enabled` checkbox in the Assistant filters tab - entries can be turned off without deleting them, and existing filters stay enabled after updating
* ***Fix:*** Logging out no longer crashes with a `NullReferenceException` when the player or profile is already gone (e.g. confirming the quit dialog while the world is shutting down) - the last-equipment snapshot is skipped in that case
* ***Legion:*** `API.Pathfind`, `API.PathfindEntity` and `API.GetPath` now use the world-map pathfinder when the destination is more than 10 tiles away, so scripts can route long distances like world-map click-to-walk instead of failing
* ***Fix:*** Clicking the resizable journal no longer steals keyboard focus from the game - arrow-key/WASD movement and Enter to open chat keep working, and a text selection no longer blocks the next key press
* ***Fix:*** Script macro buttons created from the script manager target the script's folder path, so same-named scripts in different folders no longer run the wrong one
* ***Fix:*** Effects no longer crash the client when their graphic is outside the static tile table (e.g. lightning's `0x4E20`) - the tiledata lookup now falls back to an empty entry instead of throwing `IndexOutOfRangeException`
* ***Fix:*** Drawing an effect whose graphic is outside the static tile table (e.g. lightning) no longer crashes while the world render list is built - the draw-time tiledata lookups use the same safe fallback as effect creation, and so do multis, dropped items and light sources

## 10/20/26
* ***Feature:*** Grid containers draw a second art for item stacks, like the classic container gump
* ***Fix:*** Flying monsters whose body has no fly animation keep using their walk and stand animations
* ***Fix:*** Lights near the camera no longer disappear in crowded areas or with a large viewport - lights per frame were capped at 100 (the number of light graphics), and the off-screen light margin filled the cap before the closest lights were collected
* ***Feature:*** Grid containers: closing a container carried by another mobile (a player vendor, a pack animal) also closes its inner containers, like the bank
* ***Feature:*** Xml Gump health bars show a paralyzed state - new `hue_paralyzed` and `image_foreground_paralyzed` attributes (default hue 49)
* ***Fix:*** Animals without a second attack animation now play their first attack when the server requests the second one, instead of showing nothing
* ***Fix:*** Always run unless hidden no longer forces ghosts to walk on servers that flag them as hidden
* ***Fix:*** Elf and gargoyle ghosts keep their gender and race, and gargoyle ghosts no longer use the opposite gender's body animation
* ***Fix:*** Fixed the tiledata static count being overestimated - the 20-character tile names were measured as a pointer, so the static table was oversized and graphics past the end of `tiledata.mul` passed validity checks as empty tiles
* ***Fix:*** The trade window no longer caps the gold and platinum offers separately at each balance - the server converts between the two (1 platinum = 1,000,000,000 gold), so each field is now limited by your total wealth minus what the other field already offers
* ***Fix:*** Statics high on the map are no longer hidden or cut off - statics at the maximum height (Z 127) stay visible when there is nothing above the player, and tall statics whose top goes past Z 150 are drawn
* ***Fix:*** Weapons held by a sitting character are no longer squashed by the sitting animation - only the body is folded
* ***Fix:*** The season packet no longer starts music track 0 or 1 when the season changes and nothing is playing - its second byte is a play-sound flag, not a music index
* ***Fix:*** Music volume changes (including unchecking `Enable Music`) now apply to the track already playing when `Reproduce sounds in background` is enabled
* ***Fix:*** Mobiles and corpses whose body has no second death animation (common on custom creatures and mounts) no longer turn invisible when they die running - they fall back to the first death animation
* ***Fix:*** Non-movable server gumps (e.g. a region name shown over the viewport) always open where the server places them - a position remembered from earlier in the session, saved in the profile at logout, or pinned by "save all gump positions automatically" no longer overrides it, and that option no longer pins non-movable gumps
* ***Fix:*** The weather start message (e.g. "It begins to rain") no longer repeats when the server resends the same weather or the player crosses a short clear stretch - it shows again only when that weather returns more than a minute after stopping

## 10/16/26
* ***Feature:*** Added an in-game visual editor for Xml Gumps - open it with the `xmleditor` command or the top bar's Xml Gumps menu. It lists every element, lets you add, duplicate, delete and reorder them, and edits each attribute in a property panel (with hue and graphic pickers).
* ***Fix:*** Moving with the keyboard (arrow keys, WASD, or a walk macro) now cancels auto follow, matching mouse movement instead of leaving follow active
* ***Fix:*** The resizable journal now only auto-scrolls to the newest entry when it is already scrolled to the bottom - if it is scrolled partially or all the way up, incoming messages no longer shift the view, so reading or selecting text is not disturbed

## 10/13/26
* ***Fix:*** Fixed a client crash when a vendor's sell list contained the same item serial twice (`ArgumentException: Argument_AddingDuplicateWithKey`) - a duplicate entry now replaces the previous shop item instead of throwing
* ***Feature:*** Added `API.CreateEffect(...)` to Legion scripting, allowing scripts to create and display local visual effects (spell animations, projectiles, explosions) in the game world
* ***Legion:*** Added `API.Gumps.CreateGumpSlider(...)` to Legion scripting, creating a horizontal slider control with a readable/settable `Value`, `MinValue`/`MaxValue`, and an `OnValueChanged(callback)` hook
* ***Legion:*** Fixed `API.MoveItemOffset()` and `API.QueueMoveItemOffset()` mishandling their `z` argument - an explicit `z` is now treated as an offset from the player (previously it was compared against the destination tile's absolute land/static z and could be silently overridden), and leaving `z` blank now drops at the ground/static z of the destination tile

## 10/12/26
* ***Misc:*** Added infrastructure for per-window help and improved resource cleanup when closing Myra windows - [P.R 1149](https://github.com/PlayTazUO/TazUO/pull/1149) ([yuval-po](https://github.com/yuval-po)) 
* ***Feature:*** Added support for Enhanced Map protocol, this works for existing servers and will also work for TazUO's fork of a more modern EnhancedMap server
* ***Feature:*** The equipment durability tracker can now watch any mobile, not just your own character - opening a mobile's paperdoll requests its equipment properties, and a durability tracker icon appears on that paperdoll once durability data is known. Clicking it opens the tracker, titled with the mobile's name
* ***Misc:*** The pattern used to read durability from an item's tooltip is now the customizable `durability_regex` language key (the default still matches text like `Durability 45 / 255`), so servers using different wording can be supported without a client change
* ***Fix:*** Fixed shift-clicking an item to add it to auto loot appearing to do nothing - the Auto Loot and Scavenger lists were built once and never refreshed, so the item only showed after the client was restarted. Those tabs now rebuild when revisited
* ***Fix:*** Shift-clicking an item to add it to auto loot no longer claims success when the auto loot config failed to load; the client now reports that it is not ready instead
* ***Fix:*** The network status gump's ping no longer freezes at its last value when the connection stops receiving replies - the outstanding probe's age is reported once it exceeds the running average, so the figure climbs to show the stall

## 10/11/26
* ***Feature:*** The network status gump now shows the last ping alongside the average in expanded view, as `avg (last)`
* ***Feature:*** The profiler window's columns can now be sorted by clicking their headers, with a second click flipping the direction and an arrow marking the active column
* ***Fix:*** Fixed a client crash on login/character change (`InvalidOperationException: Collection was modified`) when a gump's disposal added or removed other gumps while the UI was being cleared - `UIManager.Clear()` now disposes from a snapshot of the gump list
* ***Fix:*** Fixed a client crash (`InvalidOperationException: ConcurrentOperationsNotSupported`) when voice recognition put recognized speech into the chat textbox - the audio-processing thread was writing to the UI directly, so the textbox measured text through FontStashSharp while the main thread was drawing. The text is now inserted on the main thread

## 10/10/26
* ***Fix:*** Fixed double right-click pathfinding getting stuck walking toward the cursor instead of following the path to the clicked tile - after a double-click started a pathfind, the right-button state was left set, so each frame overrode the pathfinder with a cursor walk until another right-click. This only affected double-click; "Single click for pathfinding" was unaffected

## 10/8/26
* ***Feature:*** Completely re-written the Macro Button Editor and added additional functionality - [P.R 1131](https://github.com/PlayTazUO/TazUO/pull/1131) ([yuval-po](https://github.com/yuval-po))
* ***Fix:*** Fixed an issue in which some windows remained partially active after close - [P.R 1131](https://github.com/PlayTazUO/TazUO/pull/1131) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Updated some option texts/tooltips for better clarity - [P.R 1131](https://github.com/PlayTazUO/TazUO/pull/1131) ([yuval-po](https://github.com/yuval-po))
* ***Feature:*** Added a "Show resurrection waypoints" option to the world map, drawing server-sent healer waypoints as orange dots with their names on hover
* ***Misc:*** Removed the legacy options window (`ModernOptionsGump`) and its `old-options-window` and `optlink` commands - every settings entry point, including the gamepad Start button, now opens the current options window
* ***Misc:*** Removed the spell bar system - the Spell Bar gump, its manager, presets, and the Assistant > General > Spell Bar tab. The "Spell bar windows" Hide-HUD entry and the spell bar row macros are gone too (their macro IDs stay reserved so saved macros still load). The shared spell quick-search widget remains for the top bar and the action/counter bar context menu
* ***Misc:*** Removed 253 stale entries from `language.ini` left behind by removed or renamed features, and added `tools/check_language_keys.py` to report (and `--prune`) unreferenced keys going forward
* ***Misc:*** Removed the legacy SQL profile settings and their one-time migration shim (`SqlProfile.cs`) now that settings live in JSON again, along with the now-unused SQL settings source generator and its attribute. The photosensitivity-warning acknowledgement is kept as a regular profile setting
* ***Feature:*** Action bars now have a per-bar "Hide label" option in their cell context menu; hiding the label collapses the header so the cells sit flush with the top
* ***Feature:*** The network status gump now shows total packets sent and received on their own line, abbreviated with k/m/b suffixes once large
* ***Fix:*** The in-game ping now falls back to an ICMP ping when a server does not answer the protocol ping packet, and stops trying for the rest of the session (showing "Ping: N/A") if ICMP fails too
* ***Fix:*** Mobile movement now animates at the server's actual step cadence even when it is slower than the default, so mobs on custom speeds no longer stutter move-then-stall; facing-turns no longer cause the first move after them to dart, and cadences slower than a walk keep the normal step-then-stand look
* ***Fix:*** Fixed animal bodies without a run animation sliding on their stand frames while moving - they now use the walk animation
* ***Fix:*** Fixed a client crash when a multi or item referenced a static graphic outside the loaded `tiledata.mul` range (custom or mismatched data files, or server-driven art) - `Static`, `Multi`, `Item` and `ItemHold` now fall back to an empty tile instead of throwing `IndexOutOfRangeException` while handling packets
* ***Misc:*** The crash log now recognises more failures and offers targeted advice: missing or mismatched animation files (`anim*.mul`/`AnimationFrame*.uop`) and gump art (`gumpart.mul`/`gumpartLegacyMUL.uop`), a read-only install location (`Read-only file system`), startup with no video device, and FontStashSharp text-measurement faults caused by scripts building text off the main thread

## 10/7/26
* ***Feature:*** Added a "Warmode" filter to the nameplate options, so only mobiles in war mode (`Mobile.InWarMode`) can be shown
* ***Legion:*** Added `API.RequestHotkey(prompt, timeout)` to pop up the in-game hotkey capture window and return the chosen key combination as a string, ready to pass straight to `API.OnHotKey()` or `API.IsKeyPressed()` (for example `"CTRL+SHIFT+F1"`); only keyboard bindings are accepted, and it returns an empty string if the window is cancelled or the timeout elapses
* ***Fix:*** Relative UO data directory paths are now resolved against the client install directory instead of the process working directory, so a relative `ultimaonlinedirectory` (or `-uopath`) works the same however the client is launched. The value is still saved as-is, so relative paths stay relative in `settings.json`
* ***Fix:*** Reduced stutter when entering new areas - static art is now decoded ahead of time on the main thread within a small per-frame budget, instead of all at once the first time each graphic is drawn

## 10/03/26
* ***Fix:*** Fixed trees and other statics popping in at the screen edges while walking - viewport culling now accounts for the full art size (art is centered horizontally and grows upward from its base tile) instead of culling on the base tile alone, and map chunks are preloaded just beyond the viewport so statics are resident before they scroll into view
* ***Feature:*** Changing a containers (local) custom name will now also show in it's tooltip
* ***Misc:*** Adjusted tooltip rendering behavior when near the edge of the screen - [P.R 1118](https://github.com/PlayTazUO/TazUO/pull/1118) ([yuval-po](https://github.com/yuval-po)) 
* ***Misc:*** Split the "Auto unequp for actions" setting into separate settings for spells and potions - [P.R 1112](https://github.com/PlayTazUO/TazUO/pull/1112) ([yuval-po](https://github.com/yuval-po))
* ***Fix:*** Removed duplicated "Turn delay", "Show incoming mobiles" and "Show incoming corpses" settings - [P.R 1112](https://github.com/PlayTazUO/TazUO/pull/1112) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Added per-packet tracking to profiler - [P.R 1112](https://github.com/PlayTazUO/TazUO/pull/1112) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Improved packet logger with additional debug information - [P.R 1112](https://github.com/PlayTazUO/TazUO/pull/1112) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Reduced the work and memory allocated when opening server gumps - compressed gump decompression now reuses pooled buffers, gump text lines skip a redundant NUL scan, and layout parsing no longer allocates a token list per command or rebuilds each command with string joins
* ***Misc:*** Reworked outgoing network sends to be event-driven instead of polling every millisecond, so a queued packet is written immediately rather than on the next tick. This also removes the send-path lock that could contend with the game thread and the 4 KiB send chunking left over from the old synchronous path
* ***Misc:*** Reduced rendering spikes when entering new areas: UOP animation data compressed with the BWT codec now decompresses several times faster (the decoder no longer builds and sorts a 65K-entry table, and its large shifts use a bulk move instead of byte-at-a-time), and animation reads reuse a pooled buffer instead of allocating per load
* ***Fix:*** Fixed a multi-hundred-millisecond freeze when a custom house design loads (packet 0xD8) - each component was re-scanning the full wall/floor/roof/door/stair/teleport tables to classify it, and one tile loop still linearly searched every component. Lookups are now memoized and use the house's spatial index

## 10/2/26
* ***Feature:*** The system chat message width is now adjustable under Options > Chat > Speech (defaults to the previous 320px), controlling how wide messages get before wrapping
* ***Feature:*** Added a "Stack health bars" option to the last attack health bars, so automatically opened bars are offset instead of opening on top of each other. It is mutually exclusive with "Update one bar as last attack", and gains an "Anchor health bars" sub-option to keep the stacked bars anchored together
* ***Misc:*** Moved the last attack health bar options into their own section under Options > Health Bars
* ***Fix:*** Fixed the nameplate mini-settings gump ignoring right-click to close after logging back in with "Stay active" enabled - the closeable state was only synced while toggling the checkbox during the session, so it is now seeded from the saved "Stay active" setting when the gump opens
* ***Fix:*** Fixed a client crash when an item tooltip override or tooltip header format contained a malformed format string (for example an unescaped `{`) - the invalid format is now reported and the plain item name shown instead
* ***Fix:*** Fixed a client crash on mouse click when the clicked control was cleared while its mouse-down handler ran (`NullReferenceException` in `UIManager.OnMouseButtonDown`) - the control is now captured before dispatch so the focus update no longer dereferences a missing control

## 9/28/26
* ***Feature:*** Added a "Toggle Scavenging" macro, and both it and "Toggle Auto Loot" now report when they enable or disable
* ***Feature:*** Added "Set Rows" and "Set Columns" options to the Action Bar cell context menu's Size submenu, so you can type an exact row or column count
* ***Feature:*** The improved buff bar's names and timers now use TrueType fonts instead of the classic bitmap font, with a selectable font and size under Options > Fonts (defaults to avadonian)
* ***Fix:*** Fixed Action Bar cells sliding to a new position when adding or removing a column - every cell below the first row shifted because the grid is stored row-major. Cells now keep their visual position
* ***Fix:*** Fixed the spell cursor indicator (including the line for linear spells like Wall of Stone) vanishing as soon as the target cursor appeared - the cast was being cleared in the network gap before the cursor arrived, so the indicator now shows until the cursor closes or the cast is cleared, and no longer requires "Show Range During Cast"
* ***Feature:*** Added a cursor-following debug overlay when `-debug` mode is enabled - it identifies what is under the cursor (world objects, items, land, statics, and gumps/controls), shows a sprite preview where one exists, and reports the button ID when hovering a server gump button
* ***Fix:*** Adjusted rider heights on several mounts: raised on the Clydesdale and elemental horses, lowered on the Manticore and True Britannian Horse
* ***Fix:*** Applied `verdata.mul` animation patches (FileID 6) - animations shipped only as verdata patches (custom mounts, creatures, clothing on some shards) now render and animate instead of being invisible
* ***Feature:*** Added support for a plain-text `Clilocs.txt` in the client folder to add or override cliloc strings (one per line: `number` then whitespace then text, `#` for comments)
* ***Feature:*** Added support for loose art, gump and sound files - place static art in `Art/Statics/<id>.art`, land tiles in `Art/Land/<id>.art`, and gumps in `Gumps/<id>.gump`, or 22050 Hz mono 16-bit WAVs in `Sounds/<id>.wav`, to add or override the client's assets without repacking the archives
* ***Fix:*** Fixed server map patches (0xBF 0x18) reading the land and static patch counts in the wrong order - they arrive statics-first, so land patches were silently discarded on shards that patch ground tiles
* ***Feature:*** When a shared config file changed on disk, the save-conflict prompt now lists which settings differ (old and new values, truncated to fit), and the buttons are shortened so they fit on Windows

## 9/27/26
* ***Feature:*** Added new Action Bars
* ***Fix:*** Fixed the grid container context menu's "Select by name" sub-menu rendering item names as plain text - embedded HTML formatting is now interpreted
* ***Fix:*** Fixed a client crash when drawing a game effect created while no profile was loaded (the effect's captured profile was null) - it now falls back to the default preview profile
* ***Fix:*** Fixed a client crash on shutdown when the save-conflict prompt appeared while the current profile had already been unloaded - input events pumped through the native prompt are no longer dispatched into the tearing-down game, where they could dereference the missing profile
* ***Fix:*** Fixed a client crash when loading a corrupt gump whose gumpart data describes a pixel run past the end of the decoded image - the bad run is now skipped instead of throwing (this could crash at startup on a malformed `gumpart` file)
* ***Fix:*** Fixed a client crash when the journal log location becomes unavailable mid-session (for example a removable or network drive) - the write failure is now logged and journaling to file is disabled instead of propagating into the message handler

## 9/23/26
* ***Feature:*** Added bandaging option to quick heal/cure buttons along with an internal rework of how it works
* ***Feature:*** Added a "Swap equipped items on paperdoll drop" option (on by default) - dropping a wearable onto a paperdoll slot that already holds an item now unequips the existing item and equips the dropped one instead of doing nothing
* ***Feature:*** Added a "Use KR equip packet for swaps" sub-option (off by default, per-server) - when enabled, paperdoll equip swaps use the KR equip macro packet (0xEC) the dress agent uses instead of the queue-based pickup/drop sequence
* ***Fix:*** Fixed the overhead spell format not applying to Chivalry spells - their mantras arrive as localized cliloc messages rather than `MessageType.Spell`, so they are now treated as spells for formatting/hue
* ***Misc:*** Updated compact horizontal status bar style by rearranging a few items and adding a few colors to more easily distinguish important values
* ***Fix:*** Fixed a client crash in the "Enter Location" window when typing coordinates larger than an `int` could hold (the parsed X/Y overflowed) - oversized numbers are now treated as invalid input instead
* ***Fix:*** Fixed a client crash when the weather system rescaled its effects after the window size changed while the weather had no effects configured (a divide-by-zero on the previous scaled count)
* ***Fix:*** Fixed a client crash on shutdown when the save-conflict prompt appeared while the current profile had already been unloaded - key input arriving through the prompt no longer dereferences the missing profile

## 9/22/26
* ***Fix:*** Fixed the Legion Script `GetContainerGump()` returning nothing for an open container on the ground when its name overhead was showing - it now finds the container window

## 9/18/26
* ***Feature:*** Added a "Log History" option to the login screen's options menu
* ***Fix:*** Fixed the log history window showing two overlapping scrollbars when resized small - the text area now fills the window's remaining space and is the only scroll region
* ***Fix:*** Fixed a crash on shutdown when the voice recognition Vosk assembly could not be resolved during disposal - the error is now logged and the client unloads cleanly
* ***Fix:*** Fixed a crash on shutdown when the web map server's `System.Net.HttpListener` assembly could not be resolved - the error is now logged and the client unloads cleanly
* ***Fix:*** Fixed a client crash when drawing a corrupt or invalid static art entry with negative or oversized dimensions (the `width * height` pixel buffer overflowed) - the entry is now ignored instead
* ***Fix:*** Fixed a crash on shutdown when `gumps.xml` could not be written because another process (antivirus, cloud sync, a second client) was holding it - the failure is now logged instead of crashing
* ***Fix:*** Fixed a client crash when a Legion script error could not be formatted by IronPython because a runtime assembly (`System.Diagnostics.StackTrace`) was missing - the error is now logged and the raw exception shown instead

## 9/17/26
* ***Feature:*** Added a "Show server prompts in a popup window" option to the Options chat tab, so server prompts (like naming a rune) can be toggled between the popup and chat input without using the checkbox inside the popup itself

## 9/15/26
* ***Misc:*** Confirm with user when saving shared configs between clients that are mismatched which one to keep
* ***Feature:*** Counter bar cells now show the hotkey in the tooltip
* ***Feature:*** Healthbar collector now supports anchoring together and expanding width in addition to height
* ***Fix:*** Fixed grid container items locked to the same slot double stacking - the first item keeps the slot and the second is moved to the first empty slot

## 9/13/26
* ***Feature:*** Added a "Skip locked-down items" option to the Scavenger agent tab (on by default) so locked down or secured house decorations are no longer picked up - [P.R 1079](https://github.com/PlayTazUO/TazUO/pull/1079) ([yuval-po](https://github.com/yuval-po))
* ***Feature:*** Added a "Send crash reports" option under Options > Misc (on by default) to opt out of uploading crash reports; crash logs are still written to your Logs folder either way - [P.R 1079](https://github.com/PlayTazUO/TazUO/pull/1079) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Crash reports now include the .NET runtime, OS/architecture, and an anonymous install ID (a random value in `Data/installid`, no hardware, account, or network information) to group reports from the same installation - [P.R 1079](https://github.com/PlayTazUO/TazUO/pull/1079) ([yuval-po](https://github.com/yuval-po))
* ***Misc:*** Localized the Scavenger agent tab - [P.R 1079](https://github.com/PlayTazUO/TazUO/pull/1079) ([yuval-po](https://github.com/yuval-po))

## 9/12/26
* ***Feature:*** Increased the maximum world map zoom from 8x to 10x
* ***Legion:*** Added `API.SetLastTarget()` to override the client's last target - pass an entity `serial`, or a location (`x`, `y`, `z`) with an optional `graphic` to set a static (or land when omitted)

## 9/10/26
* ***Feature:*** Added `ForceDriver = 4` to force DirectX 11. Set it in the profile's `settings.json`. This can significantly improve performance on some Windows machines where OpenGL performs poorly. **If you experience low FPS or unusually poor performance, try setting `ForceDriver` to `4`** - [P.R 1067](https://github.com/PlayTazUO/TazUO/pull/1067) ([LasherasGH](https://github.com/LasherasGH))
* ***Legion:*** Added `API.TargetRel()` to target the topmost visible object (entity, static/multi, or land) at a tile offset from the player, and added `Target()`/`TargetRel()` to entity objects to target the entity itself or a tile relative to its position
* ***Legion:*** Fixed `API.TargetTileRel()` to target the highest non-land tile at the location instead of the base land tile. `API.TargetRel()`, `API.TargetTileRel()`, and entity `TargetRel()` accept a new `tilesOnly` argument (default `True`) to ignore entities
* ***Fix:*** Fixed `PlayerMobile.IsCasting` not being cleared when a spell finished casting successfully, which could leave the self-heal hotkey and scripts waiting on a cast that had already ended. The casting freeze now only releases the freeze the client applied, so it no longer clears server-side paralysis on an HP change
* ***Fix:*** Fixed crashes on startup when the native zlib library could not be loaded (for example a missing or mismatched `zlib.dll`). TazUO now always uses the built-in managed zlib, and the native `zlib.dll` is no longer shipped. The "Force using a managed zlib" option and the `-zlib` launch argument were removed since they are no longer needed

## 9/8/26
* ***Feature:*** Added a "Multi Move" sub-menu to the grid container context menu for selecting items into the multi-move system - "Select all", "Select by layer" (populated only with layers present in the container), "Select by graphic" (each entry shows the item's art next to its graphic id), and "Select by name" (distinct item names, no duplicates)
* ***Fix:*** Fixed a NullReferenceException when opening a grid container caused by the new "Multi Move" context menu being built before the container's slot manager existed

## 9/7/26
* ***Legion:*** Added optional filters to `API.GetAllMobiles()` - `name` (case-insensitive partial match), `graphics`, `hues`, `minDistance`, `isHuman`, `isFemale`, `isGhost` (dead mobiles), `isFriend` (friends list), `poisoned`, `paralyzed`, and `hasLineOfSight`; each is ignored unless supplied, and `True`/`False` toggles include or exclude
* ***Fix:*** Added a crash fix suggestion for when SDL cannot start the video system because the OS offers no display to the process (game launched outside a graphical desktop session, e.g. over SSH or on a headless machine) - crash logs now explain the cause and how to launch the game with a desktop display
* ***Fix:*** Fixed a `ThreadInterruptedException` client crash when stopping a Legion script at the exact moment it was finishing on its own - the stop's pending thread interrupt now surfaces safely at the script's final cleanup instead of killing the script thread as an unhandled exception

## 9/6/26
* ***Misc:*** Changed city selection gump to use clilocs for facet location instead of hard coded
* ***Feature:*** Added ObjectUsed API event, support for multi-sound/serial overlay triggers and a new ObjectUsed overlay trigger - [P.R 1051](https://github.com/PlayTazUO/TazUO/pull/1051) ([yuval-po](https://github.com/yuval-po))

## 9/5/26
* ***Fix:*** Fixed nameplate profiles not working with modifier only hotkeys
* ***Fix:*** Fixed the world map "always show markers at any zoom" option not showing marker name labels when zoomed out - labels now respect the always-show override instead of being hidden below zoom level 6
* ***Fix:*** Fixed a NullReferenceException in world map pathfinding when the player left the world or closed the map gump while a path search was still running on its background thread - the completion and step-failed callbacks now check whether the world/player is still present and abandon cleanly instead of crashing
* ***Legion:*** Hardened the Legion scripting API against the world, player, or map going null while a script is running (e.g. during world teardown) - calls like `API.Pathfind`, `API.PathfindEntity`, `API.GetPath`, movement, targeting, and item handling now safely return false/null instead of throwing a NullReferenceException
* ***Fix:*** Fixed version number in PR builds
* ***Legion:*** Fixed a Legion script being wrongly reported as "did not stop and keeps running in the background" (and then locked out of restarting) when it was stopped and started again within the 2 second stop grace period - the stop check now only acts on the exact thread it was issued for, so a stale check can't mistake a new run for an unstopped one
* ***Legion:*** Fixed a legion script crash when player was null checking for skills

## 9/4/26
* ***Feature:*** Custom cooldown bars now continue checking later rules when a sender filter does not match and no longer treat messages without a source as Self or Other

### Features
* Added a new modern status gump with progress bars
* Added a new modern vertical status bar option
* Added a new modern horizontal status bar option
* Added a new modern horizontal compact status bar option
* Added a new modern compact status bar option
* Grid container item locks now expire after 60 days of the item being absent from the container, automatically clearing the saved lock and slot
* Separated Scavenger agent from Autoloot, they now each have their own loot lists and enabled/disabled toggles
* Added a per-container option to disable grid highlighting without affecting other containers - [P.R 1032](https://github.com/PlayTazUO/TazUO/pull/1032) ([Aryx75](https://github.com/Aryx75))
* Added a world map context menu option to always show map markers regardless of zoom level
* Added a per-server "Don't reopen corpses that have already been opened" option that keeps track of opened corpses and skips auto-reopening them

### Legion
* Added a warning about upcoming changes and to update your scripts
* Added a warning when a script fails to stop
* Added a warning when running a script with unbounded while loops
* Added `API.IsKeyPressed("CTRL+SHIFT+F1")` method to see if a key(s) is currently held down
* Added `API.Gumps.CreateGumpRenderedMapArea` to build a rendered area of the map in a gump
* Removed hard 30 second limit on `API.Pause()`
* Added `GetSpellsInSpellbook(uint serial)`, listing all spell names in that spellbook

### Misc
* Mouse handling performance improvements
* Added auto pruning to Item Database to prevent unbounded database growth ( 120 days since item last seen, it's deleted )
* Increase max global scale to 300% up from 175%
* Migrated more settings to global scoped json settings

### Fixes
* Fixed the health bar indicator threshold so its percentage setting is applied correctly - [P.R 1052](https://github.com/PlayTazUO/TazUO/pull/1052) ([Aryx75](https://github.com/Aryx75))
* Fixed a NullReferenceException in `API.UseSkill()` when the player was null (world tearing down) or the skill list was not yet loaded - the call now safely returns without using the skill
* Fixed missing key codes in plugin keyup processing
* Fixed timestamped Global Chat messages sent by the local player not appearing in Global Chat journal tabs - [P.R 1035](https://github.com/PlayTazUO/TazUO/pull/1035) ([Aryx75](https://github.com/Aryx75))
* Fixed a crash (`IndexOutOfRangeException` in `Mobile.Draw`) that could occur when rendering a mobile whose queued walk step carried an unmasked direction byte (e.g. the running flag) - the direction is now always normalized to 0-7 before use
* Fixed a client crash at startup when the generated `Data/Client` files (`chair.txt`, `lights.txt`, `lightshaders.txt`) could not be written or read because another process (antivirus, OneDrive, a second instance, or an editor) held a lock on them - the client now logs a clear error and continues with the built-in defaults instead of crashing
* Fixed locked grid container items no longer reclaiming their locked cell (and appearing unlocked) after being moved out of the container and back
* Addressed a cross-thread issue and hardened controls a bit against future cross threading
* Added a crash fix suggestion for when Windows blocks one of TazUO's files with an application control policy, whether a managed assembly loaded at runtime (for example MP3Sharp.dll) or a native library (for example FNA3D.dll) failing during startup
* Fixed a client crash at login when the persistent-vars database could not be created or opened (e.g. the game's Data directory is not writable) - the client now logs a clear error and keeps running, with script variables simply not persisted until the directory is writable again
* Hardened the SQLite layer to also quarantine and rebuild database files that cannot be opened (SQLite "unable to open database file"), not just files detected as corrupt
* Fixed a client crash when using `API.Gumps.CreateGumpRenderedMapArea` (map offsets were being dereferenced as pointers), and made it render only the requested region with proper cleanup on close
* Fixed a crash fix for a race condition while opening a container during shutdown
* Fixed a NullReferenceException when opening a grid container while the world was tearing down (player could be nulled mid-construction)
* Myra sliders and checkboxes no longer listen to right clicks (Causing accidental changed when closing via right click over a checkbox/slider)
* Improved treasure map location calculations - [P.R 1012](https://github.com/PlayTazUO/TazUO/pull/1012) [Erumite](https://github.com/Erumite)
* Door movement blocking no longer stops you from walking into closed doors when the "Open doors while pathfinding" (smooth doors) setting is enabled, and the option label is now "Block walking into doors"
* Fixed a client crash at startup when `settings.json` is missing or corrupt - command-line arguments are now applied after the fallback settings are restored
* Fixed a NullReferenceException when an extended stats packet (0x19) arrived while the world was tearing down (player could be nulled mid-construction)
* Fixed a NullReferenceException in the journal when a journal entry could not be recycled from the journal history (a torn read of the non-thread-safe journal deque) - the client now falls back to a fresh entry, skips null/whitespace message text, and `API.HeadMsg` ignores empty messages
* Added a crash fix suggestion when a crash happens on a background thread spawned by a third-party plugin/assistant (for example a UO copilot running its own UI) - the crash log now points to the plugin as the likely cause instead of TazUO

## 5.31.2

### Legion
* Added a `sortby` parameter to `API.GetAllMobiles()`, supporting `Distance`, `Hits`, and `MaxHits` (case insensitive, defaults to `Distance`)

### Features
* Tooltip overrides now support global, account, server, and char specific entries
* Added max option to autoloot (autoloot up to x amt in your destination bag)
* Added a new overlay system event trigger - Buff/Debuff - [P.R 974](https://github.com/PlayTazUO/TazUO/pull/974) ([yuval-po](https://github.com/yuval-po))
* Added search functionality to the Tinkerer's Art Browser - [P.R 974](https://github.com/PlayTazUO/TazUO/pull/974) ([yuval-po](https://github.com/yuval-po))
* Added a translucent ground preview of the item being dragged, shown on the tile it would land on when dropped on the ground (drag distance and Z-banded), toggleable under Gameplay -> Misc, enabled by default ([bittiez](https://github.com/bittiez))
* Added an option to classify timestamped system messages as Global Chat using configurable regular expressions - [P.R 1014](https://github.com/PlayTazUO/TazUO/pull/1014) ([Aryx75](https://github.com/Aryx75))

### Misc
* Added a Mount Distance option to the Option's combat tab - [P.R 995](https://github.com/PlayTazUO/TazUO/pull/995) ([yuval-po](https://github.com/yuval-po))
* Added 2 new crash fix suggestions for Windows based systems - [P.R 994](https://github.com/PlayTazUO/TazUO/pull/994) ([yuval-po](https://github.com/yuval-po))
* Added spacing before capitals on equipement layer tooltips in paperdolls
* Changed Dress and Organizer agent tabs to have a more compact list instead of awkward buttons for configs
* The classic journal gump (JournalGump) now respects the "Hide journal timestamps" setting, which was moved from per-profile to machine-wide (global) settings

### Fixes
* The right/bottom dead space that appeared when using a global scale below 100% is now usable: gumps, windows, containers, and the world viewport can be dragged into and interacted with there, and gumps/dropdowns/tooltips now center and clamp against the full visible window instead of the shrunken world view
* Properly restore corpse container position after new game session
* Attempt to catch plugin crashes before the kill the client
* Fix a rare crash fix on periphial input before profiles have been loaded
* Fixed incorrect rendering of partially-hued textures in Myra components - [P.R 989](https://github.com/PlayTazUO/TazUO/pull/989) ([yuval-po](https://github.com/yuval-po))
* Improved erratic ToggleMount/Mount/Dismount macro behavior - [P.R 982](https://github.com/PlayTazUO/TazUO/pull/982) ([yuval-po](https://github.com/yuval-po))
* Tooltip overrides should no long show a long number like -1.797673xxxxxxxxxxxx randomly
* Fixed login music being silenced when the regular music toggle was off: login music now uses its own enable/volume settings independently of the main music setting
* Fixed an issue where corrupt Info-Bars could prevent client from loading - [P.R 980](https://github.com/PlayTazUO/TazUO/pull/980) ([yuval-po](https://github.com/yuval-po))
* Fixed a double max height in persistent vars window

## 5.28.1

### Legion
* Added `justice` support to `API.Virtue()` - [P.R 938](https://github.com/PlayTazUO/TazUO/pull/938) ([bittiez](https://github.com/bittiez))
* Added `API.OpenQuestLog()` to open the quest log gump - [P.R 938](https://github.com/PlayTazUO/TazUO/pull/938) ([bittiez](https://github.com/bittiez))
* Added `API.OpenHelp()` to open the help menu - [P.R 938](https://github.com/PlayTazUO/TazUO/pull/938) ([bittiez](https://github.com/bittiez))
* Added run parameter to pathfinding methods
* Added `.IsParalyzed` to mobile objects

### Features
* Added a visual effects composition and management system to allow for custom UI effects such as fog and blur. - [P.R 958](https://github.com/PlayTazUO/TazUO/pull/958) ([yuval-po](https://github.com/yuval-po))
* Added a right-click option to the Journal tab on the top menu bar that opens a context menu with an "Open original journal" option, opening the classic `JournalGump` instead of the resizable journal
* Added a setting to show heal/cure buttons on pet health bars, separate from the existing all-health-bar and friends-list toggles ([bittiez](https://github.com/bittiez))
* Added current global action queue and main thread queue counts to the Profiler window, along with a button to clear the action queue, all refreshed at 250ms
* Added an option to block walking into closed doors, preventing walk requests that the server rejects and the client bounces back from ([bittiez](https://github.com/bittiez))
* Redesign bandage agent tab UI, and add option to use a server command for self heal ([bittiez](https://github.com/bittiez))
* Added a configurable bandage distance to the Bandage Agent (1-15 tiles, default 3) that controls how far friends and allies must be to be bandaged, replacing the previously hardcoded 3-tile range ([bittiez](https://github.com/bittiez))
* Added a configurable auto-target type option to the Bandage Agent (Neutral/Harmful/Beneficial), replacing the previously hardcoded beneficial target type ([bittiez](https://github.com/bittiez))
* When a pin is placed on a server-sent map gump, the client now prints a message with the deciphered coordinates ("I can't be certain but I believe this is somewhere near {x} and {y}.")
* Corpse grid containers now remember their own position (separate from regular containers), saving and restoring it per profile ([bittiez](https://github.com/bittiez))

### Misc
* Replace tooltip override window with a new, easier to view and understand window
* Right click to close should be more accurate now
* Drawing one more tile outside the viewport for smooth static loading
* Clicking login music toggle on login screen should stop music now
* Improved client performance when entering heavily populated areas: network packets are now processed under a per-frame time budget instead of a fixed message cap, unchanged item/mobile updates are skipped, and world object lookups/insertions use single-hash dictionary operations
* Moved the corpse opening settings (auto open corpses, corpse open distance, corpse open options) from the Misc options tab into a "Corpse Opening" container under Gameplay -> Mobiles -> Misc ([bittiez](https://github.com/bittiez))
* Made looting take higher priority over opening corpses *except your own corpse and manually opened corpses*
* Migrated WASD Movement and Single click to cast spell settings to Global settings, migrated turn delay to server settings ([bittiez](https://github.com/bittiez))
* Add some missing weapon abilities

### Fixes
* Fixed a `NoAudioHardwareException` crash on machines without an audio device: the audio availability probe no longer creates a `DynamicSoundEffectInstance` (which left a partially-built object for the GC finalizer to crash on) and instead reads `SoundEffect.MasterVolume` ([bittiez](https://github.com/bittiez))
* Remove presets for auto skinnig knife id's to prevent trying to use the incorrect item on servers ([bittiez](https://github.com/bittiez))
* Fixed a rare crash that could occur when a grid container is moved - [P.R 958](https://github.com/PlayTazUO/TazUO/pull/958) ([yuval-po](https://github.com/yuval-po))
* Fixed the candle flicker effect speeding up while moving: the flicker phase is now seeded from each light's world position instead of its screen position, so it oscillates at a constant speed
* Fixed a NullReferenceException in the counter bar when an item or spell graphic could not be loaded; the icon is now skipped instead of crashing the client ([bittiez](https://github.com/bittiez))
* Fixed stuttering on UltimaLive servers: `GetBlockCrc` now reads the map/statics block with bulk reads instead of one locked seek+read syscall per byte, terrain updates no longer re-read the same map blocks from disk dozens of times per chunk (cached on stream-based files), chunk reloads triggered by streamed terrain/statics updates are now coalesced and time-throttled (rebuilt at most once per frame, spread across frames instead of all at once), and packet file writes are no longer flushed synchronously on the render thread (flushing moved to a background thread) ([bittiez](https://github.com/bittiez))
* Fixed an `ArgumentOutOfRangeException` on UltimaLive servers when the client connected: all reads on UltimaLive's dynamically-growing map/statics files are now serialized under a single lock (previously some read paths bypassed it and could race with the background flush thread) ([bittiez](https://github.com/bittiez))
* Fixed a 1-2 second freeze when taking a screenshot: PNG encoding and file writing now run on a background thread so the frame is no longer stalled

## 5.24.5

### Features
* Added an option to use the modern color picker for things like dye tubs - [P.R 920](https://github.com/PlayTazUO/TazUO/pull/920) ([bittiez](https://github.com/bittiez))
* Added option to allow auto open door system to also close doors - [P.R 919](https://github.com/PlayTazUO/TazUO/pull/919) ([bittiez](https://github.com/bittiez))

### Legion
* Added optional font size to ApiUiTtfTextInputField control - [P.R 912](https://github.com/PlayTazUO/TazUO/pull/912) ([bittiez](https://github.com/bittiez))

### Fixes
* Fixed characters remaining mounted upon death on POL servers - [P.R 923](https://github.com/PlayTazUO/TazUO/pull/923) ([bittiez](https://github.com/bittiez))
* Auto skinning was not firing for old grid loot style ([bittiez](https://github.com/bittiez))
* Query for criminal action should not continue reopening for the same serial ([bittiez](https://github.com/bittiez))
* Fixed a crash (`NoAudioHardwareException`) when the audio device becomes unavailable while sounds are still held by the client; sound instances are now disposed deterministically instead of being left to the garbage collector, so the audio finalizer can no longer crash the client - [P.R 916](https://github.com/PlayTazUO/TazUO/pull/916) ([bittiez](https://github.com/bittiez))
* Fixed the Alt/Shift/Ctrl modifier state getting stuck after Alt+Tab, since the key-up event is never delivered when the window loses focus; modifiers are now cleared on focus loss/gain ([bittiez](https://github.com/bittiez))
* Added a suggested crash fix for plugins crashing TazUO while injecting a network packet into the client (e.g. an assistant's `SendToClient` passing a packet that does not fit its buffer), pointing the user at the plugin rather than TazUO ([bittiez](https://github.com/bittiez))
* Fixed target aura not in the correct spot when game scaled - [P.R 911](https://github.com/PlayTazUO/TazUO/pull/911) ([bittiez](https://github.com/bittiez))
* Fixed a NullReferenceException when scrolling with the opacity hotkey after the current profile is unloaded - [P.R 910](https://github.com/PlayTazUO/TazUO/pull/910) ([bittiez](https://github.com/bittiez))

### Misc
* When built in Debug there is now an asset load time on the login scene ([bittiez](https://github.com/bittiez))
* Moved Cliloc load to load async, improving load times when starting the client - [P.R 899](https://github.com/PlayTazUO/TazUO/pull/899) ([bittiez](https://github.com/bittiez))
* Migrated circle of transparency and sound/music settings (master sound/music volume, footsteps, rain, combat music, background audio) from per-character profiles to global settings ([bittiez](https://github.com/bittiez))

## 5.22.15

### Legion
* Added `Highlight(hue)` to game objects, setting the hue and remembering the original so it can be restored with `Highlight(None)`; on mobiles it also recolors all equipped items - [P.R 881](https://github.com/PlayTazUO/TazUO/pull/881) ([bittiez](https://github.com/bittiez))
* Added `API.UpdateCooldown(name, maxValue, currentValue)`, `API.RestartCooldown(name)`, `API.DeleteCooldown(name)` and `API.CooldownExists(name)` to manage cooldown bars created with `API.CreateCooldownBar` ([bittiez](https://github.com/bittiez))

### Features
* Added Friend option to Select Nearest macro - ([bittiez](https://github.com/bittiez))
* Added tooltips to empty slots on paperdoll for what layer they are ([bittiez](https://github.com/bittiez))
* Added a screenshot on death option(enabled by default) - [P.R 857](https://github.com/PlayTazUO/TazUO/pull/857) ([bittiez](https://github.com/bittiez))
* Added a Randomize button to the character creation screen that picks random hair/facial hair styles and random colors (skin, shirt, pants, hair, beard) while keeping the selected race and gender ([bittiez](https://github.com/bittiez))
* Spell names, reagent names, and magic circle names now use server cliloc strings when available, falling back to the built-in English strings otherwise - [P.R 885](https://github.com/PlayTazUO/TazUO/pull/885) ([bittiez](https://github.com/bittiez))

### Fixes
* Fixed an `IO_SharingViolation_File` crash when running multiple TazUO clients against a shared `Data/language.*.ini`; language files are now opened with shared read/write access and rewritten atomically via a temp file so concurrent clients can read and merge them without collisions ([bittiez](https://github.com/bittiez))
* Fixed a NullReferenceException when toggling "Stay active" in the nameplate manager gump on shards whose gumpart is missing the radio button art; failed button construction is now handled gracefully instead of leaving a broken control behind ([bittiez](https://github.com/bittiez))
* Fixed empty chat input entries being saved to the message history - [P.R 900](https://github.com/PlayTazUO/TazUO/pull/900) ([bittiez](https://github.com/bittiez))
* Fixed a rare "The deque is empty" crash when processing mobile movement steps, caused by the steps deque being cleared concurrently while the main thread removed a step ([bittiez](https://github.com/bittiez))
* Minor UI bug fixes in modern paperdoll and myra windows ([bittiez](https://github.com/bittiez))
* MacroManager select next/previous/nearest with the Hostile scan type now skips anyone on the friends list - [P.R 880](https://github.com/PlayTazUO/TazUO/pull/880) ([bittiez](https://github.com/bittiez))
* Auto skinning now responds to any target cursor type instead of only neutral, so it works on servers that send a different target type for the skinning knife - [P.R 879](https://github.com/PlayTazUO/TazUO/pull/879) ([bittiez](https://github.com/bittiez))
* Fixed in-game screenshots showing the world viewport as partially transparent by forcing the saved image to be fully opaque - [P.R 870](https://github.com/PlayTazUO/TazUO/pull/870) ([bittiez](https://github.com/bittiez))
* Fix journal partially scrolled sometimes still scrolling up - [P.R 858](https://github.com/PlayTazUO/TazUO/pull/858) ([bittiez](https://github.com/bittiez))

### Misc
* Updated to latest FNA release ([bittiez](https://github.com/bittiez))
* Converted previous ResGumps language system into TazLang language.ini system ([bittiez](https://github.com/bittiez))
* Converted ResGeneral and ResErrorMessages into TazLang language.ini system ([bittiez](https://github.com/bittiez))

## 5.20.26

### Legion
* Added `API.ActiveSpells()`, `API.ActiveSpellNames()` and `API.IsSpellActive(spell)` so scripts can see which toggle spells/moves are currently active (the same ones the spell bar highlights) ([bittiez](https://github.com/bittiez))

### Features
* Option window font selectors are now searchable - [P.R 847](https://github.com/PlayTazUO/TazUO/pull/847) ([yuval-po](https://github.com/yuval-po))
* Counter bar slots can now trigger Dress or Undress for any dress-agent configuration belonging to the current character - [P.R 844](https://github.com/PlayTazUO/TazUO/pull/844) ([Nesci28](https://github.com/Nesci28))
* The Legion Script Manager window now remembers its size and position and restores them when reopened - [P.R 828](https://github.com/PlayTazUO/TazUO/pull/828) ([bittiez](https://github.com/bittiez))
* Added an optional candle flicker effect that makes lights gently ebb and flow (enabled by default, toggle under Video > Lighting) - [P.R 824](https://github.com/PlayTazUO/TazUO/pull/824) ([bittiez](https://github.com/bittiez))
* Added optional FSR shader to post processing effects - [P.R 821](https://github.com/PlayTazUO/TazUO/pull/821) ([bittiez](https://github.com/bittiez))
* Assistant Macros tab action selector is now searchable (Searchable Combobox support) - [P.R 823](https://github.com/PlayTazUO/TazUO/pull/823) ([yuval-po](https://github.com/yuval-po))
* Counter bar cells can now hold any spell bar action (spell, macro, weapon ability, script, or skill) in addition to item counters, with per-cell hotkeys (via the shared hotkey window), optional keybind labels, active-ability highlighting, and a hotkey-press flash - [P.R 812](https://github.com/PlayTazUO/TazUO/pull/812) ([bittiez](https://github.com/bittiez))

### Fixes
* Guard GameActions.Print against null world(Causing a rare crash when trying to send a message before game world is initialized) - [P.R 852](https://github.com/PlayTazUO/TazUO/pull/852) ([yuval-po](https://github.com/yuval-po))
* Address a concurrency issue causing a rare crash - [P.R 851](https://github.com/PlayTazUO/TazUO/pull/851) ([yuval-po](https://github.com/yuval-po))
* Fixed ScriptManagerWindow not restoring to the correct size - [P.R 847](https://github.com/PlayTazUO/TazUO/pull/847) ([yuval-po](https://github.com/yuval-po))
* Fixed the bandage agent monopolizing the shared action queue: heals still run through the queue, but the queued heal is now re-validated when it runs and only resets the global action cooldown on rounds where a bandage is actually applied - so no-op heal rounds (mobile recovered, still on the bandage timer, no bandage, etc.) no longer stall the player's own queued loot/move/equip actions - [P.R 846](https://github.com/PlayTazUO/TazUO/pull/846) ([bittiez](https://github.com/bittiez))
* Fixed text draw position bouncing with always show names enabled - [P.R 840](https://github.com/PlayTazUO/TazUO/pull/840) ([bittiez](https://github.com/bittiez))
* Fixed spell cast bar not drawing based on actual player position - [P.R 839](https://github.com/PlayTazUO/TazUO/pull/839) ([bittiez](https://github.com/bittiez))
* Fixed unexpected behaviour when clicking outside of an input field - [P.R 837](https://github.com/PlayTazUO/TazUO/pull/837) ([bittiez](https://github.com/bittiez))
* Fixed mobile names not being drawn at the edge of the screen for off-screen mobiles - [P.R 838](https://github.com/PlayTazUO/TazUO/pull/838) ([bittiez](https://github.com/bittiez))
* Added a suggested crash fix for "Bad uop file" errors, explaining that a `.uop` data file is corrupt, truncated, or mid-patch and how to resolve it - [P.R 841](https://github.com/PlayTazUO/TazUO/pull/841) ([bittiez](https://github.com/bittiez))
* Guarded the remaining LegionAPI/ApiUiGump methods that touched the game world, UI manager, or gump controls off the main thread, fixing a double-free malloc crash caused by Legion scripts racing with the main thread - [P.R 836](https://github.com/PlayTazUO/TazUO/pull/836) ([bittiez](https://github.com/bittiez))
* Fixed NullReferenceException in Chunk.Destroy when Node is null - [P.R 835](https://github.com/PlayTazUO/TazUO/pull/835) ([bittiez](https://github.com/bittiez))
* Fixed a client crash from oversized font sizes overflowing the font texture atlas ("Could not add rect to the newly created atlas") - [P.R 834](https://github.com/PlayTazUO/TazUO/pull/834) ([bittiez](https://github.com/bittiez))
* Better light handling for lights under ground - [P.R 825](https://github.com/PlayTazUO/TazUO/pull/825) ([bittiez](https://github.com/bittiez))
* Fixed NullReferenceException in PartyInviteGump when inviter name is null - [P.R 832](https://github.com/PlayTazUO/TazUO/pull/832) ([bittiez](https://github.com/bittiez))
* Fixed InvalidCastException in DelayedObjectClickManager.Update - [P.R 831](https://github.com/PlayTazUO/TazUO/pull/831) ([bittiez](https://github.com/bittiez))
* Removed the Camera Smoothing option; the camera now always stays locked on the player (the smoothing effect caused the camera to lag behind the player) - ([bittiez](https://github.com/bittiez))
* Hotkey input window doesn't loose keys when releasing them ([bittiez](https://github.com/bittiez))
* Fixed a journal crash (`InvalidOperation_EnumFailedVersion`) caused by a race while checking the top-most gump for inactive transparency - [P.R 822](https://github.com/PlayTazUO/TazUO/pull/822) ([bittiez](https://github.com/bittiez))
* Fixed several bandage agent bugs: a client crash from the retry timer touching game state off the main thread, a duplicate bandage in "check for buff" mode, a stuck bandaging buff that could disable healing, and the retry timer spinning indefinitely for un-healable targets - [P.R 826](https://github.com/PlayTazUO/TazUO/pull/826) ([bittiez](https://github.com/bittiez))
* Reworked the bandage agent to drive its heal retries from the game update loop instead of a background timer, removing the timer/thread-marshaling complexity and making healing more consistent - [P.R 829](https://github.com/PlayTazUO/TazUO/pull/829) ([bittiez](https://github.com/bittiez))

## V5.17.7

### Legion
* `SetTooltip(text)` and `SetEntityTooltip(serial)` now enable mouse input automatically so hover tooltips work without extra setup, and added a dedicated `SetAcceptMouseInput(enabled)` method to the base UI control - [P.R 811](https://github.com/PlayTazUO/TazUO/pull/811) ([bittiez](https://github.com/bittiez))
* Added `SetTooltip(text)`, `SetEntityTooltip(serial)` and `ClearTooltip()` to the base UI control so scripts can attach plain-text or entity-property tooltips to any control - [P.R 810](https://github.com/PlayTazUO/TazUO/pull/810) ([bittiez](https://github.com/bittiez))
* Added `API.ListRunningScripts()` and `API.IsScriptRunning(path)`, and switched `API.PlayScript`, `API.StopScript` and `API.ToggleScript` to match scripts by their path relative to the LegionScripts folder so scripts sharing a file name are no longer ambiguous - [P.R 809](https://github.com/PlayTazUO/TazUO/pull/809) ([bittiez](https://github.com/bittiez))
* Added a string-based `API.ContextMenu(serial, entry)` overload that selects a context menu entry by its text - [P.R 808](https://github.com/PlayTazUO/TazUO/pull/808) ([bittiez](https://github.com/bittiez))

### Features
* Added journal triggers for macros - [P.R 802](https://github.com/PlayTazUO/TazUO/pull/802) ([bittiez](https://github.com/bittiez))
* Added .bmp support to external images loader - [P.R 796](https://github.com/PlayTazUO/TazUO/pull/796) ([credzba](https://github.com/credzba))
* Added a grid container band system that groups items into configurable, color-coded sections (by item layer and/or graphic), with separate configurations for corpses, backpack, and other containers and a per-container opt-out - [P.R 795](https://github.com/PlayTazUO/TazUO/pull/795) ([bittiez](https://github.com/bittiez))
* Added a new reusable hotkey setting window, all hotkey assignment goes through this window now - [P.R 793](https://github.com/PlayTazUO/TazUO/pull/793) ([bittiez](https://github.com/bittiez))
* Replaced the old Myra window style with a new themed one. Thank you NewYears! - [P.R 774](https://github.com/PlayTazUO/TazUO/pull/774) ([bittiez](https://github.com/bittiez))

### Misc
* Changed grid highlight import/export to use the clipboard instead of the file browser - [P.R 806](https://github.com/PlayTazUO/TazUO/pull/806) ([bittiez](https://github.com/bittiez))
* Added a new PrivateSay macro option(Only you can see it) - [P.R 803](https://github.com/PlayTazUO/TazUO/pull/803) ([bittiez](https://github.com/bittiez))
* Pathfinding now re-plans when a house is loaded mid-walk and keeps a soft 1-tile buffer around houses so paths route around them better - [P.R 799](https://github.com/PlayTazUO/TazUO/pull/799) ([bittiez](https://github.com/bittiez))
* Migrate tooltip override saves to its own json file - [P.R 798](https://github.com/PlayTazUO/TazUO/pull/798) ([bittiez](https://github.com/bittiez))

### Fixes
* Prevent a Myra render NullReferenceException from crashing the client when a widget is detached from the desktop mid-render - [P.R 807](https://github.com/PlayTazUO/TazUO/pull/807) ([bittiez](https://github.com/bittiez))
* Load SQL profile settings before saved gumps are restored at login, so gumps use the correct setting values - [P.R 804](https://github.com/PlayTazUO/TazUO/pull/804) ([bittiez](https://github.com/bittiez))
* Restore default cooldown duration and hue - [P.R 802](https://github.com/PlayTazUO/TazUO/pull/802) ([bittiez](https://github.com/bittiez))
* Recover from a corrupt SQLite database instead of crashing at login; the bad file is quarantined and an empty database is recreated - [P.R 800](https://github.com/PlayTazUO/TazUO/pull/800) ([bittiez](https://github.com/bittiez))
* Fixed Myra windows not closing with right click - ([bittiez](https://github.com/bittiez))
* Fixed menu color that failed to get the new myrs colors - ([bittiez](https://github.com/bittiez))
* Fixed potential crashes with FSS text generation - ([bittiez](https://github.com/bittiez))
* Fixed an IndexOutOfRangeException crash when pressing Undo/Redo in a text box whose contents had been changed outside the undo system (e.g. set directly, refreshed by the server, or truncated by a max length); stale undo/redo history is now discarded instead of indexing past the end of the text - [P.R 805](https://github.com/PlayTazUO/TazUO/pull/805) ([bittiez](https://github.com/bittiez))

## V5.12.0

### Features
* Added support for in-game art using /i[0x0000] format in FSS text - [P.R 789](https://github.com/PlayTazUO/TazUO/pull/789) ([bittiez](https://github.com/bittiez))
* Added a "Sort by Layer" option to the grid container sort menu, ordering items by their equipment layer (graphic and hue as tiebreakers) - [P.R 785](https://github.com/PlayTazUO/TazUO/pull/785) ([bittiez](https://github.com/bittiez))
* Added an optional toggle (enabled by default) to ignore tooltip overrides for mobiles, so their raw tooltip text is shown instead of override-formatted text - [P.R 784](https://github.com/PlayTazUO/TazUO/pull/784) ([bittiez](https://github.com/bittiez))
* The grid container top/label section now accepts target cursors to select the container (bag) itself, matching how clicking an empty grid slot behaves - [P.R 781](https://github.com/PlayTazUO/TazUO/pull/781) ([bittiez](https://github.com/bittiez))
* Added named auto loot lists so you can quickly swap between multiple loot configurations; a "Loot Lists" selector with New/Rename/Delete controls was added to the Auto Loot agent, existing entries are migrated into a "Default" list, and at least one list is always kept - [P.R 766](https://github.com/PlayTazUO/TazUO/pull/766) ([bittiez](https://github.com/bittiez))
* Replaced the tooltip override configuration gump with a new Myra window, and added an optional per-rule custom tooltip border color (drawn as a thick border around the tooltip when the rule matches) - [P.R 768](https://github.com/PlayTazUO/TazUO/pull/768) ([bittiez](https://github.com/bittiez))
* Reworked the container options into a new General tab with a "Container Style" dropdown (Grid/Original) and a "Corpse Container Style" dropdown (Grid/Original/Old Grid Loot/Old Grid Loot + Container), replacing the old "Enable grid containers" toggle and "Original Style Grid Loot" setting; moved "Default container view" to the Grid tab and migrated existing preferences - [P.R 761](https://github.com/PlayTazUO/TazUO/pull/761) ([bittiez](https://github.com/bittiez))
* Added an option to only apply the trees-to-stumps replacement to trees within the circle of transparency radius, leaving farther trees at their normal appearance - [P.R 765](https://github.com/PlayTazUO/TazUO/pull/765) ([bittiez](https://github.com/bittiez))

### Misc
* language.ini is no longer versioned, it will be checked every run for correctness ([bittiez](https://github.com/bittiez))

### Fixes
* Fixed a crash when we fail to write text to a file - ([bittiez](https://github.com/bittiez))
* Fixed a crash where image resolver was not set in fonts - ([bittiez](https://github.com/bittiez))
* Changed macro hotkey input to not accept clicks, added Set button instead - [P.R 788](https://github.com/PlayTazUO/TazUO/pull/788) ([bittiez](https://github.com/bittiez))
* Fixed a failed macro load when the main key was not a valid entry - [P.R 787](https://github.com/PlayTazUO/TazUO/pull/787) ([bittiez](https://github.com/bittiez))
* Fixed an issue in which the Window Background Color setting was ignored - [P.R 778](https://github.com/PlayTazUO/TazUO/pull/778) ([yuval-po](https://github.com/yuval-po)) 
* Fixed an IO_SharingViolation IOException crash on startup when the default `vegetation.txt` (or `cave.txt`/`tree.txt`) filter file could not be written or read - e.g. a second client instance generating it at the same time, or a read-only/locked `Data/Client` folder; generating and reading these files is now best-effort and the tile filters fall back to in-memory defaults instead of crashing - [P.R 780](https://github.com/PlayTazUO/TazUO/pull/780) ([bittiez](https://github.com/bittiez))
* Fixed an "No supported FNA3D driver found!" InvalidOperationException crash on startup when FNA3D could not initialize any rendering backend (Direct3D 11, Vulkan, or OpenGL); a suggested crash fix now explains the cause and advises updating graphics drivers, avoiding remote-desktop/VM GPU limitations, or trying the `-force_driver 1`, `2`, or `3` launch args - [P.R 779](https://github.com/PlayTazUO/TazUO/pull/779) ([bittiez](https://github.com/bittiez))
* Fixed a TypeInitializationException crash on entering the world when the `Data/Client` directory was missing; the SeasonManager now creates the directory before writing the default `seasons.txt` and degrades gracefully (season graphics fall back to their originals) instead of crashing if the seasons file can't be loaded - [P.R 777](https://github.com/PlayTazUO/TazUO/pull/777) ([bittiez](https://github.com/bittiez))
* Fixed Ninjitsu toggle moves (e.g. Backstab, Ki Attack, Surprise Attack, Focus Attack, Death Strike) placed on the spell bar not turning red/highlighted when activated; the active-toggle state is now populated from the server packet regardless of whether a floating spell button is on screen, and spell-bar slots highlight to match - [P.R 775](https://github.com/PlayTazUO/TazUO/pull/775) ([bittiez](https://github.com/bittiez))
* Fixed a JsonException crash on startup when a configuration file (e.g. settings.json or a profile) was corrupt or malformed; the corrupt file is now backed up to a `.corrupt` file and default settings are used instead of crashing, and the user is notified in-world which file was affected - [P.R 773](https://github.com/PlayTazUO/TazUO/pull/773) ([bittiez](https://github.com/bittiez))
* Fixed a "SQLite Error 8: attempt to write a readonly database" crash on entering the world when the persistent vars database file was flagged read-only (e.g. by OneDrive/cloud-sync, antivirus, or restoring the Data folder from a backup); the read-only attribute is now cleared before opening any SQLite database - [P.R 772](https://github.com/PlayTazUO/TazUO/pull/772) ([bittiez](https://github.com/bittiez))
* Fixed a MissingMethodException crash on startup when launching with the `-zlib` argument against a mismatched/out-of-date ClassicUO.Utility.dll (e.g. after a partial update); the `-zlib` argument now falls back gracefully instead of crashing, and a suggested crash fix explains the file mismatch and points to enabling managed zlib from the Options menu or reinstalling - [P.R 771](https://github.com/PlayTazUO/TazUO/pull/771) ([bittiez](https://github.com/bittiez))
* Fixed an IndexOutOfRangeException crash in FontStashSharp caused by Legion script error handlers printing messages and building error windows on the script's background thread; those UI calls now run on the main thread so the shared, non-thread-safe font caches aren't corrupted - [P.R 770](https://github.com/PlayTazUO/TazUO/pull/770) ([bittiez](https://github.com/bittiez))
* Fixed missing mouse binding support for Assistant -> Macro hotkeys - [P.R 764](https://github.com/PlayTazUO/TazUO/pull/764) ([yuval-po](https://github.com/yuval-po))
* Localized Assistant -> Macro tab - [P.R 764](https://github.com/PlayTazUO/TazUO/pull/764) ([yuval-po](https://github.com/yuval-po))
* Fixed a NullReferenceException crash while drawing a tooltip when no profile was loaded (e.g. during login/logout transitions); the tooltip override builder now guards against a null override list and null profile instead of crashing the client - [P.R 769](https://github.com/PlayTazUO/TazUO/pull/769) ([bittiez](https://github.com/bittiez))
* Fixed tooltip overrides no longer applying to items shown in server-sent gumps (which aren't real world items, like vendor search results); the override now falls back to the item's OPL text instead of showing the raw tooltip - [P.R 767](https://github.com/PlayTazUO/TazUO/pull/767) ([bittiez](https://github.com/bittiez))
* Fixed a FormatException crash when loading a world map marker file that contained a malformed line; malformed lines are now logged and skipped instead of crashing the client, and a warning is shown in-game noting how many lines were skipped - [P.R 763](https://github.com/PlayTazUO/TazUO/pull/763) ([bittiez](https://github.com/bittiez))
* Fixed an IndexOutOfRangeException crash when the server sent a map change (ExtendedCommand 0x08) with an out-of-range map index while no map was loaded; the index is now clamped before the map is constructed - [P.R 762](https://github.com/PlayTazUO/TazUO/pull/762) ([bittiez](https://github.com/bittiez))

## V5.5.0

### Features
* Added a Gump Position Manager (More > Tools > Gump Positions) to permanently save server gump positions in a database, with per-gump save/center/identify actions, a "save all gumps automatically" option, and a list of saved positions to delete - [P.R 752](https://github.com/PlayTazUO/TazUO/pull/752) ([bittiez](https://github.com/bittiez))
* Added an option to strip the leading "<id>" prefix from chat usernames (e.g. "<36475858>username" -> "username") - [P.R 751](https://github.com/PlayTazUO/TazUO/pull/751) ([bittiez](https://github.com/bittiez))
* Added an option to draw overheads (names, health bars, overhead text) at a constant size regardless of the camera zoom - [P.R 730](https://github.com/PlayTazUO/TazUO/pull/730) ([bittiez](https://github.com/bittiez))

### Fixes
* Fixed the world map border being tied to the top-most state; the border now follows the lock state (hidden while locked, visible while unlocked) and the top-most/layer-order option has been removed - [P.R 757](https://github.com/PlayTazUO/TazUO/pull/757) ([bittiez](https://github.com/bittiez))
* Fixed a NullReferenceException crash in MapLoader.LoadMap when a map's statics index (staidx) file was missing/unavailable; the loader now skips the static lookup for that block instead of crashing on entering the world, and a suggested crash fix explains that the map data files may be missing, incomplete, or version-mismatched - [P.R 756](https://github.com/PlayTazUO/TazUO/pull/756) ([bittiez](https://github.com/bittiez))
* Fixed a NullReferenceException crash in StringHelper.GetPluralAdjustedString when an item's data name was null (e.g. while adding items to a container); it now guards against null/empty input - [P.R 755](https://github.com/PlayTazUO/TazUO/pull/755) ([bittiez](https://github.com/bittiez))
* Fixed an IndexOutOfRangeException crash in FontStashSharp caused by CustomToolTip building and measuring tooltip text on a background thread; the retry now runs on the main thread so the shared, non-thread-safe font caches aren't corrupted - [P.R 753](https://github.com/PlayTazUO/TazUO/pull/753) ([bittiez](https://github.com/bittiez))
* Fixed an ArgumentNullException crash in TrueTypeLoader.GetFont when called with a null or empty font name; it now falls back to the default embedded font - [P.R 750](https://github.com/PlayTazUO/TazUO/pull/750) ([bittiez](https://github.com/bittiez))
* Fixed a startup crash (IndexOutOfRangeException) in the animations loader when AnimationSequence.uop contained an out-of-range animation group index - [P.R 749](https://github.com/PlayTazUO/TazUO/pull/749) ([bittiez](https://github.com/bittiez))
* Fixed a crash when a Legion Python script was stopped at the exact moment it was displaying an error, caused by a thread interrupt surfacing while IronPython formatted the exception - [P.R 748](https://github.com/PlayTazUO/TazUO/pull/748) ([bittiez](https://github.com/bittiez))
* Fixed a crash when exporting grid highlight settings to an invalid or inaccessible file path; the client now shows an error message instead - [P.R 747](https://github.com/PlayTazUO/TazUO/pull/747) ([bittiez](https://github.com/bittiez))

### Misc
* Began migrating settings from profile.json to settings.db, this will take some time. - ([bittiez](https://github.com/bittiez))

## V5.4.0

### Features
* Rebuilt the grid highlight menu, per-rule property editor, and shared property-list config as Myra windows - [P.R 735](https://github.com/PlayTazUO/TazUO/pull/735) ([bittiez](https://github.com/bittiez))
* Added a corpse container style setting to grid containers, allowing corpses to open in Grid or Original style independently of the global "open new containers in the original view" option - [P.R 733](https://github.com/PlayTazUO/TazUO/pull/733) ([bittiez](https://github.com/bittiez))
* Added UI scaling support to both skill gumps (standard and advanced), sharing a single configurable scale setting - [P.R 722](https://github.com/PlayTazUO/TazUO/pull/722) ([bittiez](https://github.com/bittiez))
* Added options to show the heal/cure buttons on all health bars (except invulnerable notoriety) and on health bars of mobiles in the friends list - [P.R 726](https://github.com/PlayTazUO/TazUO/pull/726) ([bittiez](https://github.com/bittiez))
* Moved the Health Bars options tab from the Interface category to Gameplay > Mobiles - [P.R 714](https://github.com/PlayTazUO/TazUO/pull/714) ([bittiez](https://github.com/bittiez))
* Added an "Import Map File" option to the world map context menu (under Map Marker Options) that copies a selected .map/.csv/.xml file into the current server's marker directory and reloads markers - [P.R 710](https://github.com/PlayTazUO/TazUO/pull/710) ([bittiez](https://github.com/bittiez))
* Added a "Keep Existing" option to cooldown bars that preserves the running countdown instead of adding a new bar when the same rule triggers again; mutually exclusive with "Replace Existing" - [P.R 709](https://github.com/PlayTazUO/TazUO/pull/709) ([bittiez](https://github.com/bittiez))
* Added a "Pathfind to location" option to the world map context menu (below "Go to location") that walks the player to entered map/sextant coordinates - [P.R 699](https://github.com/PlayTazUO/TazUO/pull/699) ([bittiez](https://github.com/bittiez))
* Overhauled the options window with a new, modern UI (use command `old-options-window` to open legacy window) - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([yuval-po](https://github.com/yuval-po))
* Added reorder support to CoolDown Bars - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([yuval-po](https://github.com/yuval-po))
* Pet support for the bandage agent - [P.R 485](https://github.com/PlayTazUO/TazUO/pull/485) ([yuval-po](https://github.com/yuval-po))
* Allow dropping of items onto minimized grid containers - [P.R 487](https://github.com/PlayTazUO/TazUO/pull/487) ([yuval-po](https://github.com/yuval-po))
* Auto focus and enter to submit support added to prompt input window - [P.R 486](https://github.com/PlayTazUO/TazUO/pull/486) ([bittiez](https://github.com/bittiez))
* Add overhead message filter option - [P.R 494](https://github.com/PlayTazUO/TazUO/pull/494) ([bittiez](https://github.com/bittiez))
* Color picker gump now dynamically calculates page count based on loaded hues. Updated shader slightly for supporting hues past 3k. - [P.R 496](https://github.com/PlayTazUO/TazUO/pull/496) ([bittiez](https://github.com/bittiez))
* Add option to skip server select & reorganized login gump - [P.R 498](https://github.com/PlayTazUO/TazUO/pull/498) ([bittiez](https://github.com/bittiez))
* Opening an already open grid container will now unminimize it if minimized and bring it to the front - [P.R 502](https://github.com/PlayTazUO/TazUO/pull/502) ([bittiez](https://github.com/bittiez))
* Script manager and assistant windows now re-center when reopened via toolbar button instead of closing/reopening - [P.R 503](https://github.com/PlayTazUO/TazUO/pull/503) ([bittiez](https://github.com/bittiez))
* Swapped a few hard coded texts for their cliloc equivelent - [P.R 505](https://github.com/PlayTazUO/TazUO/pull/505) ([bittiez](https://github.com/bittiez))
* Auto loot corpse retry delay is now configurable in the Auto Loot agent UI (range 1000–600000ms, default 5000ms) - [P.R 508](https://github.com/PlayTazUO/TazUO/pull/508) ([bittiez](https://github.com/bittiez))
* Added a quick settings.json editor on the login gump - [P.R 510](https://github.com/PlayTazUO/TazUO/pull/510) ([bittiez](https://github.com/bittiez))
* Added an alternative character select screen - [P.R 513](https://github.com/PlayTazUO/TazUO/pull/513) ([bittiez](https://github.com/bittiez))
* Added a macro to set an organizer's source container via target - [P.R 516](https://github.com/PlayTazUO/TazUO/pull/516) ([bittiez](https://github.com/bittiez))
* Added new language system for easier futute translations - [P.R 519](https://github.com/PlayTazUO/TazUO/pull/519) ([bittiez](https://github.com/bittiez))
* Added an auto stat lock agent - [P.R 524](https://github.com/PlayTazUO/TazUO/pull/524) ([bittiez](https://github.com/bittiez))
* UI language selection on the login screen now applies immediately instead of requiring a restart - [P.R 526](https://github.com/PlayTazUO/TazUO/pull/526) ([bittiez](https://github.com/bittiez))
* Added loops to in-game macros - [P.R 519](https://github.com/PlayTazUO/TazUO/pull/519) ([DavideRei](https://github.com/DavideRei))
* ZIP file support for Legion Scripting - script libraries with custom PNG artwork can now be distributed and loaded as a single .zip file; scripts in gumps can display zip textures via `API.Gumps.LegionTextureControl` - [P.R 533](https://github.com/PlayTazUO/TazUO/pull/533) ([bittiez](https://github.com/bittiez))
* Added tuoassets.zip support to override embedded TUO graphics assets; a zip in the client directory overrides embedded assets and a zip in the UO directory takes highest priority for server-specific overrides; supports named embedded asset overrides and gump/art ID overrides matching the existing PNG system - [P.R 534](https://github.com/PlayTazUO/TazUO/pull/534) ([bittiez](https://github.com/bittiez))
* Add option to disable door opening while player is hidden - [P.R 535](https://github.com/PlayTazUO/TazUO/pull/535) ([bittiez](https://github.com/bittiez))
* Add option to disable system chat while the Resizable Journal is open - [P.R 541](https://github.com/PlayTazUO/TazUO/pull/541) ([bittiez](https://github.com/bittiez))
* Expanded the spell bar so slots can hold macros and weapon abilities in addition to spells - [P.R 543](https://github.com/PlayTazUO/TazUO/pull/543) ([bittiez](https://github.com/bittiez))
* Bandage agent now supports journal message triggers — configure messages (separated by `;`) that immediately allow re-bandaging when matched - [P.R 550](https://github.com/PlayTazUO/TazUO/pull/550) ([bittiez](https://github.com/bittiez))
* Create Tinkerer window with cliloc viewer - [P.R 549](https://github.com/PlayTazUO/TazUO/pull/549) ([bittiez](https://github.com/bittiez))
* Made pathfinding limits user-configurable (max nodes, search timeout, and retry attempts) in the Pathfinding options tab - [P.R 551](https://github.com/PlayTazUO/TazUO/pull/551) ([bittiez](https://github.com/bittiez))
* Added customizable nameplates with presets, sizing, health bar, background, font, and overlap options - [P.R 558](https://github.com/PlayTazUO/TazUO/pull/558) ([Nesci28](https://github.com/Nesci28))
* Add marker search to web map to hide non-matching markers - [P.R 565](https://github.com/PlayTazUO/TazUO/pull/565) ([bittiez](https://github.com/bittiez))
* Add toggle buy and sell agent macros - [P.R 566](https://github.com/PlayTazUO/TazUO/pull/566) ([bittiez](https://github.com/bittiez))
* Add Self Heal hotkey (hold-to-heal, Magery + Chivalry) - [P.R 567](https://github.com/PlayTazUO/TazUO/pull/567) ([eddo87](https://github.com/eddo87))
* Add highlight low contrast grid items option - [P.R 563](https://github.com/PlayTazUO/TazUO/pull/563) ([Nesci28](https://github.com/Nesci28))
* Add option to select and copy text in journal - [P.R 575](https://github.com/PlayTazUO/TazUO/pull/575) ([Nesci28](https://github.com/Nesci28))
* Add Script slot type to the Spell Bar - [P.R 568](https://github.com/PlayTazUO/TazUO/pull/568) ([eddo87](https://github.com/eddo87))
* Converted the Add/Edit User Marker world map window to a Myra window - [P.R 588](https://github.com/PlayTazUO/TazUO/pull/588) ([bittiez](https://github.com/bittiez))
* Journal filters now match partial messages (case-insensitive contains) instead of requiring exact matches - [P.R 593](https://github.com/PlayTazUO/TazUO/pull/593) ([bittiez](https://github.com/bittiez))
* Added a centralized hotkey system with a Hotkeys tab in the Assistant window for viewing, rebinding, and conflict-checking hotkeys (including macros), plus a global hotkey shutoff - [P.R 591](https://github.com/PlayTazUO/TazUO/pull/591) ([bittiez](https://github.com/bittiez))
* Added a world map context menu option to choose the double click action between toggling the lock state and toggling fullscreen - [P.R 602](https://github.com/PlayTazUO/TazUO/pull/602) ([bittiez](https://github.com/bittiez))
* Added a "Loot Hovered Item" macro that grabs whatever item the mouse is hovering over — grid containers, regular containers, paperdoll, modern paperdoll, items on the ground, and item nameplates - [P.R 603](https://github.com/PlayTazUO/TazUO/pull/603) ([bittiez](https://github.com/bittiez))
* Added a warning when more than 100 gumps of the same type are open at once - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([bittiez](https://github.com/bittiez))
* Add Skill slot type to the Spell Bar - [P.R 613](https://github.com/PlayTazUO/TazUO/pull/613) ([bittiez](https://github.com/bittiez))
* Added individual scaling support for the Status Gump - [P.R 614](https://github.com/PlayTazUO/TazUO/pull/614) ([bittiez](https://github.com/bittiez))
* Added a single scaling option for all server-created gumps - [P.R 615](https://github.com/PlayTazUO/TazUO/pull/615) ([bittiez](https://github.com/bittiez))
* Add option to disable the party-style health bar for party members - [P.R 620](https://github.com/PlayTazUO/TazUO/pull/620) ([bittiez](https://github.com/bittiez))
* Added a clear (X) button to the nameplate manager search field - [P.R 621](https://github.com/PlayTazUO/TazUO/pull/621) ([bittiez](https://github.com/bittiez))
* Added a scaling option for context menus - [P.R 623](https://github.com/PlayTazUO/TazUO/pull/623) ([bittiez](https://github.com/bittiez))
* Added marker icons to the web map, served from their source file on disk instead of streaming rendered textures, with a toggle to switch between icons and circles - [P.R 637](https://github.com/PlayTazUO/TazUO/pull/637) ([bittiez](https://github.com/bittiez))
* World map pathfinding now supports multi-segment routes — hold the append modifier (Shift by default, rebindable) while Ctrl right-clicking to chain a new path segment onto the current route (A→B→C) instead of restarting - [P.R 638](https://github.com/PlayTazUO/TazUO/pull/638) ([bittiez](https://github.com/bittiez))
* Added scrollable item list views under the trade gump showing each item's graphic, name, and stack amount, with one list per trade side - [P.R 649](https://github.com/PlayTazUO/TazUO/pull/649) ([bittiez](https://github.com/bittiez))
* Trade gump item lists now have a semi-transparent backing for legibility and scale with the rest of the gump - [P.R 661](https://github.com/PlayTazUO/TazUO/pull/661) ([bittiez](https://github.com/bittiez))
* Added a better weather atmospheric effect - [P.R 592](https://github.com/PlayTazUO/TazUO/pull/592) ([birdinforest](https://github.com/birdinforest))
* Added list view to grid containers - [P.R 626](github.com/PlayTazUO/TazUO/pull/626) ([Nesci28](https://github.com/Nesci28))
* World map font style now applies to both names and markers and moved to the main context menu; added a TTF Fonts menu to render names/markers with TrueType fonts and adjustable size - [P.R 655](https://github.com/PlayTazUO/TazUO/pull/655) ([bittiez](https://github.com/bittiez))
* Added a journal option to make the journal transparent (hide border, tabs, scroll bar, and background) after 3 seconds when it is not hovered and not the active window - [P.R 670](https://github.com/PlayTazUO/TazUO/pull/670) ([bittiez](https://github.com/bittiez))
* Rebuilt the world map Markers Manager as a Myra window with real tabs (full-path tooltips), map/zoom columns, editable map and zoom fields, and — on editable .usr/.csv files — checkbox bulk delete and bulk move of markers between files - [P.R 679](https://github.com/PlayTazUO/TazUO/pull/679) ([bittiez](https://github.com/bittiez))
* Converted the world map "Go to location" window to a Myra window with a clear button and live decoding that shows the resolved map coordinates (from map or sextant input) as you type - [P.R 682](https://github.com/PlayTazUO/TazUO/pull/682) ([bittiez](https://github.com/bittiez))
* Added a "Radar Map" entry to the top bar More menu that opens the radar/mini map - [P.R 686](https://github.com/PlayTazUO/TazUO/pull/686) ([bittiez](https://github.com/bittiez))
* Added a "Button Editor" button to the new options window's Macros tab, giving access to the macro button editor (label, scale, color, graphic) - [P.R 685](https://github.com/PlayTazUO/TazUO/pull/685) ([bittiez](https://github.com/bittiez))
* Added an option to hide the "Target: name" overhead message shown when a macro sets a target - [P.R 687](https://github.com/PlayTazUO/TazUO/pull/687) ([bittiez](https://github.com/bittiez))
* Added a "Borderless window (no title bar)" video option that removes the window border while keeping a normal windowed size, separate from fullscreen-borderless - [P.R 680](https://github.com/PlayTazUO/TazUO/pull/680) ([bittiez](https://github.com/bittiez))
* The Open macro type's gump list in the Macros tab is now sorted alphabetically and spaced after capitals for legibility, matching the main macro list - [P.R 688](https://github.com/PlayTazUO/TazUO/pull/688) ([bittiez](https://github.com/bittiez))
* Added a negative search field to the nameplate manager that hides matching nameplates (the opposite of search); both search fields now accept multiple terms separated by `;` - [P.R 691](https://github.com/PlayTazUO/TazUO/pull/691) ([bittiez](https://github.com/bittiez))
* Added auto skinning support — when a corpse is opened, a configured knife/dagger is automatically used on it through the action queue; includes enable and human-corpse toggles, an editable knife graphic list, and a "Target Skinning Weapon" button in the Auto Loot tab - [P.R 694](https://github.com/PlayTazUO/TazUO/pull/694) ([bittiez](https://github.com/bittiez))
* Nameplate search and negative search now save per nameplate profile — switching profiles and logging out/in restore each profile's filters, and both fields are editable in the nameplate profile editor - [P.R 695](https://github.com/PlayTazUO/TazUO/pull/695) ([bittiez](https://github.com/bittiez))
* Added new tazuo polls window - ([bittiez](https://github.com/bittiez))
* Added a goto location input to the web map (accepts raw map or sextant coordinates) that sets the player's Go-To location - [P.R 708](https://github.com/PlayTazUO/TazUO/pull/708) ([bittiez](https://github.com/bittiez))

### Fixes
* Fixed the unvoted Firebase polls login notification showing even after you had already voted, caused by reading the in-memory voted-polls list before its asynchronous settings load had finished; the check now reads the persisted value directly ([bittiez](https://github.com/bittiez))
* Fixed the nameplate overhead manager gump not resizing to fit all buttons and profile names, and now refreshes its buttons when a profile is renamed in the options window - [P.R 698](https://github.com/PlayTazUO/TazUO/pull/698) ([bittiez](https://github.com/bittiez))
* Fixed client crash ("pointer being freed was not allocated") when deleting map markers in the marker manager, caused by leaked marker list controls whose graphics textures were freed off the render thread by the GC finalizer - [P.R 678](https://github.com/PlayTazUO/TazUO/pull/678) ([bittiez](https://github.com/bittiez))
* Auto open doors no longer closes a door that is already open - [P.R 674](https://github.com/PlayTazUO/TazUO/pull/674) ([bittiez](https://github.com/bittiez))
* Added a Video > Misc option to reduce mobile feet clipping through walls (character depth slice step, default now minimizes clipping) - [P.R 666](https://github.com/PlayTazUO/TazUO/pull/666) ([bittiez](https://github.com/bittiez))
* Fixed simultaneous drag and resize occurring on resizable windows - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([yuval-po](https://github.com/yuval-po))
* Fixed reset/min/max size buttons in resizable windows not updating correctly or causing crashes - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([yuval-po](https://github.com/yuval-po))
* Fixed mouse clicks passing through Myra windows in certain cases - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([yuval-po](https://github.com/yuval-po))
* Render scale is now clamped to 0.1–1.75 to prevent crashes from out-of-range values - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([yuval-po](https://github.com/yuval-po))
* Fix rapid right-clicks interrupting character movement - [P.R 600](https://github.com/PlayTazUO/TazUO/pull/600) ([bittiez](https://github.com/bittiez))
* Fixed crash reading BWT-compressed UOP animations caused by returning a non-pooled buffer to the array pool - [P.R 532](https://github.com/PlayTazUO/TazUO/pull/532) ([bittiez](https://github.com/bittiez))
* Fixed WorldMap crash when a marker has a null/empty name - [P.R 530](https://github.com/PlayTazUO/TazUO/pull/530) ([bittiez](https://github.com/bittiez))
* Fixed reconnect getting stuck when the server is unavailable or restarting during a reconnect attempt - [P.R 517](https://github.com/PlayTazUO/TazUO/pull/517) ([bittiez](https://github.com/bittiez))
* Fix NullReferenceException in campfire character selection when a character has no appearance data - [P.R 515](https://github.com/PlayTazUO/TazUO/pull/515) ([bittiez](https://github.com/bittiez))
* Mouse wheel macros hijack scroll from shop gumps - [P.R 479](https://github.com/PlayTazUO/TazUO/pull/479) ([yuval-po](https://github.com/yuval-po))
* FindItems now properly returns the highest level container - [P.R 488](https://github.com/PlayTazUO/TazUO/pull/488) ([Jascen](https://github.com/Jascen))
* Grid container label missing updates - [P.R 487](https://github.com/PlayTazUO/TazUO/pull/487) ([yuval-po](https://github.com/yuval-po))
* Fixed server index from name - ([bittiez](https://github.com/bittiez))
* Fixed bulletin board crash - ([bittiez](https://github.com/bittiez))
* Added maximum depth recursion to legion py scripting to prevent stack overflow - ([bittiez](https://github.com/bittiez))
* Fixed tooltips going outside window bounds when scaled - ([bittiez](https://github.com/bittiez))
* Fixed logout gump not being centered when scaled - ([bittiez](https://github.com/bittiez))
* Back button now reaches the server select & username screens when 'Skip Server Select' is enabled, and added a `-skipserverselect` command-line arg - [P.R 512](https://github.com/PlayTazUO/TazUO/pull/512) ([bittiez](https://github.com/bittiez))
* Fixed an issue with Toggle Legion Script macro not reoping it - ([bittiez](https://github.com/bittiez))
* Fixed IndexOutOfRangeException when pressing the arrow button on the server selection screen - [P.R 520](https://github.com/PlayTazUO/TazUO/pull/520) ([bittiez](https://github.com/bittiez))
* Fixed server selection gump lingering behind the login screen when stepping back - [P.R 521](https://github.com/PlayTazUO/TazUO/pull/521) ([bittiez](https://github.com/bittiez))
* Setting reconnect time via launch args would not allow less than 1000(Reconnect time is in seconds, it should be 1) - ([bittiez](https://github.com/bittiez))
* Better long distance pathfinding - [P.R 454](https://github.com/PlayTazUO/TazUO/pull/454) [P.R 539](https://github.com/PlayTazUO/TazUO/pull/539) ([eddo87](https://github.com/eddo87))
* Fixed SDL GPU assertion ("Command buffer already submitted!") on macOS caused by unnecessary GPU texture readback in the web map server - [P.R 538](https://github.com/PlayTazUO/TazUO/pull/538) ([bittiez](https://github.com/bittiez))
* A few minor ui fixes where focus gained was not needed - ([bittiez](https://github.com/bittiez))
* Fix: spell bar hotkeys not firing when Scroll Lock is on - [P.R 548](https://github.com/PlayTazUO/TazUO/pull/549) ([eddo87](https://github.com/eddo87))
* Fixed UltimaLive block reloads leaving the reloaded map chunk untracked, so it could never be garbage collected and stayed loaded until relog - [P.R 556](https://github.com/PlayTazUO/TazUO/pull/556) ([bittiez](https://github.com/bittiez))
* Fix IsFlying flag reference and add missing CantWalkOrRun speed mode - [P.R 560](https://github.com/PlayTazUO/TazUO/pull/560) ([bittiez](https://github.com/bittiez))
* Fixed EndOfStreamException when loading world map marker icons (.cur/.ico) caused by reading the full pooled buffer instead of the actual stream length - [P.R 579](https://github.com/PlayTazUO/TazUO/pull/579) ([bittiez](https://github.com/bittiez))
* Fixed NullReferenceException in ArtLoader/MultiLoader when art or multi data files are missing, replacing the cryptic crash with a clear FileNotFoundException pointing at the UO data directory - [P.R 582](https://github.com/PlayTazUO/TazUO/pull/582) ([bittiez](https://github.com/bittiez))
* Missing required UO data files now show a clear error message naming the file and data directory instead of crashing with a crash report - [P.R 583](https://github.com/PlayTazUO/TazUO/pull/583) ([bittiez](https://github.com/bittiez))
* Show a clear, actionable message when graphics shaders fail to compile instead of crashing — points at outdated/unavailable OpenGL (Remote Desktop, a VM without 3D acceleration, or missing/outdated GPU drivers) and suggests updating drivers or switching renderer - [P.R 584](https://github.com/PlayTazUO/TazUO/pull/584) ([bittiez](https://github.com/bittiez))
* Add option disable gargoyle flying animation - ([Nesci28](https://github.com/Nesci28))
* Fixed NullReferenceException in ImprovedBuffGump when a buff icon's title cliloc is not found - [P.R 585](https://github.com/PlayTazUO/TazUO/pull/585) ([bittiez](https://github.com/bittiez))
* Fixed crash when creating a journal tab with a name that already exists - [P.R 589](https://github.com/PlayTazUO/TazUO/pull/589) ([bittiez](https://github.com/bittiez))
* Show a suggested fix for the "OpenGL 2.1 support is required!" graphics device error, advising users to update their drivers or try the `-force_driver 1`, `2`, or `3` launch args - [P.R 595](https://github.com/PlayTazUO/TazUO/pull/595) ([bittiez](https://github.com/bittiez))
* Pass the first click through to a Myra window so clicking a control on an unfocused window works in one click instead of requiring a focus click first - [P.R 604](https://github.com/PlayTazUO/TazUO/pull/604) ([bittiez](https://github.com/bittiez))
* Fixed percent-type "Show Mobiles HP" text drifting in a radius around the mobile based on zoom level instead of staying centered on top - [P.R 608](https://github.com/PlayTazUO/TazUO/pull/608) ([bittiez](https://github.com/bittiez))
* Fixed web map markers disappearing after changing facets - the live event stream is now kept alive across map changes so markers refresh correctly when recalling between facets - [P.R 619](https://github.com/PlayTazUO/TazUO/pull/619) ([bittiez](https://github.com/bittiez))
* Game cursor now uses a consistent style across all maps instead of changing on non-zero maps - [P.R 622](https://github.com/PlayTazUO/TazUO/pull/622) ([bittiez](https://github.com/bittiez))
* Fixed camera smoothly panning across the map on a teleport (dungeon entrance/exit, recall, gate) instead of snapping to the new location when Camera Smoothing is enabled - [P.R 633](https://github.com/PlayTazUO/TazUO/pull/633) ([bittiez](https://github.com/bittiez))
* Fixed the Show Target Indicator option not hiding the target bracket graphics while the new target system was enabled; the option now solely controls the brackets - [P.R #](https://github.com/PlayTazUO/TazUO/pull/#) ([bittiez](https://github.com/bittiez))
* Restored tooltips for mastery spell abilities that were dropped in the mastery spellbook rework - [P.R 635](https://github.com/PlayTazUO/TazUO/pull/635) ([bittiez](https://github.com/bittiez))
* Fixed context menus rendering outside the window bounds when global or context menu scaling was active, and fixed submenu arrows being clipped out of view at higher scales - [P.R 640](https://github.com/PlayTazUO/TazUO/pull/640) ([bittiez](https://github.com/bittiez))
* Retrieve Gumps now also brings Myra (iGui) windows such as the Script Manager back on screen, and accounts for game scale - [P.R 641](https://github.com/PlayTazUO/TazUO/pull/641) ([bittiez](https://github.com/bittiez))
* Fixed context menu submenus being unreachable when they open to the left (or upward) near the screen edge, where moving the mouse onto them closed the whole menu - [P.R 642](https://github.com/PlayTazUO/TazUO/pull/642) ([bittiez](https://github.com/bittiez))
* Fixed nested context menu submenus extending past the bottom of the window; the overflow guard now clamps against absolute screen coordinates and the live logical window height so it stays correct at any nesting depth and honors both context menu and game scaling - [P.R 646](https://github.com/PlayTazUO/TazUO/pull/646) ([bittiez](https://github.com/bittiez))
* Fixed OverflowException crash in MultiMapLoader when a DisplayMap packet supplies out-of-range or inverted map bounds; the pixel buffer allocation is now validated to guard against negative or overflowing dimensions - [P.R 658](https://github.com/PlayTazUO/TazUO/pull/658) ([bittiez](https://github.com/bittiez))
* Fixed client crash (IndexOutOfRangeException) from unpaired UTF-16 surrogates in journal/text; malformed text (e.g. a truncated emoji from the server) is now sanitized before measuring instead of crashing - [P.R 659](https://github.com/PlayTazUO/TazUO/pull/659) ([bittiez](https://github.com/bittiez))
* Show a suggested fix for the ArgumentOutOfRangeException from FetchDisplayAdapter, which happens when connected displays change at runtime (monitor unplugged/slept, dock or KVM switch, laptop lid) - [P.R 660](https://github.com/PlayTazUO/TazUO/pull/660) ([bittiez](https://github.com/bittiez))
* Fixed container overhead text (item names/speech) being pushed off screen instead of appearing above the item - grid containers now account for the scroll offset when scaled/scrolled, and legacy containers anchor the text over the item's actual slot instead of a stale click coordinate - [P.R 667](https://github.com/PlayTazUO/TazUO/pull/667) ([bittiez](https://github.com/bittiez))
* World map mobile dots are now colored by notoriety (matching the radar/minimap) instead of always being red - [P.R 684](https://github.com/PlayTazUO/TazUO/pull/684) ([bittiez](https://github.com/bittiez))
* Context menu submenus now stay open until the menu is closed, an item is clicked, or another submenu is opened, and remain fully clickable when they open above the parent menu instead of closing when the mouse moves toward them - [P.R 689](https://github.com/PlayTazUO/TazUO/pull/689) ([bittiez](https://github.com/bittiez))

### Legion
* Added ModernNineSliceGump.SetLegionTexture to go along with zip files and custom png's - Use your own png for a 9-slice texture - ([bittiez](https://github.com/bittiez))
* Fixed a legion bug where control/gump `.IsDisposed` was not reported correctly. - ([bittiez](https://github.com/bittiez))
* Added `API.GetClilocString(cliloc, englishOnly=False)` to retrieve cliloc strings from scripts - [P.R 546](https://github.com/PlayTazUO/TazUO/pull/546) ([bittiez](https://github.com/bittiez))
* Added `API.PlaySound(index)` to play a sound effect locally, `API.LastSpellIndex` to get the index of the last spell cast, and `API.LastSpellName` to get the name of the last spell cast - [P.R 561](https://github.com/PlayTazUO/TazUO/pull/561) ([bittiez](https://github.com/bittiez))
* Added the ability to bind a hotkey (keyboard, mouse, or controller) to a Legion script from the script manager to toggle it on/off - [P.R 609](https://github.com/PlayTazUO/TazUO/pull/609) ([bittiez](https://github.com/bittiez))
* Added an optional `API.OnStop(callback)` hook — when set, stopping a script is delayed until the callback is processed via `API.ProcessCallbacks` or a maximum of 5 seconds has elapsed - [P.R 652](https://github.com/PlayTazUO/TazUO/pull/652) ([bittiez](https://github.com/bittiez))

### Misc
* Remove tab completion and command history tracking - [P.R 489](https://github.com/PlayTazUO/TazUO/pull/489) ([Jascen](https://github.com/Jascen))
* Add option to toggle bandage agent from macros - [P.R 491](https://github.com/PlayTazUO/TazUO/pull/491) ([bittiez](https://github.com/bittiez))
* Refactored PromptPopupWindow into a reusable text prompt and replaced InputRequest with it - [P.R 509](https://github.com/PlayTazUO/TazUO/pull/509) ([bittiez](https://github.com/bittiez))
* Managed zlib is now a global setting, defaults to enabled on Linux and disabled on Windows/Mac, and the `-zlib` arg now persists the setting - [P.R 514](https://github.com/PlayTazUO/TazUO/pull/514) ([bittiez](https://github.com/bittiez))
* Add option to disable corpse retry in autoloot - [P.R 525](https://github.com/PlayTazUO/TazUO/pull/525) ([bittiez](https://github.com/bittiez))
* Corpse hueing from auto loot will now reapply when a corpse is removed and added back onto your screen - [P.R 557](https://github.com/PlayTazUO/TazUO/pull/557) ([bittiez](https://github.com/bittiez))
* Corpse hueing from auto loot will now reapply when a corpse is removed and added back onto your screen - [P.R 607](https://github.com/PlayTazUO/TazUO/pull/607) ([bittiez](https://github.com/bittiez))
* Moved cooldown bar rules to a dedicated `cooldownbars.json` in the profile folder (existing profiles are migrated automatically) and consolidated their configuration into the new options menu - [P.R 711](https://github.com/PlayTazUO/TazUO/pull/711) ([bittiez](https://github.com/bittiez))

---

## V5.2.0

### Features
* Automatic loading of system fonts - [P.R 444](https://github.com/PlayTazUO/TazUO/pull/444) ([yuval-po](https://github.com/yuval-po) & [bittiez](https://github.com/bittiez))
* Added Timer APIs to Legion - [P.R 457](https://github.com/PlayTazUO/TazUO/pull/457) ([yuval-po](https://github.com/yuval-po))

### Misc
* Added a few fixes to music filter system - ([bittiez](https://github.com/bittiez))
* Added option to set current macros as default for new characters - ([bittiez](https://github.com/bittiez))
* Added option to override all other character macros with current characters - ([bittiez](https://github.com/bittiez))
* Updated some default profile settings - ([bittiez](https://github.com/bittiez))
* * Lowered music volume defaults
* * Changed default auto follow distance to 1
* * Enabled ctrl scroll to zoom by default
* * Enabled spell format by default
* * Nameplates only show in warmode is now false
* * Increased overhead chat width to 400(Up from 200)
* * Disable dismount in warmode now on by default
* Updated TazUO User and Channel areas to not stretch the entire screen when full - ([bittiez](https://github.com/bittiez))
* Split stack gump now accepts spacebar in addition to enter to accept the amount - ([bittiez](https://github.com/bittiez))
* Removed anonymous metrics - ([bittiez](https://github.com/bittiez))
* Removed TazUO Chat - ([bittiez](https://github.com/bittiez))
* Running Scripts window can now effectivley make use of allocated space via wrapping -  [P.R 460](https://github.com/PlayTazUO/TazUO/pull/460) ([yuval-po](https://github.com/yuval-po))

### Fixes
* Fix for latest UO Publish causing a crash in animation loading - ([bittiez](https://github.com/bittiez))
* SOS Gump ID now supports entering id as both hex and int(0x0000, or 0000 directly) - ([bittiez](https://github.com/bittiez))
* Fixed a rare crash that could occur when receiving chat messages during login/logout - [P.R 455](https://github.com/PlayTazUO/TazUO/pull/455) ([yuval-po](https://github.com/yuval-po))
* Fixed a rare crash that could occur during login due to a concurrent gump modification - [P.R 456](https://github.com/PlayTazUO/TazUO/pull/456) ([yuval-po](https://github.com/yuval-po))
* Fixed a crash that occurred when clicking an empty `Combobox` - [P.R 451](https://github.com/PlayTazUO/TazUO/pull/451) ([yuval-po](https://github.com/yuval-po))
* Dramatically reduced memory footprint and load times for system fonts - [P.R 446](https://github.com/PlayTazUO/TazUO/pull/446) ([yuval-po](https://github.com/yuval-po))
* Eventine-specific paperdoll layer ordering - [P.R 458](https://github.com/PlayTazUO/TazUO/pull/458) ([yuval-po](https://github.com/yuval-po))
* Crash when using the Plugin API's UsePrimaryAbility/UseSecondaryAbility methods - [P.R 461](https://github.com/PlayTazUO/TazUO/pull/461) ([yuval-po](https://github.com/yuval-po))
* HTML control text dispalyed in GridLootGump name label in UO POL based servers - [P.R 462](https://github.com/PlayTazUO/TazUO/pull/462) ([yuval-po](https://github.com/yuval-po) & [bittiez](https://github.com/bittiez))
* Spell progress indicator never shows - [P.R 464](https://github.com/PlayTazUO/TazUO/pull/464) ([yuval-po](https://github.com/yuval-po))
* Allow deletion of individual pieces of house stairs - [P.R 466](https://github.com/PlayTazUO/TazUO/pull/466) ([yuval-po](https://github.com/yuval-po))
* Add missing Shirt and Kilt slot to paperdoll - [P.R 467](https://github.com/PlayTazUO/TazUO/pull/467) ([yuval-po](https://github.com/yuval-po))
* Two Modern Paperdoll issues (closure and context menus) - [P.R 468](https://github.com/PlayTazUO/TazUO/pull/468) ([yuval-po](https://github.com/yuval-po))
* Allow resetting of outline color via the SetOutlineColor API - [P.R 471](https://github.com/PlayTazUO/TazUO/pull/471) ([yuval-po](https://github.com/yuval-po))

---

## V5.1.0

### Assistant
* Expanded sound filter to show last 5 sounds, and sound names to make them easier to identify - ([bittiez](https://github.com/bittiez))
* Added music filter similar to sound filter - ([bittiez](https://github.com/bittiez))

### Fixes
* Fix accidentally broken game viewport - ([bittiez](https://github.com/bittiez))

---

## V5.0.0

### Breaking Changes

* Python API classes (`Py___`) renamed to `Api___` or `ApiUi___`
* All `IronPython` types/classes in `LegionAPI` were replaced with standard C# constructs
* Return type for `API.LastTargetPos` changed from `Vector3Int` to `ApiPoint3D`
* `API.Events` signature changes
* `PyOnItemCreated` renamed to `OnItemCreated` and now sends an `ApiItem` as an argument
* `OnItemUpdated` event now sends an `ApiItem` as an argument
* `PyOnBuffAdded` renamed to `OnBuffAdded`
* `PyOnBuffRemoved` renamed to `OnBuffRemoved`
* `Buff` renamed to `ApiBuff` (Affects `OnBuffAdded` & `OnBuffRemoved`)


### Features

* Began replacing Assistant(ImGui) with a new UI (Myra) - ([bittiez](https://github.com/bittiez))
* Added support for *C#* scripting - [P.R 369](https://github.com/PlayTazUO/TazUO/pull/369) ([bittiez](https://github.com/bittiez) & [yuval-po](https://github.com/yuval-po))
* Added an `Open Location` to the script manager window- [P.R 369](https://github.com/PlayTazUO/TazUO/pull/369) ([yuval-po](https://github.com/yuval-po))
* Added built-in IRC support and channel - [P.R 366](https://github.com/PlayTazUO/TazUO/pull/366) ([bittiez](https://github.com/bittiez))
* Added Auto-Loot priority tiers (High/Normal/Low) - [P.R 363](https://github.com/PlayTazUO/TazUO/pull/363) ([crameep](https://github.com/crameep))
* Added `ToggleAutoLoot` macro to quickly enable/disable autolooting - ([bittiez](https://github.com/bittiez))
* Added a server prompt UI for when servers request input(like naming a rune) - ([bittiez](https://github.com/bittiez))

### API

* Added *Sound* APIs to for `Legion Scripting` - [P.R 362](https://github.com/PlayTazUO/TazUO/pull/362) ([fpw](https://github.com/fpw))
* Added `API.PickUpToCursor`, `API.DropFromCursor` and `API.GetHeldItem` - ([bittiez](https://github.com/bittiez))
* Added `IsHidden`, `IsGargoyle`, `IsMounted`, `IsDrivingBoat`, and `IsRunning` to `ApiMobile` - ([bittiez](https://github.com/bittiez))
* Added `API.ScriptName` and `API.ScriptPath` - ([bittiez](https://github.com/bittiez))
* Added missing API documentation types - [P.R 369](https://github.com/PlayTazUO/TazUO/pull/369), [P.R 370](https://github.com/PlayTazUO/TazUO/pull/370), [P.R 371](https://github.com/PlayTazUO/TazUO/pull/371) ([yuval-po](https://github.com/yuval-po))
* Added `API.GetPartyLeader()` - ([bittiez](https://github.com/bittiez))
* Added optional entries tuple to `ReplyGump` - ([bittiez](https://github.com/bittiez))
* Fixed QueueMoveItem* methods defaulting to 1 item from the stack instead of the entire stack - ([bittiez](https://github.com/bittiez))
* Added `ApiItem.OnGround` to see if an item is on the ground or not - ([bittiez](https://github.com/bittiez))
* Generate py builtins file when updating API to negate the need for import API - ([bittiez](https://github.com/bittiez))
* `ApiGameObject` position(X, Y, Z) are now pulled directly to reflect live changes - ([bittiez](https://github.com/bittiez))
* Incorporate cancellation token to avoid continueing to process api calls after a script has stopped - ([bittiez](https://github.com/bittiez))
* Added `API.DressItems` to use the dress agent from scripts - ([fspy](https://github.com/fspy))
* Fix IronPython type mismatch crash when passing serial lists to API - ([fspy](https://github.com/fspy))
* Added ApiMobile.Direction to see the direction a mob is facing - ([bittiez](https://github.com/bittiez))

### Assistant

* Added a *Skill Management* tab to the *Legion Assistant* - [P.R 359](https://github.com/PlayTazUO/TazUO/pull/359) ([crameep](https://github.com/crameep))
* Organizer tab now shows graphic when hovering over the graphic art - ([bittiez](https://github.com/bittiez))
* Added Mobile outline option - Highlighting mobiles by notoriety - ([bittiez](https://github.com/bittiez))
* Added TazUO chat (Top menu -> More -> TazUO Chat) - ([bittiez](https://github.com/bittiez))
* ItemDatabase search now defaults to not only "this character" - ([bittiez](https://github.com/bittiez))
* Allow bandage agent threshold to range from 1-99(Previously 10-95) - ([bittiez](https://github.com/bittiez))
* Add adjustment for pathfinding max z level difference - ([bittiez](https://github.com/bittiez))
* Auto sell now has Add from container and Clear all buttons - ([bittiez](https://github.com/bittiez))
* Allow setting custom item names via the item database - ([bittiez](https://github.com/bittiez))
* Added an option to auto bandage ally's in bandage manager - ([bittiez](https://github.com/bittiez))
* UI styling overhaul of new Myra windows - ([fspy](https://github.com/fspy))
* Auto loot now allows reordering and renaming when using -1 for any graphic - ([bittiez](https://github.com/bittiez))
* Buy agent now has an option to include sub containers in item counts - ([bittiez](https://github.com/bittiez))

### Fixes

* Fixed empty ability name on active ability when calling `CurrentAbilityNames` - [P.R 373](https://github.com/PlayTazUO/TazUO/pull/373) ([yuval-po](https://github.com/yuval-po))
* Fixed automatic corpse opening when too far away - [P.R 371](https://github.com/PlayTazUO/TazUO/pull/371) ([yuval-po](https://github.com/yuval-po))
* Fixed a reliability issue with `API.OnHotKey` - [P.R 365](https://github.com/PlayTazUO/TazUO/pull/365) ([fpw](https://github.com/fpw))
* Fixed healthbar collector occasionally becoming unresponsive to targeting/clicks - ([bittiez](https://github.com/bittiez))
* Fixed a rare crash when removing messages from system chat - ([bittiez](https://github.com/bittiez))
* Fixed a crash with invalid macros on creation - ([bittiez](https://github.com/bittiez))
* Fixed a race condition crash when attacking a mobile during logout - ([bittiez](https://github.com/bittiez))
* Added a few missing keys to imgui assistant hotkey listener - ([bittiez](https://github.com/bittiez))
* Fixed a crash when resetting map cache before folder exists - ([bittiez](https://github.com/bittiez))
* Fixed a bug in housing customization that places two tiles - ([bittiez](https://github.com/bittiez))
* Fix improved buff bar creeping up the screen on logins when logging out with buffs active - ([bittiez](https://github.com/bittiez))
* Fix vendor nameplates closing when auto sell agent sell something - ([bittiez](https://github.com/bittiez))
* Fix cursor alignment when using a char offset - ([bittiez](https://github.com/bittiez))
* Various bug fixes from CUO
* Bulletin board now only shows 9 messages instead of 11
* Fixes for Hide Hud feature(ImGui -> Myra) - ([bittiez](https://github.com/bittiez))
* Fix a crash when handling io input while loading the game - ([bittiez](https://github.com/bittiez))
* Fix for double clicks accidentally registering as two single clicks sometimes - ([bittiez](https://github.com/bittiez))
* Make renderedtext pool thread safe to prevent rare crashes where the returned value is null - ([bittiez](https://github.com/bittiez)) 
* Fix autoloot regex json export to support special characters - ([bittiez](https://github.com/bittiez))
* Fix drag select positioning when zooming in or out - ([bittiez](https://github.com/bittiez))
* Fixed quest arrow positioning - ([bittiez](https://github.com/bittiez))
* Fixed the occasional X button stuck after logging in - ([bittiez](https://github.com/bittiez))
* Fixed a crash when a server side gump fails to render text - ([bittiez](https://github.com/bittiez))


### Misc

* A `CHANGELOG.md` was added to the repository - ([bittiez](https://github.com/bittiez))
* `ApiUiNineSliceGump` `OnResize` de-bouncer - [P.R 369](https://github.com/PlayTazUO/TazUO/pull/369) ([yuval-po](https://github.com/yuval-po))
* Removed *Discord* integration - ([bittiez](https://github.com/bittiez))
* Updated PSL browser UI and backend - ([bittiez](https://github.com/bittiez))
* Move automatic py doc gen to tool usage - ([bittiez](https://github.com/bittiez))
* Added ibm-plex font to embedded fonts - ([bittiez](https://github.com/bittiez))
* Cleaned up a bunch of compile-time warnings - ([bittiez](https://github.com/bittiez))
* Only send metrics login once per session(Swapping chars won't count as additional logins) - ([bittiez](https://github.com/bittiez))
* Changed mobile movement to use packet receive time to determine mobile speed instead of fixed values - ([bittiez](https://github.com/bittiez))
* Added a voice to text option via Vosk - ([bittiez](https://github.com/bittiez))
* Added an option(enabled by default) to single click mobiles to set them as last target - ([bittiez](https://github.com/bittiez))
* Added a set last target macro - ([bittiez](https://github.com/bittiez))
* Added a toggle auto walk macro - ([bittiez](https://github.com/bittiez))
* Added optional quest arrow to tmap and sos bottles - ([bittiez](https://github.com/bittiez))
* Disabled automatic viewport resizing - ([bittiez](https://github.com/bittiez))
* Improved map loading performance thanks to @mandlar's research - ([bittiez](https://github.com/bittiez))
* Update in-game version history gump - ([bittiez](https://github.com/bittiez))

---
