# Frosty Mod Manager quick notes

The short version of what changed. Full notes: [PATCH_NOTES.md](PATCH_NOTES.md). Frosty Editor changes: [EDITOR_QUICK_NOTES.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/EDITOR_QUICK_NOTES.md).

DAI = Dragon Age: Inquisition, DAV = Dragon Age: The Veilguard, MEA = Mass Effect: Andromeda, SWBF2 = Star Wars Battlefront II.

Tested games: DAI, DAV, MEA, Dead Space (2023), Star Wars Battlefront (2015), SWBF2, Mirror's Edge Catalyst and NFS Unbound. Other games open with an 'untested' warning. Online-only games are marked Not Supported and can't be loaded.

Questions or problems? Join the Discord server: https://discord.gg/Fwxf3sxRu5

## 3.0, not released yet

### UI
- New Original layout: the look Frosty had before the themes, with every newer feature (Options > Appearance)
- New Unreal layout: load order on top, your mods as picture tiles or a list, details and log on the right, with the look of the Editor's Unreal layout. The two lists can also be side by side, and the tiles come in three sizes (Options > Appearance)
- New Unreal theme. The Unreal layout remembers its own theme
- New Workbench layout: two plain tables, your mods on the left and the load order on the right, with the details below it (Options > Appearance)
- New Workbench theme. The Workbench layout remembers its own theme too
- New Reset Layout at the end of the Themes menu: your layout looks like on the first start again
- Layouts have names: Original, Modern Frosty (was UI Version 1), Workbench, Unreal and Defunct (was UI Version 2)

### QoL
- Right-click mods and pick Apply, or Install and Apply for mods in Not Installed
- Enable All can be undone

### Bug fixes
- A maximized window no longer leaves an empty strip above the taskbar on a second monitor
- Floating Panes: the windows no longer cover each other after switching layouts
- The text in the mod lists no longer turns bold after you switch tabs
- A mod you turn off turns grey right away

## 1.9 (not released yet)

### UI
- New Gamma slider makes Frosty's windows lighter or darker, for monitors where a theme is hard to see (Options > Appearance)

### QoL
- The title bar, About, the logs and the crash report name the exact build
- A game drive that stops answering for a moment no longer ends in an error: Frosty tries again by itself, then shows a clear message with a Try Again button

### Performance
- Changing the theme or the layout stays fast, also with hundreds of mods and after hours

### General
- Origin is gone from Launch Options, since the EA app replaced it
- The log now says if Rebuild changed anything in your ModData

### DAV
- Some outfit and body mods no longer crash the game with ray tracing on, older ones included
- New 'Fill In Missing IDs' option, off by default: some older mods, like music mods for Arlathan and Dock Town, no longer need DEX to keep the game from crashing
- New option to show the Swap Mods group at the bottom of Available Mods (Options > Main Window > Mod Lists)
- Texture mods use less video memory, about 0.5 GB less with four large retexture mods on. ModData is rebuilt once on the next launch
- Mods that add a model or texture to an empty part of the game, like the creator's empty cape piece, no longer stop with an error

### Bug fixes
- Some mouse and window tools no longer crash Frosty with an overflow error
- When two mods have the same title, only the one in your pack gets the check mark
- The Themes menu no longer opens and closes by itself
- The numbers in Applied Mods no longer disappear after you make the window narrower
- Duplicated packs no longer share their ticks with the pack they were made from
- A drive that drops out or is full can no longer leave an incomplete cache behind
- DAI, DAV, MEA and Dead Space: translations now work together with mods that change single lines of text, in any load order (tested with DAI text files only)

## 1.8.3

Hotfix for the freeze and crash while the mod list scrolls. DAV, Dead Space and NFS Unbound: ModData is rebuilt once on the next launch, other games keep theirs.

### Bug fixes
- Applying or filtering mods while the list scrolls no longer freezes or crashes the Mod Manager (found by Persephone)
- Applied Mods scrolls smoothly again with hundreds of mods, and stays in place when you change it
- DAV and Dead Space: voice mods no longer make some voices go missing

## 1.8.2

Mostly for Battlefront II, plus faster mod lists for every game. Battlefront II's ModData is rebuilt once on the next launch, other games keep theirs.

