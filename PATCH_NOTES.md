# Frosty Toolsuite patch notes

Notes for three Frosty programs, each with its own version numbers, newest first:

1. [Frosty by dduttonnc](#1-frosty-by-dduttonnc): v1.7.7.2, v1.7.7.1, v1.7.6, v1.7.5, v1.7.4, v1.7.3, v1.7.2, v1.7.1, v1.7 and v1.0.6.4-dai.1
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

Frosty by dduttonnc is built on J-Lyt's Frosty, which is built on the original Frosty Toolsuite. The short version is in [QUICK_NOTES.md](QUICK_NOTES.md), and the full detail behind each change is in [docs/CHANGELOG.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/docs/CHANGELOG.md) on GitHub.

# 1. Frosty by dduttonnc

One Frosty Mod Manager for Dragon Age: Inquisition (DAI), Dragon Age: The Veilguard (DAV) and Mass Effect: Andromeda (MEA), also tested with Dead Space (2023), Star Wars Battlefront II (SWBF2) and Mirror's Edge Catalyst. https://github.com/dduttonnc/FrostyToolsuite

Not released yet
--------
DAI: ModData is rebuilt once on the next launch, nothing to delete. The Editor now uses the settings saved in the Mod Manager for everything the two share.

Improvements:
- DAI: outfit mods made with Frosty Editor that cast long, stretched shadows from flaps and other loose parts are repaired while applying mods. The mod files aren't changed. The log says how many were repaired, and the ModData Build Log lists them by mod. Turn off the new 'Repair Stretched Shadows' option (Options > Dragon Age Inquisition, or 'Repair shadows' on the Load Profile window) to apply them as they are
- Editor: Options now has the Mod Manager's Launch, Mods & ModData, Logging, Interface, Performance and Updates settings, and they are shared. Change one in either program and both use it
- Editor: the game pages (Dragon Age Inquisition, Dead Space, Mirror's Edge Catalyst) and the Launch Platform and DatapathFix settings are shared with the Mod Manager the same way
- Editor: follows the Theme option. Changing the theme in the Mod Manager or the Editor changes both, right away when both are open
- Editor: launching the game uses the Command Line Arguments option, like the Mod Manager
- Editor: Diagnostic Logging and Automatic Log Cleanup work in the Editor too, with a Logs folder next to its exe
- Editor: turn off the new 'Share Settings With Mod Manager' option (Options > Editor) to give the Editor its own settings again
- Editor: on the Light and Frosty themes the small white icons are drawn dark so they can be seen
- Editor (DAI): imported outfit meshes no longer cast long stretched shadows in game. The shadow is split on import so no piece has more than 63 bones
- Editor (DAI) for modders: leave 'Single Depth Section' unticked (the default) in the import window to get the split. Tick it for the old one piece shadow
- Editor (DAI): the log warns when a piece of the mesh or its shadow still has more than 63 bones. If it does, use fewer bones or more materials
- Editor (DAI): a mesh exported by the Editor can be imported straight back (was 'Mesh must be exported with at least one UV channel')
- Editor: the mesh import window shows a short description of the setting you click
- Editor: projects made with the 1.0.6.x Editor that have meshes or textures in them can be opened. They loaded wrong or not at all before
- Editor: a project that can't be read stops with an error in the log and a blank project, it no longer loads forever
- Editor (DAI): textures in mods exported from the Editor, or launched from it, were black with rainbow patches in game. Fixed

v1.7.7.2 - 2026.12.01.1
--------
Small update. Frosty no longer stays running hidden after a desktop shortcut launch, which blocked Delete Cache and other tools. If a hidden copy from 1.7.7.1 is still running, this version asks to end it when it starts. No need to delete Caches or ModData after updating.

Improvements:
- New 'Post Launch Behavior' option (Options > Launch) picks what Frosty does after it launches a game: Minimize (default, same as before), Do Nothing, Terminate or Minimize to System Tray. Desktop shortcuts aren't affected
- Terminate closes Frosty once the game is launched. If Launch Platform, Diagnostic Logging or Dead Space still need Frosty, it stays hidden and closes after the game does
- Minimize to System Tray hides Frosty to an icon by the clock. Double-click the icon to bring Frosty back, or right-click it for Restore, Launch and Exit
- The description at the bottom of the Options window shows what the picked Post Launch Behavior choice does
- Only one Frosty Mod Manager runs at a time now. Starting a second one asks whether to end the one already running. Desktop shortcuts still launch while Frosty is open. Turn off the new 'Single Instance' option (Options > Interface) to run several at once

Bug Fixes:
- Desktop shortcuts: Frosty now closes once the game is launched instead of staying in the background. With Launch Platform, Diagnostic Logging or Dead Space it closes after the game does
- Delete Cache asks to close the game first when it's running, instead of asking to close another Mod Manager window that isn't on screen
- The spinner on the loading and progress windows stops when its window closes. It used to keep running unseen while Frosty was open, which slowly raised Frosty's memory use while idle

v1.7.7.1 - 2026.11.30.1
--------
1.7.7 was taken down to fix a critical Dead Space issue. This version replaces it and has everything from 1.7.7. Dead Space and DAV: ModData is rebuilt once on the next launch, nothing to delete. Log files older than 14 days are now deleted by default (turn off Automatic Log Cleanup in Options > Logging to keep them). Mirror's Edge Catalyst: the game starts again with EA's servers shut down. Click OK on the server warning. NFS Unbound: if you applied mods with an older build, run Repair in the EA app, then delete the game's ModData folder. Dead Space: if you used another Frosty version for it before, Frosty offers to clean up after it when the game loads.

Improvements:
- Dead Space: when the game loads, Frosty offers to move files other Frosty versions left in the game folder (dpapi.dll, an ASI loader set to load ModData) to a backup folder, so a normal Steam launch is unmodded again. If the game files still have another version's mods in them, it explains how to repair the game, then rebuilds its cache and ModData. Can be turned off in Options > Dead Space (EA app untested)
- Mirror's Edge Catalyst: the game gets past the server warning at start again. Frosty puts xpawelsky's offline fix in the game folder on launch, and it stays there so the EA app can start the game too. Can be turned off in Options > Mirror's Edge Catalyst (EA app only, Steam untested)
- Mirror's Edge Catalyst: no more "hasn't been tested" message when picking it in the Mod Manager, and it's listed with the tested games
- NFS Unbound: SDK updated for the current game version, and the SDK generator also tries the search patterns from the original Frosty 1.0.7
- NFS Unbound: mods that change initfs files now apply
- NFS Unbound: the game's shader cache is linked into ModData
- NFS Unbound: no more "hasn't been tested" message when picking it in the Mod Manager, and it's listed with the tested games
- New Tools > Create Desktop Shortcut puts a shortcut on the desktop that starts the game with the selected pack, like Quick Launch. If ModData needs building, the Mod Manager opens first and builds it
- New Create Desktop Shortcut button next to Advanced does the same. Can be hidden in Options > Interface
- Dead Space: ModData is no longer rebuilt on every launch. After a game update it's rebuilt from scratch
- Dead Space: screenshots, presets and other files add-ons save are moved to the game folder, so deleting ModData no longer loses them (delete them there). Can be turned off in Options > Dead Space (tested on Steam, EA app untested)
- Dead Space: add-ons in the game folder (ReShade, OptiScaler, ASI loader) now work when launching from Frosty and survive deleting ModData. Can be turned off in Options > Dead Space (tested on Steam, EA app untested)
- Dead Space: no more "hasn't been tested" message when picking it in the Mod Manager, and it's listed with the tested games
- Selecting a mod in the Applied Mods tab shows its description in a resizable panel under the list, with a Full Details button for the Description tab
- Hovering a mod in the Available Mods or Applied Mods list shows a tooltip with the start of its description. New 'Mod Description Tooltips' option (Options > Interface), on by default
- The Options window can be resized in the Mod Manager and Editor and opens at its last size. Its description panel can be resized too and keeps its height
- Discord links are back in the About window and the Editor's start page, for this version (1.7+) and for the original Frosty. The Veilguard modding server link stays hidden
- Diagnostic Logging now also checks ModData's links, the files Frosty rewrote and antivirus/Windows settings before launch, and logs the crashing module, loaded DLLs and crash dumps after a crash
- SWBF2: the DifficultyWeaponTableData plugin is back, so weapon table mods apply again. Replace an old DifficultyWeaponTableDataPlugin.dll from 1.0.6.3 with the new one (limited testing, EA app only, Steam/Epic untested)
- Plugins made for Frosty 1.0.6.x load again (some may still fail). For SWBF2, copy Mophead's Swbf2 Gameplay Merger (Swbf2MergerPlugin.dll) from the old Frosty's Plugins folder (limited testing, EA app only, Steam/Epic untested)
- SWBF2: applying mods that change large bundles (menu and frontend mods) is much faster (about 2 s instead of 50 s). Battlefield V and Star Wars: Squadrons get it too (untested)
- Diagnostic Logging breaks down the 'Applying Handlers' step per plugin handler (time taken and slowest resource). The log also times 'Writing Manifest' now, even with Diagnostic Logging off
- DAI, MEA and SWBF2 (and other games with the same ebx writer): 'Applying Handlers' is much faster with big plugin merges (64 s down to about 1.5 s), and so is saving in the Editor
- SWBF2: the Mod Manager no longer asks 'Untested Profile' when the game is picked. The Editor still does (editing SWBF2 is untested)
- Every game now gets the cache window's loading list and progress bar (Detailed view), including SWBF2 and MEA. Other games that load the same way are untested. It says 'Saving cache' while writing
- SWBF2 and MEA: the cache build now uses the CPU Threads and CPU Priority options (only a little faster). Cache files are unchanged, so nothing is rebuilt
- The Load Profile window lists games by name, platform and folder, sortable and resizable. For the old icons-only look, pick Simple in its View dropdown or in the new 'Load Profile View' option (Options > Interface)
- New Build/Rebuild ModData button next to Launch builds the pack's ModData without starting the game. If it's already up to date, it offers to rebuild it
- New Advanced button next to Launch to rebuild, open or delete the pack's ModData, and to delete the cache for this game or all games (Frosty then restarts into the same game). Every delete asks first. Also in Tools > Advanced, where Manage ModData is now too. To hide both buttons, turn off 'Build and Advanced Buttons' (Options > Interface)
- The detailed changelog (docs\CHANGELOG.md) is no longer in the download. It's still on GitHub, linked at the top of PATCH_NOTES.md
- The Options window has an Apply button next to Save that saves without closing it
- The Load Profile window has a new Quick Launch button that starts the selected game with its mods without opening the Mod Manager. If ModData needs building first, the Mod Manager opens and launches when it's done. With 0 mods it asks first
- The Load Profile window has a new Open Folder button that opens the selected game's folder
- Quick Launch on the Load Profile window offers to end a game that is still running before it launches another one, because the EA app signs you out when two run at once
- Dragon Age Inquisition has its save patch dropdown from Options on the Load Profile window too, so the patch can be picked before using Quick Launch
- The Load Profile window's Select button is now called Load
- The Load Profile window has a CPU Threads dropdown next to Sort, the same setting as in Options, so it can be changed before the cache is built
- CPU Threads now defaults to all of the CPU's threads instead of leaving two free. A number you already saved in Options is kept
- Long lines in the Log tab wrap to the width of the panel. To go back to one line per entry, turn off 'Wrap Log Text' (Options > Interface)
- The DAI save patch question at launch has a Cancel button and a 'Don't ask again' checkbox
- The cache window and the mod apply window keep one height in the Detailed view instead of growing and shrinking while they work
- DAI: building the cache is about 3 times faster (about 13 s instead of 38 s). The cache files come out the same, nothing to delete
- The log now shows how long loading the game data took. After a cache build it also lists where the time went, for every game. Copy those lines into a report if a cache build is slow
- The log is now always saved to the Logs folder as a Log file with the date and time, one each time Frosty starts. Automatic Log Cleanup (Options > Logging) deletes old ones
- Automatic Log Cleanup is now on by default and deletes Frosty's log files older than 14 days (was off, 30 days). Turn it off in Options > Logging to keep every file. A choice you already saved in Options is kept
- New Tools > Open Log Folder opens the Logs folder with the current log selected

Bug Fixes:
- Dead Space: other Frosty versions' files and their DSBackup folder are no longer linked into ModData, and ones already linked are removed
- ModData is no longer rebuilt on every launch for games with no Update folder, like Mirror's Edge Catalyst
- NFS Unbound: applying mods no longer overwrites some of the game's own files, which made the game lock up. ModData is rebuilt once on the next launch (EA app only, Steam/Epic untested)
- Frosty no longer writes new mod files through a ModData link into the game folder
- Half-made ModData (Frosty closed or crashed at the admin prompt) is repaired on the next launch. ModData an older version left half-made, or broken by a game folder move, is rebuilt once
- Saying No to the second admin prompt while applying mods now asks again, like the first one, instead of leaving ModData incomplete
- A mod with a damaged icon or screenshot now loads without that picture instead of missing from the list, and installing one no longer closes the Mod Manager
- Scan in the Load Profile window also finds games in Steam libraries and the Epic Games launcher (Epic untested). An unreadable folder or registry key no longer stops it or greys it out
- For packs with spaces in the name, the Dex tab, Open Mods Folder and Delete Pack use the same ModData folder as the launch, and deleting one removes its ModData
- A pack with a blank name no longer closes the Mod Manager at launch, and deleting it no longer deletes every pack's ModData
- A pack with / or \ in its name gets a ModData folder without them, so it's built again once. Delete the old folder in Tools > Manage ModData
- Pack names: 'Default ' with a space at the end no longer makes a second Default pack, renaming to a taken name no longer closes the Mod Manager, and an import with a taken name becomes 'Name (2)'
- Message fixes: the 'One ore more' typo, Mod Manager messages titled 'Frosty Editor', the link error now mentions Alternate SymLink Method, and a clearer Terminate Stuck Game description
- Diagnostic Logging files no longer show 0 bytes until Frosty is closed. Log files can be opened or copied while Frosty is running
- Closing the DAI save patch question with the X no longer launches the game. It now cancels the launch
- Dead Space: Frosty no longer asks to rebuild the SDK. It now comes with one for the current game version (made from the Steam copy, EA app untested)
- Dead Space: applying mods now writes them into ModData (before, the game stayed unchanged). ModData is rebuilt once. Based on HarGabt's Frosty 1.0.7 fork (github.com/HarGabt/FrostyToolsuite)
- Dead Space: mods now load in game. Frosty starts the game from ModData (no loader DLL in the game folder), and starting it from Steam as usual stays unmodded (tested on Steam, EA app untested)
- Rebuilding ModData from an older layout no longer deletes the game's archive files through a link (seen with Dead Space ModData from 1.7.6). Linked folders are left alone
- Editor, DAI, MEA and other older games: saved projects open with their edits again, including projects from Frosty 1.0.6.3
- Editor, SWBF2: projects saved with Frosty 1.0.6.3 open again
- DAI, MEA and SWBF2: the last value in some lists is no longer zeroed when the Editor saves or exports, or when a plugin like the Gameplay Merger merges mods
- Cancelling a launch no longer deletes ModData that was already finished or not changed yet
- Options: a setting's name is now bold only while it has an unsaved change, instead of turning bold or normal each time a box is ticked
- Selected tabs no longer have an underline

v1.7.6 - 2026.11.27.1
--------
No need to delete Caches or ModData after updating. DAI: if DAI Mod Manager's Patch.daimod ('Official Patch' by Bioware) is in your mod list, remove it and apply mods again.

Improvements:
- ModData Build Log files now go in the Logs folder, one dated file per build, instead of log.txt. An old log.txt in the Frosty folder can be deleted
- Mod Manager Options are sorted into groups (Launch, Mods & ModData, Logging, Interface, Performance, Updates), and 'Print Log' is now 'ModData Build Log' (Editor too). Saved settings are kept
- New 'Automatic Log Cleanup' option (Options > Logging), off by default, deletes Frosty logs past the 'Delete Logs Older Than' age (30 days by default). With it off, every log is kept
- The 'Applying Thread Count' option is gone. Applying mods now follows CPU Threads and CPU Priority (Options > Performance), like building the cache
- Launching while the game is stuck in the background now offers to end it, from the Editor too (anything unsaved in the game is lost). New 'Terminate Stuck Game' option (Options > Launch), on by default
- The Mod Manager has a new look with five themes (Options > Interface > Theme): Dark (default), Light, Frosty, Dark Frosty and Original (classic greys). The Editor gets the Dark look

Bug Fixes:
- The Installation Report window wraps long messages instead of cutting them off, and is a little larger
- The Launch Platform and DatapathFix plugins no longer break each other's launch. When both are on for a game, DatapathFix wins (only matters for Steam/Epic, untested)
- The Launch Platform plugin no longer closes Steam and the EA app right after the game starts, likely the cause of the missing Steam overlay (EA app tested, Steam/Epic untested)
- DAI and MEA: Steam copies with steam_appid.txt no longer get DatapathFix's first-launch question and keep the Steam overlay. If you already turned it on, turn it off in Options > DatapathFix Options (untested)
- DAI: DAI Mod Manager's own Patch.daimod is no longer installed as a mod (Frosty doesn't need it), and patch-delta files inside a .daimod are skipped with a note
- DAI: .daimod settings work like DAI Mod Manager's: on/off options switch the right part, dropdowns pass the right value, and colour or file-swap mods import. Older settings carry over
- DAI: .daimod setting names with an underscore now show it, instead of underlining the next letter

v1.7.5 - 2026.11.26.1
--------
DAI: each mod pack's ModData is rebuilt once on its next launch. Nothing to delete or re-import.

Improvements:
- Discord support links are hidden for now (their servers don't support this version). These will eventually return pointing to the original Frosty discord as well as my discord for this version.
- Applying mods gets a Detailed window like the cache window (always Detailed in the Editor). New 'Progress View' option (Options > Manager) sets both to Detailed (default) or Simple, the old one-line look
- The download now includes README.md, PATCH_NOTES.md, QUICK_NOTES.md and docs\CHANGELOG.md, and QUICK_NOTES.md is caught up with 1.7.4
- DAI: .daimods that match your game no longer get the 'different game version' warning (older imports keep it until re-imported or reconfigured). Files a later patch changed get a note
- New 'Diagnostic Logging' option (Options > Manager), off by default, saves a much more detailed log of the PC, game and mods in the Logs folder to send in (folder paths can show your Windows user name)

Bug Fixes:
- DAI: .daimod texture mods converted with the original Frosty (1.0.6.4 or older) no longer show rainbow or black noise while loading, zooming or on Low texture quality
- DAI: two texture mods for the same texture (.daimod or .fbmod) no longer mix into rainbow or black noise. The load order winner is used as if it were alone
- DAI: mods that remove something from a DLC or multiplayer area now have it removed, so texture swaps there no longer leave old data behind
- DAI: mods that change small files kept inside the game's bundles now take effect (mostly converted .daimods and old-format .fbmods)
- The Launch Platform plugin is back for launching through the EA app, Steam or Epic (Options > Launch Options, off by default). Use the bundled DLL, not a 1.0.6.3 copy (Steam/Epic untested)
- A plugin that fails while a game is launched no longer closes the Mod Manager or the Editor. The error is logged and the launch goes on

v1.7.4 - 2026.11.25.1
--------
MEA: each mod pack's ModData is rebuilt once on its next launch, nothing to delete.

Improvements:
- DAI and MEA: applying mods (building ModData) is faster, most of all with many mods
- Launching with an unchanged mod list no longer reads every mod's icon and screenshots, and the progress bar updates less often while mods are applied
- The log shows how long each step of applying mods took, and the 3 slowest superbundles

Bug Fixes:
- DAI: DAI Mod Manager saves can be loaded (Frosty asks first, see Options > Dragon Age Inquisition). Back up saves: those made while a higher patch is reported only load through Frosty
- MEA: the bundled Bioware Localization plugin now uses its 1.1.1.2 changes for MEA too, so mod texts are stored the way the game expects (only briefly checked, in Russian)

v1.7.3 - 2026.11.24.3
--------
No need to delete Caches or ModData. Each mod pack's ModData is rebuilt once, and an MEA cache from before 1.7.1 too.

Improvements:
- After a Frosty update, the cache and ModData rebuild by themselves when needed, per game, so they no longer need deleting by hand. This update rebuilds ModData once
- Bioware Localization plugin: new 'Log verification texts' (debug logging) and 'Reuse original resource's text bits' (faster writing) options on its Options page, both off by default
- DAV: the EA app version no longer has to generate a new SDK on first open. Frosty now ships SDKs for both the Steam and EA app versions
- Generating a new SDK after a game patch is much faster (DAV took about 15 minutes before). The SDK window now shows each step's time
- DAI: .daimod mods can be installed straight from the downloaded .zip, .7z or .rar. Settings windows and Reconfigure... still work, and an .fbmod of the same mod in the archive is installed instead

Bug Fixes:
- DAI: the bundled Bioware Localization plugin is updated to 1.1.1.2 (by KrrKs), so mod texts no longer go missing in game, mostly in non-English versions. MEA and DAV are unchanged
- MEA: a cache built before 1.7.1 is rebuilt by itself at the next start, so texture mods work without deleting Caches\masseffect.cache
- DAI and MEA: an old-format mod (old .fbmod or converted .daimod) is no longer cut short when an earlier mod changed the same asset through a plugin
- DAI and MEA: Steam copies launch through Steam again without ticking 'Use Steam protocol', so mods load. Nothing changes with the DatapathFix plugin on (untested)
- The DatapathFix plugin's Enabled and First Launch settings are now kept per game, so its first-launch question is asked once per game. Existing settings carry over (Steam/Epic untested)
- DAI and MEA: the DAVExtender(Dex) menu entry, empty Dex Mods tab and log line no longer show up when d3d11.dll is in the game folder (e.g. ReShade)
- A mod that refers to an asset the game doesn't have shows the 'incompatible with the installed version' message again and the launch is cancelled cleanly
- Mod collections (.fbcollection) made before Veilguard support no longer show the 'Has DAVExtender(Dex) Archive' icon or get scanned for one at launch
- DAI: a .daimod Frosty can't read is listed in the install errors instead of closing the Mod Manager
- Other games: a .daimod is now refused with 'Mod was not designed for this game.' instead of being converted for the wrong game

v1.7.2 - 2026.11.24.2
--------
DAI: delete the game's ModData folder once after updating, so it's rebuilt at the smaller size.

Improvements:
- DAI: ModData is much smaller (about 5 GB less in one setup), and the main menu and saves load faster with mods that add new chunks (e.g. 4k Map textures)

v1.7.1 - 2026.11.24.1
--------
DAI: delete the game's ModData folder once after updating. MEA: delete Caches\masseffect.cache once.

Improvements:
- MEA: now a supported game, no more 'not supported' message when selecting it
- Other games are no longer blocked: they show an 'untested with this version' note and can be opened anyway

Bug Fixes:
- MEA: texture mods (e.g. Beard Styles) no longer hang save loads and area transitions. The MEA cache must be rebuilt once
- MEA: old-format texture mods are now split at the first streamed mip, as Frosty's texture importer does, instead of going whole into the bundle
- DAI: old-format mods that replace textures (e.g. Cullen 4k Armor Textures) no longer show sparkles or pixelated, wrongly coloured textures. New chunks some mods add (e.g. Creation Magic Expanded) are back

v1.7 - 2026.11.21.1
--------
One Frosty Mod Manager for DAI and DAV, built on J-Lyt's Veilguard Frosty (v1.0.7 - 2026.08.21.0) with every v1.0.6.4-dai.1 change carried over.

Improvements:
- DAI: the game can be selected again, alongside DAV
- DAV: faster cache build, with the tocs and bundles of several superbundles loading at once on all CPU Threads
- DAV: now uses the taller loading screen, with the superbundle count, per-bundle progress and the list of superbundles being loaded

Bug Fixes:
- DAI: fixed issue where it asked to regenerate its SDK and the regeneration failed (all game SDKs are included in the build again)
- DAI: fixed issue where mods were applied without the 1.0.6.4 fixes for binary superbundles, patched toc chunks, missing base tocs and new bundles
- Fixed issue where old-format .fbmod files failed to load ("Object reference not set to an instance of an object")
- Fixed issue where one mod or collection that failed to load closed the Mod Manager. It's now logged and skipped

Misc:
- Version is now 1.7, in the Mod Manager and the Editor
- Updated Credits and About window with the fork history and links
- Check for Updates now checks this fork's releases (github.com/dduttonnc/FrostyToolsuite). With no release or no connection it's only logged

Technical Changes:
- DAI: the cache uses the 1.0.7 cache format, so the first launch rebuilds it
- J-Lyt's SDK-style plugin projects have the correct project type, so Visual Studio 2022 can parse them, and the Release build no longer fails on DatapathFix

v1.0.6.4-dai.1 - 2026.11.19.0
--------
Dragon Age: Inquisition build on CadeEvs' Frosty 1.0.6.4.

Improvements:
- Much faster cache build (about 30 s instead of 10-15 min)
- Faster mod apply: unmodified base bundles are skipped and mod data loads on several cores
- Added 'CPU Threads' and 'CPU Priority' options (Options > Performance), so Frosty doesn't take over the whole PC
- Taller loading screen with the superbundle count, progress and the list of superbundles being loaded
- Added 'Reconfigure...' to the right-click menu of converted .daimod mods that have settings
- Configurable .daimod files keep a copy of the original and the chosen settings in 'DAI originals'
- Re-importing an installed .daimod replaces it in place and starts from the last settings
- Load order modes 'List' and 'Priority' renamed to 'Bottom wins' and 'Top wins'
- Each .daimod import writes a summary to the log, and script 'LogLn' output goes there too

Bug Fixes:
- Fixed issue where assets added by a .daimod were dropped
- Fixed issue where add vs modify for .daimod entries wasn't decided from the game data
- Fixed issue where .daimod archive offsets could point at the wrong data
- Fixed issue where the last texture/audio chunk of a .daimod wasn't registered
- Fixed issue where a texture's first mip was read with the wrong byte order
- Fixed issue where .daimod remove actions were ignored
- Fixed issue where size and hash weren't updated after a configuration script changed data
- Fixed black or rainbow textures at a distance in converted .daimod files
- Fixed infinite load screen with texture mods that have empty texture ranges
- Fixed issue where removing two or more entries from one bundle removed the wrong ones
- Fixed issue where chunk meta got out of step after a chunk was removed
- Fixed crash when importing a .daimod with some resource types
- Fixed issue where closing the .daimod settings window with X imported the mod unconfigured
- Fixed crashes from .daimod script errors, which are now listed as import errors
- Fixed issue where settings dropdowns passed the wrong value, and a value still being typed was lost
- Fixed race conditions on shared mod data while loading mods

Misc:
- Version shows as 1.0.6.4-dai.1 in the title bar, splash screen, About window and log

Technical Changes:
- Added WorkerPool for loading and applying mods, limited by the CPU Threads option
- Server garbage collection enabled
- Cache data is compressed at zlib level 1, so cache files differ from older builds
- Writing the cache is no longer quadratic, and progress updates are throttled

NOTE: Re-import .daimod files after updating. The fixes only apply when a mod is imported.

# 2. J-Lyt's Frosty

Frosty for Dragon Age: The Veilguard, built on the original Frosty's unreleased 1.0.7. Every version is v1.0.7 plus a build date. https://github.com/J-Lyt/FrostyToolsuite

v1.0.7 - 2026.08.21.0
--------
Bug Fixes:
- Fixed issue where ProjectReader/Writer did not use RIFF
- Fixed issues with RIFF EBX assets
- Fixed issue where duplicated meshes could cause the game to crash
- Fixed exploding shadows on some meshes
- Fixed issue where LODs would be imported with incorrect weights
- Fixed issue where LODs would be imported with broken skinning

Technical Changes:
- SharedTypeDescriptors is no longer written to 'SharedTypeDescriptors.ebx'
- Use reflection ids from 'SharedTypeDescriptors' when writing RIFF EBX assets

v1.0.7 - 2026.03.25.1
--------
Improvements:
- Added an alternate method of creating symbolic links for ModData (Tools > Options)
- Added additional mesh export and import options

Bug Fixes:
- Fixed issue where the Editor would hang when reverting an added asset
- Fixed issue where binary data was not used when importing .bin file
- Fixed issue where depth sections for certain meshes would be created incorrectly (Exploding Shadows)
- Fixed issue where width for 'FrostyImportExportBox' would initially cut off text

Misc:
- Added additional validation when creating a profile within the Mod Manager

Technical Changes:
- Removed 'Patch' source from 'DragonAgeTheVeilguard' Profile
- Updated FBX SDK to version '2020.3.9'

v1.0.7 - 2026.02.01.0
--------
Bug Fixes:
- Fixed issue where an asset with the same name but differing in location would fail to open if another asset with the same name was already open

Plugin Changes:
- Added 'MeshVariationDbPlugin' to Frosty Editor

v1.0.7 - 2026.01.30.1
--------
Improvements:
- Added Tooltips to 'Add' and 'Remove' buttons for the Marked Assets/Bundles feature

Bug Fixes:
- Fixed issue where 'Remove' buttons for the Marked Assets/Bundles feature were missing their commands

Misc:
- Changed order of buttons for the Marked Assets/Bundles feature

v1.0.7 - 2026.01.30.0
--------
Improvements:
- Added 'Marked Assets/Bundles' Feature to Bundle Editor
- Added 'Open Unmodified' option to assets

v1.0.7 - 2025.12.13.0
--------
Improvements:
- Added Read and Write Support for Reflection IDs

v1.0.7 - 2025.10.14.0
--------
Improvements:
- Added 'Drag and Drop' functionality to Applied Mods list
- Added progress bar to 'Exporting Pack' TaskWindow
- Added "Remember Profile" CheckBox to game selection window

Bug Fixes:
- Fixed issue where packs would fail to export if a mod was null i.e. Separator

Misc:
- DAVExtender(Dex) 'Open Mods Folder' MenuItem is now disabled by default
- Updated Credits
- Added 'App.Title' and replaced instances of "Frosty" and "Frosty Core"
- Icon for Core Windows now change based on MainWindow Icon
- Added Icon and minor style changes for KeyPromptWindow
- Title for 'About' window is now "About Frosty Mod Manager" instead of "About Frosty Editor" when opened within Mod Manager
- Title, Text and other changes for AddProfileWindow
- Added 'Export Pack' button to Toolbar
- When generating the SDK, the 'Finish' button will now restart the Editor/Mod Manager instead of closing it
- Restored 'Select Game' option in 'File' MenuItem

Technical Changes:
- Updated SharpSevenZip to 2.0.32 (7z.dll to 25.01)
- Added ILRepack to merge System Dll files for SharpSevenZip
- Changed Newtonsoft.Json to NuGet Package
- SharpSevenZip is now used to decompress .rar, .zip, and .fbpack archives (Removed LZMA.dll and UnRAR.dll)
- Cleanup

v1.0.7 - 2025.9.23.0
--------
Improvements:
- Improved directory selection for 'Custom Mods Directory' option
- Added 'Custom Autosave Directory' option within the Editor
- Added option to modify game path for selected profile

Bug Fixes:
- Fixed issue where Editor would not load correctly if launched via .fbproject
- Fixed issue where ContextMenu for FrostyPropertyGrid had an inconsistent style
- Fixed issue where 'Resources' tab would update regardless of which tab was selected
- Fixed issue where Editor/Mod Manager would crash if selection without a 'EbxClassMetaAttribute' was copied

Misc:
- If game path can not be found for a profile, the user will now be prompted to either update the game path or remove the profile.
- Modified order for 'Discord RPC' options
- Selecting 'DAVExtender(Dex) Mods' tab will update contents

v1.0.7 - 2025.9.15.0
--------
Improvements:
- Added 'Unify Assets' plugin that detects and replaces incompatible chunks within assets. (Allows incompatible assets from the Steam or EA version of the game to be compatible with both.)

Bug Fixes:
- Fixed various issues with Mod hyperlinks

Misc:
- Corrected DisplayName for 'Dragon Age™: The Veilguard'

Plugin Changes:
- [UnifyAssetsPlugin] Added Plugin

v1.0.7 - 2025.9.7.0
--------
Bug Fixes:
- Fixed issue where Editor/Mod Manager would crash if registry key could not be found

v1.0.7 - 2025.9.6.0
--------
NOTE: Projects created or saved with this update will not be compatible with previous versions of Frosty. It is recommended that you back up your projects.

Improvements:
- Added validation when creating 'Separators' for the Applied Mods list
- Added support for DAVExtender(Dex) Mods
- Added 'Flags' column that indicates if a mod has a 'DAVExtender(Dex) Archive' or 'Root Description File'

Bug Fixes:
- Fixed issue where 'UseDefaultProfile' would attempt to load if a profile was present in a config file
- Fixed issue where some assets would fail to duplicate if they had more than one 'TypeInfoGuid' attribute
- Fixed issue where ModData would not be regenerated when updating mods if it was in the same position within the Applied Mods list
- Fixed issue where Editor could crash when copying text to clipboard
- Fixed issue where Mod Manager would crash when checking resource conflicts if a missing mod was enabled in the Applied Mods list
- Fixed issue where Editor/Mod Manager would crash when retrieving an empty string from a config file

Misc:
- Added MessageBox to alert user if game exe has 'Disable full-screen optimisations' enabled
- Minor changes to descriptions within Options window
- Added styling to Mod hyperlinks
- Increased size of 'Check for Updates' window

Technical Changes:
- Added additional invalid characters to validation
- Removed restriction where only 'Dragon Age: The Veilguard' could be loaded
- Changes to Default profile loading functionality
- Changes to Mod patch warning functionality

v1.0.7 - 2025.6.22.0
--------
Improvements:
- Added the option to create 'Separators' for the Applied Mods list
- Added index value to Applied Mods and text to indicate which is High/Low Priority
- Config files for the Editor/Mod Manager can now be opened from: 'Open Config' under 'Tools'

Bug Fixes:
- Fixed an issue where certain archives would not decompress when added through the mod manager

Technical Changes:
- 'DragonAgeTheVeilguardSDK.dll' is now the only profile included with the Editor/Mod Manager
- Config will now save when: Add Mod, Remove Mod, Move Mod Up/Down
- Added try-catch for PrintLog

v1.0.7 - 2025.6.12.0
--------
NOTE: Projects created or saved with this update will not be compatible with previous versions of Frosty. It is recommended that you back up your projects.

Improvements:
- Added option to choose a custom mods directory for the Mod Manager
- Added sorting options for Applied Mods list in Mod Manager
- Added a new 'Recent Projects' MenuItem under File, which can store up to 10 recently opened projects.
- Added a 'Link' column to the Available Mods list that shows a hyperlink to a mod page

Bug Fixes:
- Fixed issue where 'DiscordRPCHideAsset', 'DiscordRPCHideProject' and 'PrintLog' would always be enabled if not found in config file
- Fixed issue where the mod manager would crash when creating ModData if an incompatible mod was applied
- Fixed issue where the 'Link' would not be read or written when exporting a mod

Misc:
- Available Mods list is now sorted alphabetically
- Minor fixes to the 'Applied' mods column and icon
- Mods in the Applied Mods list that don't have an icon will use the default
- Added tooltip to mods in the Applied Mods list when the .fbmod is missing

Technical Changes:
- Fixed an issue where the Config could not save values that are not a convertible or a JToken, i.e. Lists, Arrays, classes, etc.
- Mod export validation clean-up

Plugin Changes:
- [DatapathFixPlugin] Plugin is now disabled by default
- [DatapathFixPlugin] User will only be prompted to enable the plugin if the EA App version of 'Dragon Age: The Veilguard' is launched. (Will always be prompted for other games unless support is added.)

v1.0.7 - 2025.6.3.1
--------
Bug Fixes:
- Reverted "Fixed issue where the mod manager would crash when creating ModData if an incompatible mod was applied"

v1.0.7 - 2025.6.3.0
--------
Improvements:
- Added support for importing meshes that need tangent space compression
- When an exception is generated, it will now be translated to English when possible.

Bug Fixes:
- Fixed issue where DiscordRPC would cause the editor to crash when reading the header of a null asset
- Fixed issue where a duplicated mesh asset would be reverted after an invalid mesh import
- Fixed issue where the mod manager would crash when creating ModData if an incompatible mod was applied
- Fixed issue where the editor would crash when opening an invalid duplicated asset

Misc:
- Set default skeleton for Dragon Age: The Veilguard
- Added option to allow end-users to print log when creating ModData
- Changes to 'Actions' (now 'Resources') Tab within Frosty Mod Manager
- Added MessageBox to alert user if Frosty installation is in OneDrive
- Additional exception information will be added to the output (Type, HResult, message and source)
- The end-users operating system information and which application the exception occurred on will be added to the exception
- Added buttons 'Copy Exception', 'Copy Log' and 'Open Logs Folder' to the exception window

Plugin Changes:
- [TestPlugin] Re-added Plugin (Removed unintentionally from the previous release)

v1.0.7 - 2025.5.15.0
--------
Improvements:
- Mod Manager can now load menu extensions from plugins

Bug Fixes:
- Fixed issue where incorrect guids were assigned causing the editor to crash when saving certain ebx files

Misc:
- Update window will now only show the changelog for versions newer than the current version
- Warning message within the Mod Manager now includes which patch a mod was designed for

Technical Changes:
- Profile selection for Mod Manager now occurs before main window has loaded
- Added 'PathMap' to obscure local path in stacktrace

Plugin Changes:
- [DatapathFixPlugin] Added messagebox when launching game for the first time
- [DatapathFixPlugin] Removed 'Check for Updates' Functionality
- [DatapathFixPlugin] Added 'Dragon Age: The Veilguard' icon to Datapathfix.exe

v1.0.7 - 2025.4.30.0
--------
Misc:
- Various 'Check for Updates' Changes
- Experimental workaround for .fbproject files that are being used by another process

Plugin Changes:
- Added 'DatapathFixPlugin' to Frosty Editor and Mod Manager

v1.0.7 - 2025.4.24.0
--------
Improvements:
- Additional options for DiscordRPC
- Only show columns with conflicting resources when 'Show replacements only' is checked.

Bug Fixes:
- Fixed issue where ModData would not be deleted when new game patch is detected.

Misc:
- Removed Frosty Website Link and Added link for 'Frosty DAV Modding' discord.

Technical Changes:
- Changed versioning to build date and revision

Plugin Changes:
- [SoundEditorPlugin] Updated 'System.Drawing.Common' Package to 4.7.2

v1.0.7 - 2025.4.20.0
--------
Improvements:
- Show replacements only by default when selecting the 'Actions' tab

Bug Fixes:
- Fixed 'Remember Profile Choice' Option

Misc:
- Removed 'Select Game' Option from 'File' menu (Frosty Mod Manager)
- Change geometry data for splash based on app

Technical Changes:
- Added additional versioning information
- Moved AboutWindow to FrostyCore
- Set Default MaxCasFileSize to 1GB


v1.0.7 - 2025.4.13.0
--------
Improvements:
- Validation has been added to the encryption key window to prevent invalid keys from being entered
- Bookmarks will now save and load correctly
- During mesh import, exceptions will be thrown when Vertex Groups are more than eight for any given vertex and when Weights for any given vertex are below 0.002
- Minor QOL Improvements to applying mods

Bug Fixes:
- Fixed issue where temporary editor mods did not get removed
- Fixed various crashing issues
- Fix out of range exception when generating typeinfo.cache

Misc:
- The banner for the 'Dragon Age: The Veilguard' Profile has been changed

Technical Changes:
- Used HashSets instead of Lists
- Moved manage ModData functionality to FrostyCore
- Changed ealayer3.dll to release build
- Fixes writing cat files
- Removed 'BlankPlugin', 'LaunchPlatformPlugin' and 'TestPlugin'


v1.0.7 - 2025.3.1.0
--------
Improvements:
- .Bin Import/Export: Assets export to .bin by default instead of .xml. During import, you now have the option to only import the data, which keeps the original FileGuid and RootInstanceGuid
- TexturePlugin: All supported image formats will be shown when importing textures
- More mod categories have been added for export
- Validation has been added during the mod export process
- During mesh import, exceptions will be thrown if an issue is detected with your .fbx file
- Improved support for plugins that use the 'ToolbarExtension'

Bug Fixes:
- Fixed issue where FirstMip/H32 data was not being stored for chunks
- Fixed various bundle related issues
- Fixed various crashing issues

Options:
- Added an option in the profile selection window to remove game profile

Misc:
- UI Fixes and Changes
- Prevented the user from selecting any profile except Dragon Age: The Veilguard

Plugin Changes:
- Added support for additional assets to the BundleEditorPlugin and DuplicationPlugin
- When duplicating an asset within the editor, you now have the option to add the duplicated asset to the bundles of the original asset

v1.0.7 alpha5v4
-----------------------
New Features:
- Added minor support for Mesh import
- Added support for Localization modding & previewing (Revamped Bioware Localization Plugin)
- Added support for Mesh previewing
- Added support for Texture modding & previewing
- Added minor support for Ebx modding

Improvements:
- Experimental: significantly improved data explorer responsiveness
- Ebx: Added YAML export option
- Ebx: Added option to export debug offsets (Tools->Options)
- Bundle editor: support for extra types & remove from bundle command
- Added relevant display names to the fbx export window
- Added a column that shows Applied Mods. (Frosty Mod Manager)
- Mods can now be filtered depending on their applied state. (Frosty Mod Manager)

Bug Fixes:
- Fixed some crashing issues due to missing assets when rewriting bundles
- Improved Profile Launch asynchronous logic
- Fixed shader compilation not triggering at launch
- Fixed mod manager not exiting properly
- Added crash prevention for registry scan errors
- Added some fallback parameters for the mesh preview
- Fixed a crashing issue related to duplicated meshes
- Fixed default posing issue when importing fem meshes.

Options:
- Added an option in Tools -> Options to disable shader compilation at launch, for faster launching

Misc:
- When importing an ebx as .bin file, bypass the ebx writer entirely as a workaround to ebxwriter limitations

# 3. Original Frosty Toolsuite

The original Frosty Toolsuite by GalaxyMan2015 and the Frosty team. https://github.com/CadeEvs/FrostyToolsuite (1.0.6.4 had no changelog of its own, so its entry below is taken from the repository)

v1.0.6.4
--------
- Added startup action support to the Mod Manager (#332)
- Added an icon for Steam shortcuts (#330)
- Added post launch and minimize options to Manage ModData (#344)
- Minor quality of life improvements when applying mods (#328)
- Fixed property grid search crashes (#340)
- Fixed issue when importing over a duplicated Atlas Texture (#334)
- Fixed issue where EnumerateRes ignored added bundles (#331)
- Fixed Remember Profile issue (#329)
- Fixed thread unsafe HashSet when applying mods (#327)
- Plugins are no longer compiled automatically, and fixed an xcopy issue (#337)

v1.0.6.3
--------
- Improved performance of the EbxWriter
- Improved import for collections (#317)
- Added ReadOnly Star Wars Squadrons profile (#301)
- Added full Battlefield V profile (#301)
- Added option to manage ModData from the ModManager (#271, #314)
- Added whitelist option for bundles (#275)
- Added rename and duplicate pack options to the ModManager (#280)
- Added MenuExtension support to ModManager (#311)
- Added Math expressions in number textboxes (#291)
- Fixed launching issues on Steam
- Fixed bundle adding for manifest games
- Fixed crashing issues (#260, #261)
- Fixed small UI inconsistencies (#265, #267, #268)
- Fixed issue where editor mods didnt get removed (#274)
- Changed Rotations from YPR to XYZ (#304)

Plugin Changes
- Added support for more types to the duplication and bundle editor plugins (#276, #277)
- Added importing support for composite meshes (#262)
- Added importing support for raw ealayer3 audio
- Fixed crashing issues when adding meshes to bundles (#313)
- Fixed crashing issue when exporting certain textures

v1.0.6.3 (Beta 2)
--------
- Fixed crashing issues when launching
- Added MenuExtension support to ModManager (#311)
- Added ReadOnly Star Wars Squadrons profile (#301)
- Added full Battlefield V profile (#301)
- Added Math expressions in number textboxes (#291)

Plugin Changes
- Fixed issue with mesh importing composite meshes
- Fixed crashing issues when adding meshes to bundles (#313)

v1.0.6.3 (Beta 1)
--------
- Fixed crashing issues (#260, #261)
- Fixed small UI inconsistencies (#265, #267, #268)
- Fixed launching issues on Steam
- Fixed bundle adding for manifest games
- Fixed issue where editor mods didnt get removed (#274)
- Improved performance of the EbxWriter
- Changed Rotations from YPR to XYZ (#304)
- Added option to manage ModData from the ModManager (#271)
- Added whitelist option for bundles (#275)
- Added rename and duplicate pack options to the ModManager (#280)

Plugin Changes
- Fixed crashing issue when exporting certain textures
- Added importing support for composite meshes (#262)
- Added support for more types to the duplication and bundle editor plugins (#276, #277)
- Added importing support for raw ealayer3 audio

v1.0.6.2
--------
- Fixed memory issue and writing of cat files
- Fixed issue with bundle editing in older games
- Fixed crashing issues
- Improved applying speed in Mod Manager
- Improved Loaded Plugins List in Editor
- Added filter to PointerRef Editor
- Added Recent Projects to Editor
- Added option to change ordering of Mod Manager's Applied Mods list

Plugin Changes
- Fixed MeshSetEditor inverted tangets
- Fixed issues with DAI texture edits
- Fixed issue with texture duplication
- Fixed issues with rivals meshes and textures
- Fixed issues with ealayer3 sounds
- Updated BWLocalizationPlugin
- Added CompositeMeshAsset part exporting

v1.0.6.2 (Beta 2)
--------
- Improved applying speed in Mod Manager (#159)
- Fixed issue with bundle editing in older games (#240, #248)
- Fixed crashing issues (#242)

Plugin Changes
- Fixed crash when the localization chunk doesnt exist but gets modified (#239)
- Fixed issue with texture duplication (#243)
- Fixed crash when loading sounds where one chunk doesnt exist (#245)
- Fixed issues with rivals meshes and textures (#246)
- Moved DifficultyWeaponTableData into its own plugin (#247)

v1.0.6.2 (Beta 1)
--------
- Fixed memory issue and writing of cat files (#222)
- Fixed about menu support link being cut off (#224)
- Changed error text for loading a wrong project (#225)
- Fixed issue with ealayer3 library (#235)

Plugin Changes
- Fixed crash when exporting textures (#223)
- Added bundle box to Chunk/Res Editor (#226)
- Fixed crash in BiowareLocalizationPlugin (#232)
- Fixed issue for importing sounds (#236)

v1.0.6.2 (Alpha 2)
--------
- Fixed issue with logging legacy mods (#217)

Plugin Changes
- Fixed issue copying over to Mod Manager (#219)

v1.0.6.2 (Alpha 1)
--------
- Improved applying speed in Mod Manager (#159)
- Improved Loaded Plugins List in Editor (#192)
- Added filter to PointerRef Editor (#161)
- Added Recent Projects to Editor (#174)
- Added CompositeMeshAsset part exporting (#178)
- Added option to change ordering of Mod Manager's Applied Mods list (#159)
- Fixed cache being written twice (#167)
- Fixed issues with DAI texture edits (#198)

Plugin Changes
- Added LaunchPlatformPlugin option for keeping platform open after game exit (#179)
- Updated BWLocalizationPlugin (#211)
- Fixed LaunchPlatformPlugin failing to launch Steam platform (#179)
- Fixed MeshSetEditor inverted tangets (#155)
- Fixed issue with importing over rigid meshes (#205)

Technical Changes
- Added additional information to update panel during cache writing (#167)
- Fixed issues with CStringControl and FsLocalizationStringDatabase (#172)
- Fixed issues with ealayer3 sounds (#214)

v1.0.6.1
--------
- Fixed NFS: Heat profile being read only
- Temporarily disabled Update Checker

v1.0.6
--------
- Added plugin support
- Added Sound Import functionality
- Added Mesh Import functionality
- Added Bundle Editor
- Added TextureAsset duplication support (For some games)
- Added "Copy Guid" button to PointerRef Property Grid items
- Added cancel button to Mod Applying process
- Added modding categories to Mod Export window
- Added experimental NFS: Heat support
- Added InitFS Viewer
- Added Type Viewer
- Added Localized String Editor
- Added Scan for Games functionality to Prelaunch window
- Added Refresh MeshVariations functionality
- Added MeshVariation caching
- Added TypeInfo caching
- Added warnings for games containing EasyAntiCheat
- Added BoxedValueRef editing functionality
- Added a new Type Editor for Event/Property/Link Connections in the Property Grid
- Added pack zipping and loading
- Added collections
- Moved location of the Editor and Explorer menu items (Moved from Tools to View)
- Moved to json format for Frosty Editor and Mod Manager configs
- Moved config files to local folder under AppData for global access between builds
- Revamped Sound Editor
- Revamped layout for Prelaunch window
- Revamped Home Page
- Redesigned theme

Plugin Changes
- Added TypeEditor extension
- Added Menu extension
- Added Tab extension
- Added Option extension
- Added Data Explorer Context Menu Item extension
- Added Asset Definition extension
- Added Localized String Database extension
- Added ThirdPartyDll extension
- Added Type Override extension
- Added Custom Handler extension
- Added Custom Asset Manager extension
- Added Custom User Shader extension
- Added Custom Type Field extension
- Added Startup Action extension
- Added ExecutionAction extension

v1.0.6 (Beta 5)
--------
- Added "ModDb" support when setting links during mod export process
- Fixed crash when selecting description tab of collection
- Fixed issues with Battlefield 1 mesh importing (#89)
- Updated naming scheme for Flatten Hierarchy
- Updated Mod Manager window width to account for Collections (#85)

Technical Changes
- Fixed RangeStart calculation for manifest chunks (#94)

v1.0.6 (Beta 4)
--------
- Added ability to add legacy mods to collections (#73)
- Fixed comparing mods.txt file when generating ModData (#73)
- Fixed launching legacy mods (#73)
- Fixed filtering available mods with collections (#73)
- Fixed removing packs (#73)
- Fixed crash when pressing the "Apply Mod(s)" button (#76)
- Fixed update checking release versions

v1.0.6 (Beta 3)
--------
- Added collections
- Added version checking functionality
- Added missing SoundEditor plugin

Technical Changes
- Fixed compression loading issue
- Fixed character crash issue (#52)
- Fixed localization issue (#55)

v1.0.6 (Beta 2)
--------
- Modified Mod Manager loading process so mods no longer get removed from packs when the file cannot be found
- Improved option descriptions (#42)
- Fixed crashing issue when loading Garden Warfare 1 and 2 (#41)

Technical Changes
- Added missing PVZDeobfuscator to FrostySdk project (#41)
- Improved version logic

v1.0.6 (Beta 1)
--------
- Added caching for type info loading process (#31)
- Added caching to MeshVariationDataBase loading process (#22)
- Added drag and drop functionality for editor tabs in the Editor (#20)
- Added InitFs reading support for Plants vs Zombies: Garden Warfare 1 and 2 (#11)
- Added anti-aliasing to mod icons in the Mod Manager (#3)
- Added visual when hovering over tabs in the Editor (#8)
- Added styling for ComboBox (#9)
- Added more functionality for moving mods under the Applied Mods list (#3)
- Added cancel functionality to actions tab in the Mod Manager (#37)
- Added source code link to convient links section in Editor (#18)
- Revamped styling for cancel functionality during loading process (#37)
- Modified DisplayModuleInId option to be false by default
- Fixed InitFs loading for Need for Speed: Rivals, Need for Speed: Online, and Battlefield 4 (#10)
- Fixed references under reference tab not updating until selection changes (#17)
- Fixed numerous profile banners (#19)
- Fixed ScalableEmitterDocument asset not using the correct icon (#6)
- Fixed hard crashing when config gets corrupted
- Fixed minor inconsistencies with UI

Technical Changes
- Added writing functionality for ulong (#17)
- Added BC1_UNorm extended header for texture arrays (#17)
- Fixed opening certain textures that use SRGB flags (#33)
- Removed the reading and writing of int32 in Texture resource for Star Wars Battlefront II (#2)

Plugin Changes
- Added editor support for Localized Strings (#19)
- Fixed crash when removing all additional meshes in scene (#19)
- Fixed localized string export encoding (#1)
- Fixed escaping of characters in exported localized strings which have both quotes and commas (#1)

v1.0.6 (Alpha 5)
--------
- Added pack zipping and loading
- Config files are now stored in AppData
- Fixed an issue where the Mod Manager wouldn't save removing packs
- Fixed an issue where type overrides weren't appearing in non-categorized property grids
- Fixed an issue where the Lua Editor wasn't open properly

v1.0.6 (Alpha 4)
--------
- Separated "Loading Mods" and "Applying Handlers"
- Added progress bar to "Applying Handlers"
- Modified the modlist to use the mod name instead of the file name

v1.0.6 (Alpha 3)
--------
- Added support for launching games on other platforms (EA Desktop, EpicGames, and Steam)
- Added the ability for the Editor to apply exported mods located in "Mods/<selected_profile/"
- Added options menu to the Mod Manager
- Added a "Show only replacements" option to Mod Manager's Actions tab
- Moved the Mod Manager's launch command arguments into options menu
- Moved the Mod Manager ini configs to the new json system
- Renamed the Mod Manager's "Profiles" to "Packs"
- Fixed an issue where the Mod Manager would crash when applying a mod using a custom handler and another using a third party method.
- Fixed an issue where the Mod Manager wasn't properly detecting if the applied mods list stayed the same between launches
- Fixed an issue where an sdk couldn't be created for Battlefield V

Plugin Support
- Added "LaunchPlatformPlugin"
- Added icon support for the Data Explorer Context Menu Item extension
- Modified the CustomEditorExecution extension into ExecutionActions (Example within the TestPlugin project)

v1.0.6 (Alpha 2)
--------
- Added TextureAsset duplication support (For some games)
- Added "Copy Guid" button to PointerRef Property Grid items
- Redesigned Mod Manager
- Revamped Home Page
- Revamped InitFs Explorer
- Modified the PointerRefEditor objects list to prioritize objects with custom transient ids when sorting
- Modified the location of the Editor and Explorer menu items (Moved from Tools to  View)
- Modified the StructEditor's text to be a read-only Textbox instead of a TextBlock (Guids can now be selected again)
- Modified SubWorldReferenceObjectData to use a PointerRef  (Bundle) instead of a string (BundleName) apart of TestPlugin
- Modified the "Enter Key" window to specify the developers cannot provide the encryption key
- Fixed an issue where the ModData cas files weren't getting deleted between launches
- Fixed an issue where importing incorrect meshes through the MeshSetEditorPlugin would close the Editor instead of printing into the log
- Fixed an issue where the PropertyGrid couldn't filter non-exportable guids
- Fixed an issue where duplicated assets weren't getting assigned a new root instance guid
- Fixed an issue where Plants Vs Zombies Garden Warfare 1 would crash on startup
- Fixed an issue where assets couldn't be opened in the Legacy Explorer
- Fixed an issue where the Mod Manager's version name was "1.0.5.10"
- Fixed an issue where the Mod Manager's Prelaunch window is titled "Frosty Editor"
- Fixed an issue where the Chunk/Res Explorer had an inconsistent style
- Fixed an issue where the Bundle Editor had an inconsistent style
- Fixed an issue where the Legacy Database Editor had an inconsistent style
- Fixed an issue where the Sound Editor's toolbar had an inconsistent style
- Fixed an issue where the Sound Editor's properties panel couldn't be scaled
- Fixed an issue where the Editor had visual artifacts due to an incorrect render edge mode

Plugin Support
- Moved duplication functionality to DuplicationPlugin
- Moved GetUnmodifiedEbx() into GetEbx() as a bool parameter, "getUnmodifiedData", and defaults to false.
- Added Custom Asset Manager extension
- Added Custom User Shader extension
- Added Custom Type Field extension
- Added Startup Action extension
- Added GetEbxByPrimaryInstanceGuid()
- Added "Modification Reason" and "Index" parameters to ItemModifiedEventArgs
- Modified the PluginValidForProfile and PluginNotValidForProfile to now take in the Profile Version instead of the Profile Name
- Modified numerous functions and members to be virtual within DeferredRenderScreen2 (Can now be overridden through plugins)

v1.0.6 (Alpha 1)
--------
- Added plugin support
- Moved all editors to plugin system
- Added Sound Import functionality
- Added Mesh Import functionality
- Added Bundle Editor
- Added cancel button to Mod Applying process
- Added modding categories to Mod Export window
- Added experimental NFS: Heat support
- Added InitFS Viewer
- Added Type Viewer
- Added Scan for Games functionality to Prelaunch window
- Added Refresh MeshVariations functionality
- Added warnings for games containing EasyAntiCheat
- Added BoxedValueRef editing functionality
- Added a new Type Editor for Event/Property/Link Connections in the Property Grid
- Moved to json format for Frosty Editor config
- Revamped Localized String Editor
- Revamped Sound Editor
- Revamped layout for Prelaunch window
- Redesigned theme

Plugin Support
- Added TypeEditor extension
- Added Menu extension
- Added Tab extension
- Added option extension
- Added Data Explorer Context Menu Item extension
- Added Asset Definition extension
- Added Localized String Database extension
- Added ThirdPartyDll extension
- Added Type Override extension
- Added Custom Handler extension

v1.0.5.9
--------
 - Added Battlefield: Hardline profile
 - Fix for FIFA20 launching issues

v1.0.5.8
--------
 - Added Plants vs Zombies: Battle for Neighbourville Read Only profile
 - Added the ability to update a games profile SDK when the game is updated
 - Export settings for meshes will now remember the last skeleton used
 - Added the ability to select the render device the viewport will use (From options)
 - Added the ability to merge ShaderBlockDepot changes from multiple mods
 - Fixed issue with exporting BFV meshes with skeletons

v1.0.5.7
--------
- Added FIFA20 full profile
- Updated SDK for SWBF2
- Updated SDK for BFV
- Updated SDK for Anthem
- Fixed crash when attempting to load meshes in BFV

v1.0.5.6
--------
- Added filtering to the property grid. Can filter by property name or by an internal/external guid
- Fixed an issue where newer format EBX were not rewriting correctly
- Fixed an issue where the editor would crash when trying to display an invalid reference
- Fixed some more reference assigning issues

v1.0.5.5
--------
- Fix for legacy db changes causing game to crash in Madden20
- Fix for crashing when attempting to edit network registry assets
- Small fix for ShaderBlockDepot boolean edits
- Fix for extra / detection in duplicate asset filename

v1.0.5.4
--------
- Added Madden20 full profile
- Added Plants vs Zombies Garden Warfare read only profile
- Added the ability to add and remove new root level instances to an ebx (via the View Instances dialog)
- Added the ability to rename and duplicate instances via same dialog
- Added the ability to copy and paste objects and arrays
- Added the ability to duplicate an asset (and change its type) comes with a long list of caveats
- Modifying mesh materials and object variations in SWBF2 will now update the appropriate ShaderBlockDepot files
- Added more inline classes to SWBF2 profile
- Fixed crash that would result when you saved at the same time an autosave was being performed
- Fixed an issue that would result in the pitch in FIFA19 appearing white (as well as potentially other bundle related issues)
- Fixed a couple of type info generation related issues for Mass Effect
- Fixed an issue where the PointerRef dropdown box would appear cut off, not allowing you to scroll all the way to the bottom
- Fixed setting a shader to null in a mesh material would result in a crash

v1.0.5.3
--------
- Fix to numerous assets not being able to be opened

v1.0.5.1
--------
- Fixed importing mods made in a prior patch causing error/crash
- Fixed saving project with kit previewer open crashing
- Fixed crash when exporting skinned meshes from Anthem
- Fixed sound continuing to play when using the close all documents command

v1.0.5
------
- Added a reference viewer, allowing the user to see where an asset is referenced and what it references
- Added a bundle reference viewer, allowing the user to see what bundles an asset is in (was previously a right click to log option)
- Added read only profile for Anthem
- Added read only profile for Battlefield V
- Added read only profile for Need for Speed Rivals
- Added an experimental kit previewer for Fifa
- Added the ability to bookmark legacy items
- Added a few legacy asset editors/viewers (DB, DDS, BIG, AST, etc.)
- Added a shader compilation system for the renderer allowing the end user to author their own shaders to use in place of the built in shader
- Added experimental resource explorer, allowing the exporting and importing of raw res and chunk files
- Added experimental localized string viewer with the ability to export all strings and ids to a csv file (no editing)
- Added experimental ebx export to xml (found under tools)
- Added discord RPC functionality
- Added mod category grouping to the mod manager
- Added a linear transform editor that shows the position, rotation (as Yaw/Pitch/Roll) and scale
- Added a patch summary window when a game has been updated showing which files have been added/modified/removed
- Added profile selection window to mod manager
- Added an options window for configuring some basic Frosty options
- Added the ability to view texture and variation db locations for each variation of a mesh material
- Added FIFA19 full profile (editing now enabled)
- Added a new skeleton picker (allows filtering and folders)
- Added a branch tree view for conversations in DAI, MEA and Anthem, allowing the user to access previously inaccessible items
- Exporting a composite mesh will now export any embedded composite part transforms
- Improved start times of the application and apply times for most games
- Moved legacy viewer for Fifa/Madden to the same location as the data explorer with a menu item to switch between the two
- Revamped the property grid, allowing for increased functionality
- Revamped the mesh renderer, better rendering, and more responsive
- Fixed the save on close prompt, will cancel the close request if the user clicks the x instead of Yes or No
- Fixed affected files listing freezing up the UI when mods have thousands of edited files
- Fixed a crash when exporting uncompressed volume textures as non DDS formats
- Fixed FIFA19 meshes exporting incorrectly
- Updated SDKs to the latest patch version

v1.0.4.5
--------
- Added a Battlefield4 profile
- Added the ability to import/export textures (2d/array/cube) to and from PNG/TGA/HDR and DDS
- Fixed an issue with Windows 10 update 1809 unable to launch modded games
- Updated various SDKs to latest patch version
- And other nice things

v1.0.4.4
--------
 - Added a read-only FIFA19 profile
 - Added Cubemap/Volume and Texture array import support
 - Fixed a crash when viewing specific SWBF2 models
 - Mouse over effects on list/tree controls now more consistent
 - Fixed an issue where PVZ2 changes would cause the game to crash

v1.0.4.3
--------
 - Added Madden NFL 19 profile
 - Added Plants vs Zombies 2 profile
 - Added Battlefield1 profile
 - Added a screen to show mod conflicts in the mod manager
 - Fixed numerous frosty window issues and enabled DPI support
 - Out of date mods will now show a warning on import and are flagged via a warn symbol
 - Fixed crash with NFS16 and DAI when initially loading the data
 - Potentially fixed corrupted textures in DAI when using daimods
 - Fixed an issue where legacy file changes in Fifa/Madden were not being applied correctly on project load
 - Fixed some 7z mod import issues

v1.0.4.2
--------
 - Fixed the modding process for Star Wars: Battlefront II after the latest patch changed the layout
 - Added taskbar progress to all tasks with a progress bar
 - Fixed issue with new projects with no modifications were being autosaved

v1.0.4.1
--------
 - Can now load other language databases via config using category Init and key Language (some examples include English,Russian,SimplifiedChinese,TraditionalChinese,etc.)
 - If language database for specified language does not exist, editor will not crash
 - Fixed issue with BC5 textures being improperly exported

v1.0.4
------
 - Config selection at launch
 - SVG Preview/Import/Export
 - AtlasTexture Preview/Import/Export
 - DelayLoadBundle explorer for DAI
 - IES Preview
 - NFS Payback support
 - Dialog paths saved to INI
 - New mod export window
 - Mod settings saved to project, mod author can also be set in INI to be used as default using category ModSettings and key Author
 - Various prompts to save project if unsaved
 - Autosave with options settable in INI using category Autosave and keys MaxCount and Period
 - Various UI tweaks
 - Auto hash text entered into int/uint fields and convert from hex if starting with 0x
 - Ebx writing speed improvements per change
 - Using actual Frostbite BRDF's in mesh preview renderer
 - Some classes now have descriptions
 - Saving project will correctly update open tab headers
 - Copy/Paste for property grid for all basic object types
 - Insert and RemoveAll added to list context menu
 - daimod files can be imported and configured via Frosty Mod Manager
 - Variation database now only loads when opening a mesh for the first time (speeds up initial loading)
 - Prompt appears when opening an asset, instead of freezing UI on large assets
 - Data is accessible and editable while the game is running
 - “Find in Data Explorer” will now clear the Search Filter
 - You can now double click a class to create it in the Class Selection window
 - Filter auto focused on class selection window open
 - Improvements to texture import logic

v1.0.3.1
--------
- Fixed texture replacement crashing in SWBF2
- Added verification for symbolic link creation, error produced if any failed to create.
- Added the ability to create new VisualUnlockSkin/Part assets and MeshAndVariationPair assets
- Fixed issue with ini file getting corrupted causing a crash, now ini is recreated (user must reselect executable)

v1.0.3final
-----------
- Added Star Wars: Battlefront 2 game profile
- Added Wireframe render mode to mesh preview
- Filtering in data explorer now ignores case
- Fixed bug with Fifa18 meshes crashing on preview
- Updated SDKs for various games
- Set bcrypt.dll to compile without any VC dependencies (may or may not fix peoples issues)

v1.0.3alpha4
------------
- Added bookmark folders
- Added bookmark renaming
- Added Fifa18 game profile
- Added scrollable tab control for the main tab panel (instead of stacking)
- Added custom splash screen banners for each supported game
- Added new task dialog, provides more feedback during import/export activities
- Added new view modes for mesh preview (Base/Specular color, Normals, MaterialAO, Smoothness, Metallic, Reflectance, Reflections and Ambient)
- Changes to mesh materials are now reflected dynamically in render viewport (For tints/colors that have been implemented in the shader)
- Rendering improvements across all games (except NFS). Preview should now reflect game rendering more closely.
- Fixed numerous issues with composite mesh previews and mesh preview state
- Fixed sound preview to disable export/play buttons on unsupported sounds, and correctly reports sound has been exported
- Moved back to v1.0.2b bcrypt.dll until issues can be resolved properly

v1.0.3alpha3
------------
- Fixed bcrypt.dll compilation issues
- Fixed issue with DAI infinite load when a specific bundle was edited
- Fixed issue with DAI and insufficient memory, attempting to load localized texts
- Fixed crash with previewing and exporting meshes in SWBF and Fifa17

v1.0.3alpha2
------------
- Fixed out of date SDK used in MEA
- Disabled non working import button from sounds
- Packaged fifaconfig workaround with editor

v1.0.3alpha
-----------
- Fixed an issue with compressing certain files (Compression Failed error)
- LZ4 compression now used to compress data for games that use it (MEC, SWBF)
- Drastically reduced time and storage capacity it take to apply mods for all games
- Implemented new texture formats for preview and export
- Added Searching/Filtering of assets in the data explorer
- Added the ability to save bookmarks
- Added more advanced asset editing capabilities, including class instantiation, and removing elements from the middle of arrays
- Added mesh 3d preview (import to come)
- Added sound preview and export (import to come)
- Added lua asset editing (with lua compilation if required)
- Added support for DragonAge, NeedForSpeed, Fifa17
- Added rudimentary legacy file editing support for Fifa17

v1.0.2a
-------
 - Fixed certain assets showing a blank properties page

v1.0.2
------
- Array and ref editing added to property grid
- Localized string parser and index editor for property grid added
- Double click now expands property grid entry
- Tabbing through property grid values should be more consistent
- Unreferenced ebx classes can now be selected in the property grid for editing

v1.0.1b
-------
- Relaxed the checks for importing textures as it was flagging even correct 2d textures as not

v1.0.1a
-------
- Hotfix to not try and open a superbundle if it does not exist, but the toc does.

v1.0.1
------
- All ThirdParty DLLs are now unblocked automatically
- Ascii FBX, OBJ, and DAE options added to exporting meshes
- Previewing and exporting 2d array, cubemap, 3d textures now work correctly
- Disabled importing of 2d array, cubemap and 3d textures for now (original implementation would import them incorrectly)
- Can view individual slices of multi dimensional textures using the slices combobox
- Added an exception window for all unhandled global exceptions

v1.0.0 (Public Release)
-----------------------
- First release