### Bug fixes
- SWBF2: the Battlefront Expanded Instant Action Collection no longer crashes before the main menu. Short matches worked, but we couldn't test it further
- SWBF2: mods with an accented letter in their file names no longer crash the game on some PCs (the cause of that crash)
- DatapathFix's leftover files are cleaned up at every launch, and the game's own exe comes back first (Steam/Epic untested)
- Turning DatapathFix off puts the game's own exe back right away (found by Persephone)
- Launch no longer hangs forever at "Waiting for..." with Launch Platform on (found by Persephone)
- Linux: ModData made by another Frosty version no longer stops the launch

### QoL
- Frosty stops applying mods when the drive gets below 10 GB free, instead of crashing on a full drive (Options > Mods & ModData)
- If updating a mod fails, the version you had stays installed
- Launch can now end a game that is still running without launching it again
- A game that is stuck while closing gets a clear message with what to do
- When the EA app is stuck and the game doesn't start, Frosty can restart the EA app and launch the game again

### Performance
- Big mods in .7z, .rar and .zip files install much faster
- SWBF2: big packs apply with much less data to write, and ModData is smaller
- Switching the layout or the theme is much faster, especially with many mods or big input folders
- UI Version 2 with Categories turned off no longer slows the whole window down
- Scrolling a long mod list is much smoother, and the scroll bar no longer jumps around
- Expand All and Collapse All no longer stall with many mods

### General
- DatapathFix turns itself off for game copies that don't need it. Epic copies and most Steam copies on Windows keep it (Steam/Epic untested)

### SWBF2
- If the game freezes on its loading screen with a very big collection, turn on the new More Model Memory option (Options > Star Wars Battlefront II, off by default)
- EA app copies: mods now also load the first time the EA app starts the game (turn it off in Options > Launch Options)

### Dead Space
- The slow first start message comes back if the last start of the pack was cut short

## 1.8.1

Mostly bug fixes. ModData is rebuilt once on the next launch, in every game. Nothing to delete.

### Bug fixes
- A crash or power cut while Frosty saves its settings can no longer lose your packs
- Shift and Ctrl+A no longer select mods hidden in folded categories, so Uninstall can't remove them by accident
- Text and mesh shader edits no longer get lost when an earlier mod only adds the same file to more places (found by wannkunstbeikor and Dyvinia)
- Mods that change the game's text in several languages no longer get two texts mixed up (found by shoushou1106)
- DAI and Garden Warfare 2: files that mods add to DLC and some other bundles now go in the order the game expects. The wrong order could crash the game (found by BreakfastBrainz2, Garden Warfare 2 untested)
- ModData is rebuilt when you change a mod inside a collection, a mod's .archive file, or a mod while ModData is being built
- The log warns when a collection leaves a mod out because its version changed
- A mod with a missing .archive file is left out instead of stopping the build, and the log names it
- The Mod Conflicts window no longer warns about bundle edit mods and the outfits they belong to, or about files that are the same in both mods

### New
- DAI: Combine Bundle Edits (experimental, on by default): when several mods change the same area, all their bundle edits now count. Before, only the top mod's did
- DAI: bundle edits now work in any load order, so you no longer have to place them first or last. Order still matters when mods change the same textures or meshes
- DAI: keep using the bundle edit files that come with your mods, since Frosty doesn't create missing ones. If something is missing in game, turn the option off in Options > Dragon Age Inquisition to compare
- Help > Resources: a new menu for links from the loaded game's modding communities, like Discord servers and guides. No links are included yet, so it stays hidden until a community adds theirs (idea from ɱετλτίκί)

### General
- The testers are now the Quality Assurance team: flowers 🌸, ɱετλτίκί and Padme4000 are QA Leads, and Naerys, Dani 🤠 and Toarie are QA Testers
- dduttonnc now goes by Tall Bear in the notes and credits. The GitHub links stay the same

### Dead Space
- The warning about mods another Frosty version left in the game's own files now also shows when there is no backup folder (tested on Steam, EA app untested)
- Frosty tells you before a new pack's first start that the screen can stay black for a minute or longer

## 1.8

DAI, DAV, MEA, Dead Space and NFS Unbound: ModData is rebuilt once on the next launch, nothing to delete. In other games, only packs with old-format .fbmods (most come with .archive files) are rebuilt once.

### New
- Delete Everywhere (right-click a mod): deletes it from Frosty, every pack and your input folders. Files go to the Recycle Bin. It warns first, can make a full backup before deleting, and shows a report after

### UI
- Mods made for another game version no longer open the Installation Report. Their description shows a warning box with both game versions instead (the report can be turned back on in Options > Mods & ModData)
- Remove Mod(s) is now called Uninstall Mod(s)
- Uninstalling a mod collection asks first and keeps the mods you had before it or that your packs use. Uninstalled mods go to the Recycle Bin
- Right-click an applied mod to disable or uninstall it
- Options has a sidebar with a search box in both layouts. The page with tabs is gone
- The Untested Profile warning uses short game names
- The About window and the loading screens show the Universal Frosty name and moon logo, in the colors of your theme

### QoL
- Update Profile SDK window: new Skip and Cancel buttons (idea from shoushou1106)
- Not Installed lists a mod once when it's in your input folders as a .zip and a loose file, in several folders, or downloaded more than once like Mod (2).fbmod. A new option picks which copy shows
- Input Mod Folders can be reordered. The top folder has the highest priority
- Restore From Backup shows the backup's age and what you'd lose (games, packs, categories) before you confirm
- Restore From Backup: new Mods Only button brings the mods back without touching your settings
- Backup file names include the time
- Add Pack and Add Separator: just type the name and press Enter
- Safety copies made before a restore are kept for 30 days
- Linux: safety copies go to your own Documents folder, and saving a backup inside the Proton prefix asks first (tested on a Steam Deck)
- Mods missing their .archive file can be moved to the Recycle Bin after a failed install

### Performance
- Removing, uninstalling or adding lots of mods at once is much faster, and so is the Resources tab
- The Mod Manager opens faster when your packs hold lots of mods

### General
- .daimod files are only mentioned when Dragon Age: Inquisition is loaded
- Crashes that left nothing in the log are now logged, and the next start adds any Frosty crash Windows recorded
- Launch warns you when CryptBase.dll is missing, before the game hangs or crashes. Antivirus can delete it (idea from shoushou1106)
- Battlefield 1 and Battlefield V have the Anti-cheat label and warning
- Mods in a .zip, .7z or .rar that are over 2 GB once unpacked now install, for every game

### DAI
- Hair mods that only show on Mesh Quality Ultra can show on every setting: new experimental option, off by default
- Fixed the game hanging in the background with no window when ModData's link to the game's files had become a plain folder
- A .daimod is only marked as made for your game version when every file it changes is proven to match, and its description says so
- No more DirectX 'CreateTexture2D' crash from converted .daimods like Blue Faction Uniforms in Haven (found by NoelMoonStone)
- A reconfigured .daimod now shows its new settings in game on the next launch

### DAV
- Linux (Steam): Steam no longer asks about 'custom arguments' when Veilguard's Launch Options already have -dataPath (untested on Linux)
- Veilguard settings have their own page: Options > Dragon Age The Veilguard
- Steam: new 'Skip Steam Restart' option, off by default. A last resort for the game closing right after launch when Steam runs in Windows compatibility mode. Launch asks about it when it finds that mode (untested on Steam)
- Combine Swap Mods (experimental, on by default): Frosty adds the bundles of every applied swap mod to the game's list, so you don't need a custom swap library. If a mod doesn't show in game, turn it off in Options > Dragon Age The Veilguard and make one
- Naerys's swap library guide opens inside Frosty now, with her screenshots (Help > Guides and the group's links). Help > Guides also links to Maze's in-depth guide
- New 'Repair Blurry Mod Outfits' option, off by default (Blur Fix on the Load Profile window): outfit mods that look blurry, smeared or ghosted in game with FSR, XeSS or frame generation on are repaired while mods are applied, and shadows a mod lost come back. Mod files aren't changed, only ModData (found by ɱετλτίκί, tested by ɱετλτίκί and flowersforthemachines)

### MEA
- Older texture mods with 4K upscales, like Suvi Tweak, no longer load forever before the main menu

### Dead Space
- Steam copies: Frosty starts Steam first if it's closed, so no more 'Unable to initialize SteamAPI'. The new 'Launch Steam First' option turns it off
- Mods that change the game's text now apply it, like DEAD SPACE - RE-ENGINEERED's difficulty and suit names

### SWBF2
- No more 'Index was out of range' crash from mods that add their own bundle (untested in game)
- No more crash when the EA app starts the game again by itself while mods are applied and a ModData file is in use

### NFS Unbound
- ModData is no longer rebuilt on every launch

### Bug fixes
- Rebuilding ModData that's already up to date no longer shows the swap mods warning twice
- A game you moved comes back with its packs when you pick its new folder, and Frosty says what gets deleted when you remove a game
- Scan no longer adds the original Dead Space (2008) in place of the 2023 one
- The Resources tab no longer freezes Frosty when 'Show conflicts only' is turned off
- The Applied ticks in the mod list follow the pack you pick right away
- DAV, Dead Space and NFS Unbound: applying mods no longer skips the game's encrypted startup files (found by shoushou1106)
- Removing a mod that changed the game's startup files now takes its changes out on the next ModData build
- Rebuilding the SDK works again for DAI and other older games
- No more empty strip under the description of mods without screenshots (found by AdamRaichu)
- Closing the Update Profile SDK window mid-update now stops the update first
- Uninstall Mod(s) (was Remove Mod(s)) now also deletes the mod's .archive files
- No more crash when launching a pack that still lists an uninstalled mod (found by flowersforthemachines)
- Installing or updating a mod no longer touches the .archive files of mods with similar names
- A broken or cut off .fbmod no longer keeps Frosty loading forever
- No more crash when adding a mod again whose old .archive file was left behind
- No more crash or lost mod when adding a file that's already in the Mods folder
- Create Collection no longer closes Frosty when you save over an existing .zip
- Export Pack now includes the .archive files some mods need, and collections, so the whole pack imports
- Export Pack is much faster
- Import Pack works again: it makes the pack instead of only installing its mods
- Packs with % or letters like é in the name can be launched, in DAI and MEA too
- The Not Installed drawer no longer sticks on 'Reading your input folders...' after you add a folder
- Linux: the Installation Report no longer freezes Frosty
- Linux: Launch starts Steam copies with mods again, DatapathFix no longer gets in the way (found by MrFreckle)
- Linux: rebuilding ModData works when the game's files are read-only
- Replacing an old-format .fbmod now rebuilds ModData. Packs that have one get theirs rebuilt once, for every game
- Windows 11 24H2 and later: no more silent crash while a game opens (a Windows taskbar bug)
- A mod missing its .archive file no longer makes the next mods in the same .zip fail too
- Diagnostic Logging names Windows 11 correctly
- No more Build/Rebuild ModData crash on a mod part that needs a plugin the game doesn't load. It's skipped with a warning
- SWBF2 and others: no more crash from a text mod when your copy of the game doesn't have that text
- Original theme: the version and the Discord links in the About window are readable again

## 1.7.9.1

SWBF2 and Star Wars Battlefront (2015) work again after the December 2026 game patches.

### Bug fixes
- SWBF2: no SDK rebuild needed after the December 2026 game patch (EA app only, Steam/Epic untested)
- SWBF2: mods that change meshes the patch updated apply again (EA app only, Steam/Epic untested)
- Star Wars Battlefront (2015): no SDK rebuild needed after the December 2026 game patch (EA app only, Steam/Epic untested)

## 1.7.9

Frosty has a new name and icon. Linux support is experimental, only for players who want to help test it. DAI: ModData is rebuilt once on the next launch, nothing to delete.

### New
- Linux (Proton, Steam Deck): applying mods should work now (experimental, only tested with DAV on a Steam Deck so far, for players who want to help test it)
- Linux: Scan finds your Steam games
- Linux: no Steam launch options needed any more. Remove the WINEDLLOVERRIDES one if you added it (not tested yet)
- New warning when two applied mods change the same outfit or character and would show as a mix of both. Turn one off or choose Ignore (Options > Mods & ModData, 'Warn About Mod Conflicts')
- Load Profile: 2 new layouts, Split View and Shelves, in the new Layout drop-down
- Load Profile (Split View and Shelves): make your own game categories and drag games into them. They fold, with Expand All and Collapse All buttons
- Supported Games button in the Load Profile window
- Input Mod Folders (experimental): mods in your download folders that aren't installed show in a Not Installed category. Double-click or right-click to install (Options > Mods & ModData)

### UI
- New name and icon: Universal Frosty Mod Manager and Universal Frosty Editor
- UI Version 2: with Categories off, the mod list has sortable columns
- The top left logo is the new moon, in your theme's colors
- UI Version 1: new Themes menu to pick a theme or switch UI version
- UI Version 2: the Theme drop-down can switch UI version too
- UI Version 2: subcategories in the category list fold, with Expand All and Collapse All buttons
- Options: smaller groups inside Main Window and Mods & ModData, and every group starts folded once except Launch
- UI Version 2: new Options layout with a sidebar and a search box
- UI Version 2: drag the category list's right edge to resize it (remembered)

### QoL
- Not Supported games always sit in their own locked category
- Drag category headers to put categories in your own order, or use Move Category Up and Down
- New 'Manual' sort in Load Profile: drag games into the order you want
- Mod tooltips and details show the mod's file name
- Right-click a mod and pick Show in Folder to find its file
- Option to have a mod clicked in Applied Mods found in Available Mods too (Options > Main Window, on by default)
- Input Mod Folders can be added, changed or removed one at a time
- Not Installed can open in a drawer that slides out on the left (right-click > Open in Drawer). Drag its edge to resize it
- Option to keep that drawer open all the time (Options > Mods & ModData)
- Right-click a mod > Remove Mod to remove it
- Categories with a newly installed mod show in bold with a *, and the mod has a 'New' badge, until you click it (Options > Main Window, 'Highlight New Mods')
- Click a column title in Available Mods to sort by it
- The Filter box filters as you type, and Esc clears it
- Applying a mod keeps your Filter text
- Clear New button clears every New mark at once
- Applying a mod clears its New mark
- Applied Mods right-click: Unapply, the same as the X button
- 'Don't warn me again for this game' on the Untested and anti-cheat warnings (Options to bring them back)
- Filters update by themselves when mods or your Input Mod Folders change
- Hold Shift while the Mod Manager starts to pick another game when Remember Profile is on
- Input Mod Folders can't be set to Frosty's own Mods folder

### Performance
- Sorting and filtering stay quick with hundreds of mods

### General
- Online-only games Frosty will never support (Garden Warfare, Anthem, NFS Edge, Battlefield 2042) show '(Not Supported)' and can't be loaded
- Games with anti-cheat that aren't 100% online, like Garden Warfare 2, load with a warning and an Anti-cheat label. Frosty never bypasses anti-cheat

### DAI
- Converted .daimod mods now work in DLC areas: complexions no longer freeze the Black Emporium, and retextures show in Trespasser
- Converted .daimod hair and other model mods no longer freeze the Black Emporium
- Converted .daimod textures no longer break up close, far away or on Low and Very Low texture quality
- A leftover 'Official Patch' by Bioware mod can't be applied. If it was applied, it's taken off with a message saying why
- Backup leaves it out and Restore no longer brings it back

### DAV
- Filter button to show only mods that need a custom swap library (when two or more are installed)
- Those mods also show in a Needs Custom Swap Library group at the top of Available Mods, and stay in their categories (UI Version 2: in the categories pane), with a link to Naerys's swap library guide. Right-click to rename it (Options > Main Window to turn it off)
- Warning on Launch when two or more of them are applied
- Dex Mods tab shows even without Dex, with a link to get it and a hint when it's empty

### Star Wars Battlefront (2015)
- Now a tested game, with no 'hasn't been tested' message (EA app only, Steam/Epic untested)
- Shows '(2015)' after its name so it isn't mixed up with the 2004 game

### Mirror's Edge Catalyst
- The offline fix is no longer included. Get it from xpawelsky's GitHub page (https://github.com/xpawelsky/me-catalyst-offline-menu-fix). Launch tells you when it's missing

### Bug fixes
- Stopping a mod apply (X or Esc) no longer crashes Frosty, and it asks first
- A mod for another game now says which game it's for when you add it
- Mods for another game in a game's Mods folder are moved to the right game's folder at startup
- Windows Defender is less likely to flag the Mod Manager as a Trojan when DatapathFix is installed
- Applied Mods: a mod dropped below the last mod moves to the bottom instead of leaving a stuck copy on screen
- UI Version 2: Plugins page details were too dark to read
- Double-clicking a small window's title bar, or just below it, no longer makes it jump to full screen
- Applied Mods (Top wins): a dragged mod lands where the line shows
- UI Version 2: the Resource column no longer shrinks when 'Show conflicts only' is turned off and on
- The main window no longer opens small in a corner after you closed it maximized
- Move to Category menus show the _ in names like _Graphics

## 1.7.8

DAI: ModData is rebuilt once on the next launch, nothing to delete.

### New
- New Backup and Restore tools under Advanced: save all your settings, or your settings and every mod, to one file and restore it later, even on a fresh install. Decryption keys are not included. They have their own Back Up Keys and Restore Keys
- New experimental UI Version 2 layout for the main window (Options > Theme > Layout). UI Version 1 stays the default

### UI
- Dragon Age Day: from December 1 to 4 Frosty wears a Dragon Age theme and opens with a countdown window. Turn either off in Options > Dragon Age Day, or tick 'Disable Dragon Age Day Theme' on the countdown window
- Four new Dragon Age themes to use any time (Options > Theme)
- New 'Font Size' option makes the Mod Manager's text larger or smaller, 70% to 200% (Options > Theme)
- New line icons from the Lucide set. The 'Icons' option (Options > Theme) has four more sets (Tabler, Phosphor, Material, Ionicons) and Original to go back
- New 'Floating Panes' option splits the Mod Manager into three windows (Options > Main Window, or the Tools menu)
- Much less ghosting when resizing a window from the left or top, and the top right corner can be grabbed. Turn off 'Smooth Window Resize' (Options > Main Window) to go back
- Column lines in lists are easier to see and grab. Turn off 'Column Dividers' (Options > Theme) to go back

### QoL
- Available Mods: make your own categories with the new 'Manual Mod Categories' option (Options > Main Window, or right-click the list)
- Manual categories can have subcategories, up to 5 levels deep, and their mods move right with them
- Available Mods: categories show how many mods they hold
- Available Mods: Skyhold and skyhold are one group now, and column widths and folded groups are remembered
- Applied Mods: categories (separators) fold and unfold and are remembered. Folding never changes the load order
- Expand All and Collapse All buttons in both mod lists and in Options
- The main window remembers its size and position
- Options: Interface is now four groups (Theme, Dragon Age Day, Main Window, Startup and Loading). Folded groups are remembered and the Filter box finds settings by the names you see

### General
- Frosty Editor changes now have their own notes

### DAI
- Outfit mods with stretched shadows, or parts that shoot out into long spikes, are fixed while mods are applied. Turn off 'Fix Stretched Mod Outfits' (Options > Dragon Age Inquisition) to go back
- Building ModData uses about half the memory and applies mods about twice as fast. Frosty also frees that memory when the build ends

### DAV
- Building the cache is about 4 times faster and Frosty starts faster
- Fixes the game closing right after launch with mods on some Windows 10 PCs. Turn off 'Veilguard Early Mod Loader' (Options > Launch) to go back

### Bug fixes
- Applied Mods: long mod names no longer run under 'High Priority'
- Settings changed in an older Frosty Mod Manager are no longer undone when this one starts
- ModData rebuilt by an older Frosty is rebuilt once, so this version's fixes apply

## 1.7.7.2

No need to delete Caches or ModData after updating.

### Bug fixes
- Desktop shortcuts: Frosty closes once the game is launched instead of staying hidden in the background
- If a hidden Frosty from 1.7.7.1 is still running, this version asks to end it when it starts
- Delete Cache asks to close the running game instead of a Mod Manager window that isn't on screen
- Frosty's memory use no longer climbs slowly while it sits idle

### QoL
- Only one Frosty Mod Manager runs at a time. Turn off 'Single Instance' in Options > Interface to go back
- New 'Post Launch Behavior' option (Options > Launch): Minimize, Do Nothing, Terminate or Minimize to System Tray

## 1.7.7.1

1.7.7 was taken down to fix a critical Dead Space issue. This version replaces it and has everything from 1.7.7.

Dead Space and DAV: ModData is rebuilt once on the next launch, nothing to delete.

### New
- New Create Desktop Shortcut (Tools menu and a button next to Advanced) starts a game with its mods without opening Frosty

### UI
- New Build/Rebuild ModData button next to Launch builds ModData without starting the game
- New Advanced button next to Launch to rebuild, open or delete ModData and to delete the cache. Both buttons can be hidden in Options > Interface
- The Load Profile window lists games by name, platform and folder. Pick Simple in its View dropdown for the old look
- Selecting an applied mod shows its description under the list, and hovering a mod shows a tooltip (turn off in Options > Interface)
- The Options window can be resized and has an Apply button that saves without closing it
- Long lines in the Log tab wrap. Turn off 'Wrap Log Text' (Options > Interface) to go back
- Every game gets the detailed cache window, and the cache and apply windows keep one height
- Discord links are back in the About window

### QoL
- Load Profile: new Quick Launch button starts the selected game with its mods without opening the Mod Manager
- Load Profile: new Open Folder button and CPU Threads dropdown, and Select is now called Load
- Scan in the Load Profile window also finds games in Steam libraries and the Epic Games launcher (Epic untested)

### Performance
- DAI, MEA and SWBF2: applying big plugin merges is much faster
- CPU Threads now defaults to all of the CPU's threads. A number you already saved is kept

### General
- Dead Space, SWBF2, Mirror's Edge Catalyst and NFS Unbound are now tested games, with no 'hasn't been tested' message
- The log is always saved to the Logs folder, and Tools > Open Log Folder opens it
- Automatic Log Cleanup is now on by default and deletes log files older than 14 days. Turn it off in Options > Logging to keep them
- Diagnostic Logging checks more before launch and logs more after a crash
- The detailed changelog is no longer in the download. It's still on GitHub

### DAI
- Building the cache is about 3 times faster
- The save patch can be picked on the Load Profile window, and the save patch question has Cancel and 'Don't ask again'
- Closing the DAI save patch question with the X now cancels the launch

### Dead Space
- Frosty offers to clean up files other Frosty versions left in the game folder, so a normal Steam launch is unmodded again (EA app untested)
- If another Frosty version put mods into the game files, Frosty explains how to repair the game, then rebuilds its cache and ModData
- Mods now load in game. Frosty starts the game from ModData (tested on Steam, EA app untested)
- No more SDK rebuild question, and ModData is no longer rebuilt on every launch
- ReShade, OptiScaler and ASI loaders in the game folder work when launching from Frosty (tested on Steam, EA app untested)
- Screenshots and presets that add-ons save go to the game folder, so deleting ModData keeps them

### SWBF2
- Plugins are back, and plugins made for Frosty 1.0.6.x load again (limited testing, EA app only, Steam/Epic untested)
- Replace an old DifficultyWeaponTableDataPlugin.dll with the new one, and copy Swbf2MergerPlugin.dll over from your old Frosty's Plugins folder
- Applying menu and frontend mods is much faster

### NFS Unbound
- Mods no longer overwrite the game's own files, initfs mods apply and the SDK is up to date (EA app only, Steam/Epic untested)
- If you applied mods with an older build, run Repair in the EA app, then delete the game's ModData folder

### Mirror's Edge Catalyst
- The game starts again with EA's servers shut down. Click OK on the server warning (EA app only, Steam untested)

### Bug fixes
- ModData is no longer rebuilt on every launch for games with no Update folder
- Half-made ModData (Frosty closed or crashed at the admin prompt) is repaired on the next launch
- A mod with a damaged icon or screenshot no longer goes missing or closes the Mod Manager
- Pack names with spaces, blank names or taken names no longer use the wrong ModData folder or close the Mod Manager
- A pack with / or \ in its name gets a new ModData folder. Delete the old one in Tools > Manage ModData
- Cancelling a launch no longer deletes ModData that was already finished
- DAI, MEA and SWBF2: the last value in some lists is no longer zeroed when the Editor saves or a plugin merges mods

## 1.7.6

### UI
- The Mod Manager Options page is sorted into groups: Launch, Mods & ModData, Logging, Interface, Performance and Updates. Saved settings are kept
- New Mod Manager look with five themes (Options > Interface > Theme): Dark (default), Light, Frosty, Dark Frosty and Original (the classic Frosty greys)

### QoL
- Frosty offers to end a game stuck in the background when you launch, or explains how in Task Manager (new 'Terminate Stuck Game' option, on by default)

### Performance
- The 'Applying Thread Count' option is gone. Applying mods uses CPU Threads and CPU Priority (Options > Performance), like the cache

### General
- ModData Build Log files now go in the Logs folder, one per build, instead of log.txt in the Frosty folder
- 'Print Log' is now called 'ModData Build Log'
- The Launch Platform plugin now waits for the game to exit before closing Steam and the EA app (EA app tested, Steam/Epic untested)
- New 'Automatic Log Cleanup' option (Options > Logging), off by default, deletes old Diagnostic Logging and ModData Build Log files

### DAI
- DAI Mod Manager's Patch.daimod is no longer installed as a mod. If 'Official Patch' by Bioware is in your mod list, remove it and apply again
- .daimod settings windows now work like DAI Mod Manager's, including on/off options, colour settings and dropdowns

### Bug fixes
- Having both the Launch Platform and DatapathFix plugins on no longer breaks the launch. DatapathFix wins (Steam/Epic only, untested)
- DAI and MEA: Steam copies are no longer asked to turn on the DatapathFix plugin. If it's on, turn it off in Options to get the Steam overlay back (untested)
- Long messages in the Installation Report window now wrap instead of being cut off

## 1.7.5

### UI
- The window shown while mods are applied now looks like the cache window and can show each step and what each CPU thread is doing
- New 'Progress View' option (Options) for the apply and cache windows: Detailed (default) or Simple (one line, as before)

### General
- The Launch Platform plugin is back: start the game through the EA app, Steam or Epic (off by default, Steam/Epic untested)
- Discord support links are hidden for now (the Frosty team's servers don't support this version)
- The download now includes README, PATCH_NOTES, the detailed CHANGELOG and these quick notes
- New 'Diagnostic Logging' option (off by default) writes a much more detailed log to the Logs folder, ready to send in

### DAI
- .daimod texture mods converted with the original Frosty no longer show rainbow or black noise (ModData rebuilds once, no re-import needed)
- When two mods change the same texture, only the winning mod's texture is used
- Mods that remove things from DLC and multiplayer areas now work there too (same one-time ModData rebuild)
- Mods that change small files packed inside the game's data now take effect
- Converted .daimods that match your game skip the 'different game version' warning. A short note names any file a later patch changed

### Bug fixes
- A plugin that fails at launch no longer closes the Mod Manager

## 1.7.4

### Performance
- DAI and MEA: applying mods is faster, most of all with many mods
- Launching with an unchanged mod list is quicker, and the log times each step of applying mods

### DAI
- DAI Mod Manager saves load again (Frosty asks first, change or undo in Options > Dragon Age Inquisition). Back up saves first: new saves then only load through Frosty

### MEA
- Now gets the Bioware Localization plugin 1.1.1.2 text fixes too (ModData rebuilds once)

## 1.7.3

### Performance
- New SDKs after a game patch are made much faster

### General
- No more deleting Caches or ModData after an update: Frosty rebuilds them itself when needed. Both are now version-controlled.
- Clearer message when a mod doesn't fit your game version
- DatapathFix plugin settings are now kept per game (Steam/Epic only, untested)

### DAI
- .daimod mods can be installed straight from a .zip, .7z or .rar
- The Bioware Localization plugin is now 1.1.1.2, so mod texts no longer go missing (mostly non-English)
- A broken .daimod no longer closes the Mod Manager

### DAV
- The EA app version no longer asks for a new SDK

### Bug fixes
- DAI and MEA: old-format mods are no longer cut short while loading
- DAI and MEA: the Dex menu no longer shows up when ReShade is installed
- Old mod collections no longer show the Dex icon
- DAI and MEA: Steam copies launch through Steam again (untested)

## 1.7.2

### DAI
- ModData is much smaller (about 7 GB down to 2 GB in one setup) and loads faster

## 1.7.1

### General
- Other games can be opened with an 'untested' note instead of being blocked

### DAI
- Replaced textures no longer sparkle or look pixelated

### MEA
- Now fully supported, and texture mods no longer hang when loading saves or changing areas

## 1.7

### General
- One Mod Manager for DAI and DAV
- Check for Updates looks at this fork's releases

### DAI
- Frosty no longer asks for a new SDK

### DAV
- Faster cache build and a new loading screen

### Bug fixes
- A mod that fails to load is skipped instead of closing the Mod Manager
