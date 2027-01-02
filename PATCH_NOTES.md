# Frosty Mod Manager patch notes

Notes for three Frosty programs, each with its own version numbers, newest first:

1. [Frosty by Tall Bear](#1-frosty-by-tall-bear): v1.0.6.4-dai.1 to v1.8.3
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

Frosty by Tall Bear is built on J-Lyt's Frosty, which is built on the original Frosty Toolsuite. The short version is in [QUICK_NOTES.md](QUICK_NOTES.md), and the full detail behind each change is in [docs/CHANGELOG.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/docs/CHANGELOG.md) on GitHub.

Frosty Editor changes have their own notes: [EDITOR_PATCH_NOTES.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/EDITOR_PATCH_NOTES.md) on GitHub.

# 1. Frosty by Tall Bear

One Frosty Mod Manager for Dragon Age: Inquisition (DAI), Dragon Age: The Veilguard (DAV) and Mass Effect: Andromeda (MEA), also tested with Dead Space (2023), Star Wars Battlefront (2015), Star Wars Battlefront II (SWBF2), Mirror's Edge Catalyst and Need for Speed Unbound (NFS Unbound). https://github.com/dduttonnc/FrostyToolsuite

3.0, not released yet
--------
UI:
- New Original layout (Options > Appearance, or the Themes menu): the look Frosty had before the themes, with every newer feature in it. Themes are greyed out while it's on, and your theme comes back when you pick another layout. Options and Load Profile keep their usual look, in the Original grays
- New Unreal layout (Options > Appearance, or the Themes menu): a dark working layout in the style of Unreal Engine 5. The load order is on top with columns for category, author and version. Your mods are below it as picture tiles or as a list, with a tab for the mods that are not installed yet. The details of the picked mod and the log stay open on the right. The panels can be resized, a button makes the load order or the mods use all the room, and another one puts the two lists side by side (idea from flowersforthemachines)
- The Unreal layout matches the one in the Editor: the same tabs, icons and text size, and the large logo in the upper left corner
- The tiles in the Unreal layout come in three sizes: Small, Medium and Large. Small is the default, with the name next to a small icon, so many more mods fit on the screen. The small arrow next to the tiles button changes the size (idea from flowersforthemachines)
- New Unreal theme, dark greys with blue. The Unreal layout starts with it and remembers its own theme, so your other layouts keep theirs. It works with every other theme too
- New Workbench layout (Options > Appearance, or the Themes menu): a plain working layout with two tables. Your mods are on the left with columns for author, version, In pack and link. The load order is on the right with a tick box per mod, and Resources is a tab next to it. The details of the picked mod and its files are below. New Category and Enable All are in the menu with the three dots. The lines between the panels and the columns can be dragged, and Frosty remembers the sizes
- New Workbench theme, slate greys with a steel blue. The Workbench layout starts with it and remembers its own theme too
- New Reset Layout at the end of the Themes menu. It puts the sizes and views of the layout you're in back the way they were on the first start, and with Floating Panes on, its windows too. The layouts share a few of these, like the column widths, so the others can change a little as well. Your mods, packs, categories, sorting and theme stay as they are
- The layouts have names now: Original, Modern Frosty (was UI Version 1, still the default), Workbench, Unreal and Defunct (was UI Version 2)

QoL:
- Right-click one or more mods and pick Apply to add them to the current pack. It does the same as the Apply Mod(s) button and works in every layout
- Right-click mods in Not Installed and pick Install and Apply to do both in one go. If one of them can't be installed, the others still are, and the Installation Report names the one that failed. If a file holds more than one mod, Frosty asks before it applies them all, since they can be versions of the same mod
- Enable All can be undone. A line under the load order says how many mods it turned on, and Undo turns the same ones off again
- The message about files that are gone from your input folders now names them

Bug Fixes:
- Mod Manager and Editor: a maximized window left an empty strip as high as the taskbar on a second monitor with its own taskbar. It fills the screen now, like on the main monitor
- Floating Panes: the top bar and the other two windows no longer cover each other after switching to a layout with a taller bar
- The text in the mod lists no longer turns bold after you switch tabs
- A mod you turn off with its tick box turns grey right away in the layouts that show it that way. Before, it only did after the list was drawn again

v1.9 (not released yet)
--------
UI:
- New Gamma slider (Options > Appearance) makes the colors of Frosty's windows lighter or darker, for monitors where the shades of a theme are hard to tell apart. The windows follow while you drag it, and Reset brings back the theme's own colors. It works with every theme and layout. Mod pictures keep their colors

QoL:
- The title bar, the About window, the logs and the crash report name the exact build, such as 1.9.1600 (57ed360b). That is the version with the number of commits and the Git commit. "+ local changes" means it was built with edits that aren't committed
- The title bar no longer shows the build date. Help > About still does
- If the drive your game is on stops answering for a moment while the game loads, Frosty waits and tries again by itself. If the drive still doesn't answer, a message names the drive and the file and has a Try Again button. Before, this ended in a long error

Performance:
- Changing the theme or the layout no longer gets slower and slower while the Mod Manager is open. It was worst with hundreds of mods, after scrolling through them
- Applying a mod while Resources is open no longer builds that tab twice

General:
- Launch Options no longer lists Origin, since EA shut it down in 2025 and replaced it with the EA app (EADesktop). If you still have Origin picked with Platform Launching on, it stays as it is and is marked as old
- After you press Rebuild on ModData that was already up to date, the log now says if the old one was any different. If it was, please send us the log
- Files that mods add are now listed in the same order every time ModData is built. Before, the order changed from build to build. What's in ModData stays the same, so nothing is rebuilt because of this

DAV:
- Some outfit and body mods no longer crash the game with ray tracing on. Their models have a part without any triangles, and the game can't handle that with ray tracing. Frosty gives each of those parts one tiny triangle while it applies mods, so older mods work without an update from their author. You won't see it in the game, and the mod files aren't changed. Turn it off with 'Fill Empty Mesh Parts' (Options > Dragon Age The Veilguard)
- If a model can't be corrected, the log names the mod
- New 'Fill In Missing IDs' option (Options > Dragon Age The Veilguard), off by default. Some older mods, like music mods for Arlathan and Dock Town, crash the game unless DAVExtender (DEX) is installed. Their files have no IDs on their lists, because Frosty only writes those since J-Lyt's December 2025 version. With the option on, Frosty fills them in while it applies mods. Nothing else in the mod changes. Mods with a DEX script still need DEX
- With the option off, the log says how many applied mods have no IDs and names the first five
- New 'Swap Library Group at the Bottom' option (Options > Main Window > Mod Lists), off by default. It moves the Swap Mods or Needs Custom Swap Library group from the top of Available Mods to the very bottom. Your load order stays the same
- Texture mods use less video memory, about 0.5 GB less with four large retexture mods on. They no longer get an extra streaming number that the game's own textures don't have. ModData is rebuilt once on the next launch
- Diagnostic Logging also lists the crash files that Veilguard saves in your Documents folder. Closing the game with Alt+F4 can leave the same exit code as a crash, and the log now says so
- Applying mods no longer stops with "Object reference not set to an instance of an object" when a mod adds a model or texture to a part of the game that has none of its own, like the empty cape and hair pieces in the character creator

Bug Fixes:
- Some mouse and window tools no longer crash Frosty with "Arithmetic operation resulted in an overflow" while the mouse is over one of its windows
- When two mods have the same title, only the one in your pack gets the check mark under Applied. The buttons that show only applied or only unapplied mods get it right too
- The Themes menu no longer opens and closes by itself until you move the mouse
- The numbers on the right of Applied Mods no longer disappear after you make the window or the list narrower. It happened with long mod names and came with 1.8.2
- Turning a mod on or off in a duplicated pack no longer does the same in the pack it was made from
- A drive that drops out while a game loads can no longer leave you with an incomplete cache, which would hide some of the game's files from your mods. The same goes for a full drive while the cache is being saved
- DAI, DAV, MEA and Dead Space: a translation, or any mod that replaces a game's whole text file, now works together with mods that change single lines of the same text. Before, one of the two was left out, and with the translation loaded last most of the text went back to the game's own language. If both change the same line, your load order decides (tested with DAI text files only, reported by Padme4000)

v1.8.3 - 2026.12.30.2
--------
Hotfix for the freeze and crash while the mod list scrolls. DAV, Dead Space and NFS Unbound: ModData is rebuilt once on the next launch, other games keep theirs.

Bug Fixes:
- The Mod Manager no longer freezes or crashes when you apply or filter mods while Available Mods is still scrolling. This came with the faster mod lists in 1.8.2 (found by Persephone)
- Dragging the scroll bar in Applied Mods no longer lags with hundreds of mods applied, and the list no longer jumps to other mods after you apply, move or remove one. Both came with 1.8.2
- DAV and Dead Space: voice mods no longer make voices go missing. When mods changed voice files from more than one of the game's install folders, some of them were saved in the wrong folder and the game couldn't find them
- Dead Space: a voice mod no longer drops other voice lines from the game's lists. A voice file that is in several lists is now changed in all of them

v1.8.2 - 2026.12.28.2
--------
Mostly for Battlefront II, plus faster mod lists for every game. Battlefront II's ModData is rebuilt once on the next launch, other games keep theirs.

Bug Fixes:
- The Battlefront Expanded Instant Action Collection no longer crashes the game before the main menu. It now reaches the menu, and short matches on Tatooine, Endor and the Death Star worked with all three big Battlefront Expanded collections on. We couldn't test it further than that. It also needs the new More Model Memory option, see SWBF2 below
- SWBF2: the cause of that crash was an accented letter in a mod's file names, and it could hit other mods too. It only happened when Windows uses UTF-8 or some Asian languages for all programs. Both big Battlefront Expanded collections had it, because of the é in Hero - Padme's file names
- Launch Platform no longer stops the launch when the platform you picked isn't on your PC. The log says so and the game starts without it
- The files DatapathFix leaves in the game folder (.orig.exe, .orig.par, .old and tmp) are now cleaned up at every launch, for Epic copies too. The game's own exe is put back first. If a store repair already made a new one, the old one is moved to Frosty's Backups folder (Steam/Epic untested)
- Turning DatapathFix off in Options puts the game's own exe back right away. Before, that only happened the next time Frosty started, so the next launch could hang or start the game without mods (found by Persephone)
- Launch Platform no longer waits forever at "Waiting for...". After 3 minutes without the launcher or the game, Frosty stops waiting and the log says why. Cancel also works while the game is starting (found by Persephone)
- Linux: a ModData folder made by another Frosty version, like the Frosty Linux Patch, is now rebuilt. Before, Launch stopped with an error until you deleted the folder

QoL:
- Frosty now stops applying mods when the game's drive gets down to 10 GB free, and deletes the unfinished ModData so you get the space back. Before, a full drive ended in a crash. If the mods can't fit, it says so before it touches your ModData. Change the limit or turn it off with 'Keep Free Space on the Drive' (Options > Mods & ModData)
- Installing a mod that doesn't fit on the drive with your Mods folder now says how much space it needs
- A damaged or password protected archive gets a clear message instead of a technical error
- If updating a mod fails part way, for example because its file is locked, the version you had stays installed
- When you click Launch while the game is still running, you can now end it without launching it again (End Game Only). The question used to offer only end and launch
- If a game is stuck while closing, Frosty now says so and what to do: wait a minute, try again, then restart the PC. Before, it said the game didn't close and could ask for admin rights that don't help. The Diagnostic Logging file shows the reason
- If the EA app is stuck and the game doesn't start within a minute, Frosty now asks if it should restart the EA app and launch the game again. If the EA app is only updating or signing in, pick Keep Waiting. This works when Launch Options are set to EADesktop (Battlefront II copies from the EA app have that by default now)

Performance:
- Big mods in .7z, .rar and .zip files install much faster, because the archive is now unpacked once. Before, a .7z with many mods was unpacked again from the start for every file in it
- SWBF2: big packs write much less data when you apply them. Files that many parts of the game share are now written once instead of once for each part, so ModData is smaller too. In our test, all three big Battlefront Expanded collections together took under a minute and 9 GB. Before, two of them took almost three minutes and 45 GB
- Switching the layout or the theme is much faster, especially with many mods or big input folders
- UI Version 2 with Categories turned off no longer slows the whole window down after you switch to it. It built every row of the mod list at once, now it only builds the ones you see
- Sorting and filtering many mods no longer gets slower after leaving UI Version 2
- Applied Mods only builds the rows you see too, which helps with long load orders
- The settings are no longer saved once for every ticked mod each time the Applied Mods list is drawn
- Dragging the scroll bar through a long mod list is much smoother, also with every category open
- The scroll bar no longer changes size and jumps around while you scroll, sort, switch the layout or open and close the Not Installed drawer
- Expand All and Collapse All no longer stall with many mods, and they always include Not Installed
- An opened mod collection stays open when you scroll past it

General:
- DatapathFix now turns itself off for copies that load mods without it: EA app copies, Steam copies of DAV and Dead Space, DAI and MEA Steam copies that launch through Steam, and Steam copies on Linux when Frosty is added to Steam as a non-Steam game. It happens once per game and the log says so. To use it anyway, turn it on again in Options > DatapathFix Options (Steam untested)
- Epic copies and other Steam copies on Windows keep DatapathFix, since the EA app starts them without mods otherwise. The EA app can also install Epic copies, and those look like EA app copies. So if the Epic Games Launcher is on your PC, Frosty changes nothing and DatapathFix still asks its question
- When DatapathFix is turned off by itself, Launch Platform is turned off with it if both were on. It was skipped before, and would start closing your launchers now

SWBF2:
- If Battlefront II freezes on its loading screen or characters are invisible with a very big collection, like the Battlefront Expanded ones, turn on the new More Model Memory option (Options > Star Wars Battlefront II). It's off by default, because only very big packs need more memory for models than the game sets aside. You don't need a separate memory mod or a changed initfs file. It only ever raises the limit, so a memory mod with a higher number keeps its own. ModData is rebuilt when you change it
- EA app copies: mods now also load the first time the EA app starts the game. The EA app often starts Battlefront II twice, and the first start had no mods. Frosty turns on 'Platform Launching Enabled' and 'Keep Platform Launched' with EADesktop once for this. If you had changed those options yourself, they stay as they are. You can turn them off in Options > Launch Options, and they stay off
- With these options on, Frosty restarts the EA app at every launch. Steam and Epic copies don't change. If the Epic Games Launcher is on your PC, Frosty can't tell the copies apart and changes nothing, so turn the options on yourself

Dead Space:
- The message about a slow first start comes back if you closed the game early that time, because the shaders may not be finished. It stops once the pack has run for three minutes. Before, it came only once per pack
- If you click Launch while Dead Space is still in that slow start, the question says so, since a black screen is normal then

v1.8.1 - 2026.12.27.2
--------
Mostly bug fixes. ModData is rebuilt once on the next launch, in every game. Nothing to delete.

Bug Fixes:
- Settings are now saved to a new file first, which then takes the place of the old one. Before, the settings file was emptied at the start of every save, so a crash or power cut at that moment could lose all your packs
- Selecting mods with Shift or Ctrl+A in Available Mods no longer also selects the ones inside folded categories. Before, Uninstall removed those hidden mods too
- A mod that edits a game text or mesh shaders keeps its edits when a mod earlier in the load order only adds the same file to more places in the game. Before, the edits were lost without a word in the log (found by wannkunstbeikor and Dyvinia)
- Mods that change the game's text in several languages no longer get two texts mixed up. Before, one text could now and then end up with the data of another (found by shoushou1106)
- DAI and Plants vs Zombies Garden Warfare 2: new textures, meshes and other files that mods add to some bundles (in DAI the DLC, item pack and multiplayer ones) now go in the order the game expects. The wrong order crashed Garden Warfare 2 on the loading screen (found by BreakfastBrainz2, Garden Warfare 2 untested)
- Changing a mod that is inside a collection, only the .archive file of an old-format mod, or a mod file while ModData is being built now rebuilds ModData. Before, Frosty said ModData was up to date and kept the old version of the mod until you rebuilt it yourself
- Collections: the log now warns when a mod is left out because the collection was made with another version of it. To use the new version, make the collection again
- An old-format mod whose .archive file is gone no longer stops the build. The mod is left out and the log names it
- The Mod Conflicts window no longer warns about a bundle edit mod and the outfit mods it belongs to, like the Main Bundle Edit of Dress Up at the Winter Palace. A bundle edit only says where the game loads a file, so nothing of the outfit is replaced. Files that are the same in both mods no longer count as a conflict either

New:
- DAI: new 'Combine Bundle Edits' option, experimental and on by default (Options > Dragon Age Inquisition). Many character and outfit mods come with a bundle edit, which changes the list of bundles an area of the game loads. When several applied mods change the same area, Frosty now uses all their bundle edits together, DLC areas included. Before, only the edit of the mod that wins the load order counted, so characters from the other mods could lose their body, hair or clothes
- DAI: bundle edits now work in any load order, so you no longer have to place them first or last. Order still matters when mods change the same textures or meshes
- DAI: you still need the bundle edit files that come with your mods, so keep them applied. Combine Bundle Edits only combines the edits your mods bring. It doesn't find or create missing ones, so a character that no applied mod has a bundle edit for can still lose their body or clothes
- DAI: Combine Bundle Edits doesn't change the mod files. The log lists what each mod adds and how many bundles each combined area has. Converted .daimods and other old-format mods count too, but that is only tested with made-up ones. It may not work with all mods: if something is missing or an area won't load, turn it off to compare. Changing the option rebuilds ModData
- Help > Resources: a new menu for links from the loaded game's modding communities, like Discord servers, wikis and guides. No links are included yet, and the menu stays hidden until the loaded game has some. Communities can add theirs with a small text file, see _Example.txt in the CommunityLinks folder. Only https links work, and Frosty shows the full address and asks before it opens one (idea from ɱετλτίκί)

General:
- The testers are now the Quality Assurance team, credited in the README and the About window: flowers 🌸, ɱετλτίκί and Padme4000 are QA Leads, and Naerys, Dani 🤠 and Toarie are QA Testers
- dduttonnc now goes by Tall Bear in the notes and credits. The GitHub links stay the same

Dead Space:
- Frosty now warns whenever the game's own files have mods in them from another Frosty version, also when its backup folder was moved, deleted or never made. If you see it, repair the game in Steam or the EA app, then start Frosty again. An old backup folder next to clean game files no longer triggers the warning (tested on Steam, EA app untested)
- Frosty shows a message before a new pack's first start. Dead Space prepares its shaders again for every new pack, so the screen can stay black for a minute or longer. Later starts are faster. Turn the message off with "Don't ask again" or in Options > Dead Space

v1.8 - 2026.12.23.2
--------
DAI, DAV, MEA, Dead Space and NFS Unbound: ModData is rebuilt once on the next launch, nothing to delete. In other games, only packs with old-format .fbmods (most come with .archive files) are rebuilt once.

New:
- Delete Everywhere: right-click one or more mods (applied, installed or Not Installed) to delete them from the Mod Manager and from your input folders, archived copies included. A warning lists every file first, with Yes, No and Back Up First, which saves a full backup and then deletes. The mod is taken out of every pack first, and the files go to the Recycle Bin (the trash on Linux, untested there). Other versions of the mod, files with the same name but different content, and archives that also hold other mods are left alone. A report lists what was and wasn't deleted. The warning and the report can be turned off, and 'Show Turned Off Warnings Again' (Options > Mods & ModData) brings them back

UI:
- Mods made for a different version of the game no longer open the Installation Report when you add them. They keep the yellow warning triangle, and the Description tab and the description under Applied Mods now show a warning box that says the mod was made for an earlier or newer version of the game, or for DAV another store's copy, and there could be issues, with both game versions. To get the report back, turn on 'Report Mods Made for Another Game Version' (Options > Mods & ModData)
- Remove Mod(s) is now called Uninstall Mod(s), in the right-click menu too. It still only deletes Frosty's own copy, so a mod that is also in an input folder goes back to Not Installed
- Uninstalling a mod collection no longer deletes mods you had installed before it or that one of your packs lists. Before, every mod inside it was deleted for good, your own copies too. Frosty now asks first and says how many mods go and how many stay. Delete Everywhere keeps those mods too. For a collection you added with an older version, Frosty can only tell which mods your packs use
- Uninstalled mods now go to the Recycle Bin (the trash on Linux, untested there), and the log lists every file. If the Recycle Bin can't take a file, it's deleted like before
- Applied Mods right-click menu: new Disable (or Enable) and Uninstall, next to Unapply. Tooltips say where the mod ends up
- Options uses the sidebar layout in UI Version 1 too: groups on the left under a search box, the picked group's settings on the right. The page with tabs and the 'Options Sidebar' setting are gone
- The ? above the description box in Options shows a tooltip, so it no longer looks like a button that does nothing
- The Untested Profile warning lists the tested games by short name (DA:I, DA:V, MEA, DS, SWBF, SWBF2, MEC and NFS:U) instead of their full names
- The About window and the loading screens show the Universal Frosty name and moon logo, in the colors of your theme

QoL:
- Update Profile SDK window: a Skip button keeps the current SDK (only when there is one), and a Cancel button stops the update while Frosty reads the game. Before, the only way out was closing the window (idea from shoushou1106)
- Input Mod Folders: a mod that's in your folders more than once, like a .zip and the mod you unpacked from it or copies in several folders, is now listed once in Not Installed. The new 'Duplicate Mods in Input Folders' option (Options > Mods & ModData) picks Show Duplicates, Only Show Archived Mods or Only Show Unarchived Mods (the default). Copies count as the same mod when file name, title and version match, so other versions stay listed. A number your browser adds to a repeated download, like Mod (2).fbmod, is ignored, and the newest file is the one shown. The drawer says how many copies are hidden
- Input Mod Folders window: the folders are numbered in priority order, 1 is the highest, and can be reordered with Move Up, Move Down, Alt+Up and Alt+Down or by dragging. When the same mod is in several folders, Not Installed shows the copy from the higher folder
- Restore From Backup has its own window now. It shows how old the backup is and lists what you have now that the backup doesn't: games, packs, Load Profile categories and settings made since. Restore Everything still takes those away, and they stay in the safety copy it makes first
- Restore From Backup: a backup with mods in it has a new Mods Only button. It copies the mods back and leaves every setting as it is: the game list, packs, load orders and categories
- Backup file names now include the time, so a second backup on the same day doesn't get the first one's name
- Add Pack, Rename Pack and Add Separator: type the name right away, Enter confirms and Esc cancels
- Restore From Backup keeps every 'Settings before restore' safety copy from the last 30 days, plus the newest 10. Before, only the newest 10 were kept, so a run of restores could delete the copy from before the first one
- Linux (Proton): 'Settings before restore' safety copies are now saved to Frosty Backups in your own Linux Documents folder. Before, they went inside the Proton prefix Frosty runs in and were lost if that prefix was deleted or replaced. Copies already inside the prefix are moved when Frosty starts. The Save and Open windows for backups and key backups start in your Linux Documents folder, and saving inside the prefix asks first. Tested on a Steam Deck
- Mods that can't be installed because their .archive file is missing can now be moved to the Recycle Bin (the trash on Linux) right after the Installation Report, since they have to be downloaded again. A .zip, .7z or .rar is only offered when it holds nothing but those mods, notes and pictures, and nothing in Frosty's Mods folder is touched

Performance:
- Removing, uninstalling or adding many mods at once is much faster, also with the Resources tab open, where it could take minutes with a couple of hundred mods. The Resources tab itself opens much faster with lots of mods applied
- The Mod Manager opens faster after a game is picked when your packs hold many mods

General:
- .daimod files are only mentioned when Dragon Age: Inquisition is loaded: the Install Mod window only offers them there, and the Input Mod Folders description and Diagnostic Logging no longer name them
- When the Mod Manager launches a game that needs Frosty's CryptBase.dll (every game except DAI) and it's missing from both Frosty's ThirdParty folder and the game folder, a box now says so before mods are applied, with Cancel and Launch Anyway. The log warns too. Without it the game won't load mods and can hang in the background or crash. Antivirus programs sometimes delete it (idea from shoushou1106)
- Battlefield 1 and Battlefield V now have the Anti-cheat label and the warning before mods are applied, because they use EA's anti-cheat
- Frosty 1.7.7.1 to 1.7.8 and the early 1.7.9 test builds came with the Mirror's Edge Catalyst offline fix in ThirdParty\MecOfflineFix, and some antivirus programs flag it. When the new version is installed over an old one, Frosty now deletes that old copy at startup. xpawelsky's own release of the fix, if you put it there yourself, and the fix in the game folder are left alone. If Frosty can't delete it, the log asks you to delete the folder yourself
- An error Frosty can't recover from, like a crash inside Windows' own code, is now written to the log before Frosty closes. Frosty also checks the Windows event log at startup, and when Frosty crashed since the last run, the log gets a warning with the details
- Mods inside a .zip, .7z or .rar that are bigger than 2 GB once unpacked now install, for every game. Before, Frosty unpacked the whole mod into memory, which can't hold more than 2 GB, so the install failed. Big mods are now written straight to disk, and a mod over 512 MB is checked from its first 1 MB only

DAI:
- Most hair mods only replace the most detailed version of the hair, so the game's own hair shows below Mesh Quality Ultra and on characters further away. The new experimental 'Fix Hair Mods That Need Ultra' option (Options > Dragon Age Inquisition, off by default) copies the mod's hair into every detail level while applying mods. It doesn't repair the mod files, it only changes ModData. When it's off and Frosty finds such a hair mod, it asks whether to turn it on. Only tested with a few hair mods so far, so feedback helps
- If the game's Data or DLC folder inside ModData is a plain folder instead of a link to the game's files, Frosty now replaces it with the link. Before, the game sat in the background with no window
- Installing a .daimod only marks it as made for your game version when every game file it changes can be checked and is exactly the copy the mod was made from. Before, files that couldn't be checked were skipped, so a mod could be marked as matching without proof. Other mods keep the yellow warning triangle. A mod that matches says so under '(Converted from .daimod)' in its description: 'The game files it changes match your game, but later patches could still affect it.'
- Some converted .daimod mods crashed the game with a DirectX error ('CreateTexture2D ... failed with E_INVALIDARG'), for example Blue Faction Uniforms in Haven. Since 1.7.9, a texture that a mod lists for an area the game doesn't keep it in got its header there without the picture data. Frosty now leaves the texture out of those areas, as the game does (found by NoelMoonStone)
- ModData is rebuilt on the next launch after you reconfigure a .daimod or install it again. Before, the game kept the old settings until ModData was rebuilt by hand

DAV:
- Linux (Steam): when Veilguard's Launch Options in Steam already have -dataPath for the pack you launch, Frosty starts the game without arguments, so Steam no longer asks about 'custom arguments'. Without them, the log shows the line you can add to skip that question. Untested on Linux
- Veilguard settings have their own page: Options > Dragon Age The Veilguard. Early Mod Loader moved there from Options > Launch
- New 'Skip Steam Restart' option for Steam copies (Options > Dragon Age The Veilguard, or on the Load Profile window), off by default. It's a last resort for the game closing right after launch with mods when Steam runs in Windows compatibility mode and the Early Mod Loader didn't help. It puts a steam_appid.txt in the game folder so Steam doesn't restart the game, and the Steam overlay may not show. Turning it off removes Frosty's file on the next launch. The real fix is taking Steam out of compatibility mode. Untested on Steam
- When Steam runs in Windows compatibility mode, Launch and Quick Launch ask whether to turn on Skip Steam Restart. No launches the game as before, and 'Don't ask again' stops the question. Untested on Steam
- The Log tab says when the Early Mod Loader is off. Diagnostic Logging also shows the loader setting, whether the game loaded the loader, and any Windows compatibility mode set on Steam, the EA app or Epic or active in the game (Steam and Epic untested)
- The Early Mod Loader tips say some Windows setups need it, instead of naming only Windows 10
- New 'Combine Swap Mods' option, experimental and on by default (Options > Dragon Age The Veilguard). Swap mods change the game's root description file to add their bundles (most often outfit, hair and character swaps, but also some animation and lighting mods), and before only the bundles of the mod that wins the load order were used, so the others could turn bodies invisible unless you made a custom swap library. Frosty now adds the bundles of every applied swap mod to the game's list while applying mods. The winning mod's list comes first, so a custom swap library placed where it wins keeps its order. It may not work with all mods: if one doesn't show in game, turn the option off and make a custom swap library (Help > Guides). The mod group is called Swap Mods while it's on, its tooltip and the warning say the applied ones are combined, and the guide link moves off the group's header (it stays in the group's right-click menu, the warning and Help > Guides). Changing the option rebuilds ModData
- Naerys's guide to making a custom swap library opens in its own window inside Frosty now, instead of in the browser. It has her screenshots (click one to see it full size) and a link to her online copy. The new Help > Guides menu lists it, and the 'How to make a custom swap library' links next to the group, in its right-click menu and in the warning open it. Thanks to Naerys (aka NaerysDellamorte) for letting us include it. Short Frosty notes next to her links say how the guides she links to fit this Frosty
- Help > Guides also links to Maze's in-depth guide to library mods and bundles, which opens in your browser. Guides are grouped under the game they're for, All Games and Mod Manager
- New 'Repair Blurry Mod Outfits' option (Options > Dragon Age The Veilguard, or Blur Fix on the Load Profile window), off by default. Outfit mods made with older Editors can look blurry, smeared or ghosted in game, most of all with FSR, XeSS or frame generation on: jewelry fades, thin parts trail behind the body and body paint smears. Every mesh carries depth copies of its parts that the game draws before it draws anything else, and it only draws one when it ships the shader the mod links that material to together with that exact kind of copy. Changing the shaders in the Editor used to leave the copies as they were, so those parts dropped out and the upscaler had nothing to place them by. Set it to Yes and Frosty rebuilds the depth copies of the meshes a mod changes while applying mods, so they match the links again, and fills copies that hold nothing, which brings back a shadow a mod lost. Mod files are never changed, only ModData, and a mesh that already draws the way the game does is left exactly as it is. The ModData Build Log (Options > Logging) lists what was repaired and what couldn't be. Diagnostic Logging also names the meshes that were left alone. Changing the option rebuilds ModData. More than 30 mods have been repaired with it so far (found by ɱετλτίκί, tested by ɱετλτίκί and flowersforthemachines)

MEA:
- Older .fbmods that make a texture bigger than the game's own, like Suvi Tweak's 4K textures, no longer load forever before the main menu. Frosty 1.7.1 to 1.7.9.1 had this problem

Dead Space:
- New 'Launch Steam First' option for Steam copies, on by default (Options > Dead Space, or the Load Profile window). If Steam is closed, Frosty starts it and waits until it's signed in before it launches the game, so the game no longer stops with 'Unable to initialize SteamAPI'. If Steam is already running, there is no wait. 'Longest Wait for Steam' sets how many seconds Frosty waits at most (60 by default). If Steam often updates itself on start, set a longer wait
- Mods that change the game's text now apply it, like the new difficulty and suit names in DEAD SPACE - RE-ENGINEERED. Before, building ModData crashed on them. The Bioware Localization plugin now loads for Dead Space in the Mod Manager (not in the Editor yet)

NFS Unbound:
- ModData is kept between launches. Before, it was rebuilt on every launch, even when nothing had changed

Bug Fixes:
- Build/Rebuild ModData: answering Yes to 'Rebuild it anyway?' no longer shows the swap mods and anti-cheat warnings a second time
- A game you moved keeps its packs. When Frosty can't find it at the start, picking its new folder no longer lists your other games twice or closes Frosty, and Add and Scan bring the game back with its packs. The question, and Remove on the Load Profile window, now say that removing a game deletes its packs, load orders and mod categories
- Scan no longer adds the original Dead Space (2008) in place of Dead Space (2023). It only adds a folder that has the game's data in it
- Resources tab: turning off 'Show conflicts only' no longer freezes Frosty for minutes, and the box stays off when you switch tabs and come back, until Frosty is closed. Clicking a row no longer rebuilds the whole tab, and the tab only draws the rows on screen, so it stays quick with thousands of resources
- Picking another pack updates the Applied ticks and In pack badges in the mod list right away. Before, mods could still show the last pack's
- DAV, Dead Space and NFS Unbound: applying mods no longer skips the game's encrypted startup files. Frosty opened them with the game's key when loading but not when applying, which could break mods that need them (found by shoushou1106)
- Build/Rebuild ModData puts the game's own initfs_win32 back after a mod that changed it is removed. Before, the modded copy stayed until ModData was deleted
- Rebuilding the SDK works again for DAI and other games that used the original Frosty's search patterns. It stopped with 'Unable to find the first type info offset'
- A mod with no screenshots no longer shows an empty strip under its description (found by AdamRaichu)
- Manage ModData no longer closes Frosty when a folder can't be deleted, and greyed out buttons like Apply Mod(s) are easier to read in the Dark theme
- Closing the Update Profile SDK window while it's reading the game now stops the update first. Before, the window closed but the update kept running in the background while Frosty carried on loading
- Uninstall Mod(s) (was Remove Mod(s)) now also deletes the mod's .archive files from the Mods folder. Before, they were left behind. A file that another installed mod or collection still uses is kept
- A pack that still lists a mod you uninstalled while another pack was open no longer closes Frosty when you launch, build ModData, open the Resources tab or the mod's Details, or create a collection. Export Pack no longer fails on it either. The mod is left out, and the log names it when you launch or export the pack (found by flowersforthemachines)
- Installing a mod no longer copies, and installing a new version no longer deletes, the .archive files of other mods whose names start the same way
- A file named .fbmod that isn't a mod, like a saved web page or a broken download, no longer keeps Frosty loading forever. It's skipped, and the log names it. An .fbmod whose download was cut off now gets a warning, because some of its changes would be broken in game
- Adding a mod again after removing it no longer crashes Frosty when an older version left its .archive file in the Mods folder
- Adding a mod file that's already in Frosty's Mods folder, or one named like a mod inside an installed collection, now shows a message. Before, Frosty crashed, and in the first case the mod was deleted
- Create Collection: saving over an existing .zip no longer closes Frosty, clicking Cancel in the save window and saving again no longer puts every mod in twice, and a collection with letters like é in a mod's file name can be installed once you export it again
- Export Pack now includes the .archive files that older .fbmods and converted .daimods need, and the mods inside any collection in the pack. Before, they were left out, so importing the pack stopped with 'Mod is missing the archive component' or skipped the collection. Packs exported with an older version are still missing them, so export them again
- Export Pack is much faster: mods are stored in the pack as they are instead of being compressed again, which saved almost no space
- Import Pack works again: it makes the pack, with its enabled mods in the same order, and tells you when some of them couldn't be installed. Before, it installed the mods, said 'Failed to read Archive' and made no pack. A pack with mod files that have letters like é in the name has to be exported again
- Packs with a % in the name (like Test50%) or with letters like é or Cyrillic now build and launch. Before, a % stopped the build with 'One or more symbolic links could not be created', such letters did the same on PCs without Windows' UTF-8 option, and DAI and MEA closed right after starting with them. A game folder with a % or such letters in its path and a Frosty folder with & in its path now build too. A pack with such letters builds its ModData once more, in a folder with plain letters: delete the old one in Tools > Manage ModData, and if you put -dataPath with the old name in Steam's Launch Options, change it there. Not tested in game on a PC without the UTF-8 option
- The Not Installed drawer no longer stays on 'Reading your input folders...' after you add an input folder or click Read Again. Before, the drawer kept its old list until Frosty was restarted
- Linux (Proton): the Installation Report shown after adding a mod with a warning could freeze Frosty, so nothing could be clicked and Frosty had to be closed. Proton's gamepad helper (Xalia) caused it. Frosty now closes that helper for its own session and its windows no longer answer the helper's requests. To keep the helper, add FROSTY_KEEP_XALIA=1 to Frosty's Launch Options in Steam.
- Linux (Proton): the Launch button starts Steam copies with mods again when DatapathFix had been turned on. Its first-launch question says Steam copies need it, but on Linux it stops Frosty from launching through Steam. Frosty now skips the question for Steam copies on Linux and turns DatapathFix off once if it was on. You can turn it on again in Options > DatapathFix Options. To start the game with mods from Steam itself, add -dataPath "ModData/Default" to its Launch Options in Steam, with your pack's name instead of Default. SWBF2 works with DatapathFix off, other games are untested (found by MrFreckle)
- Linux (Proton): rebuilding or deleting ModData no longer fails when the game's files are read-only
- Replacing an old-format .fbmod (most come with .archive files) with a changed one of the same version now rebuilds ModData. Packs with old-format .fbmods have their ModData rebuilt once because of this, for every game
- Windows 11 24H2 and later: Frosty could close with no message and no crash log, most often while a game was opening. A bug in Windows' taskbar code (explorerframe.dll) crashed it when Frosty's taskbar button was set up. Frosty now shows its progress on the taskbar its own way, without the call that crashes
- Installing a .zip, .7z or .rar where one mod is missing its .archive file no longer says the same about the mods after it. .archive files are found in any letter case, and a mod in a folder with '.fbmod' in its name is no longer turned away
- Diagnostic Logging names Windows 11 correctly. It showed Windows 10 on Windows 11 PCs
- Build/Rebuild ModData no longer crashes on a mod with a part only a plugin can apply when that plugin isn't loaded for the game. The part is skipped and the log names it. A text change for a text table the game doesn't have is skipped the same way
- SWBF2 and other games: a mod that changes the game's text no longer closes Frosty while mods are applied when your copy of the game doesn't have that text. That part is skipped and the log names it
- SWBF2, Battlefield V and Star Wars Squadrons: a mod that adds its own bundle no longer closes Frosty with 'Index was out of range' when mods are applied (untested in game). Neither does a mod that needs another mod's bundle when that mod isn't applied: that part is skipped, and the log says so
- A ModData file that is still in use no longer crashes the Mod Manager while mods are applied. In SWBF2 this could happen when you had Frosty end the game while it was still signing in: the EA app then starts it again by itself a moment later. Frosty now ends it once more, waits up to 10 seconds for the file, and asks what to do if it stays in use
- Launch Platform: when a launch is stopped, for example because a ModData file is in use, Frosty no longer keeps waiting for a game that wasn't started
- Original theme: the version and the Discord links in the About window are readable again

v1.7.9.1 - 2026.12.10.2
--------
SWBF2 and Star Wars Battlefront (2015) work again after the December 2026 game patches.

Bug Fixes:
- SWBF2: Frosty comes with an SDK for the December 2026 game patch, so it no longer asks to rebuild it (made from the EA app copy, Steam/Epic untested)
- SWBF2: rebuilding the SDK works again after the patch. It used to stop with 'Unable to find the first type info offset' or fail at Creating SDK
- SWBF2: mods that change meshes the December 2026 game patch updated (mostly on Geonosis and Felucia, and props) apply again instead of failing (limited testing, EA app only, Steam/Epic untested)
- Star Wars Battlefront (2015): Frosty comes with an SDK for the December 2026 game patch, so it no longer asks to rebuild it, and rebuilding it works again (EA app only, Steam/Epic untested)
- Diagnostic Logging no longer repeats the game's lines when the game is launched again within a minute or two

v1.7.9 - 2026.12.10.1
--------
Frosty has a new name and icon. Linux support is experimental, only for players who want to help test it. DAI: ModData is rebuilt once on the next launch, nothing to delete.

New:
- Linux (Proton or Wine, Steam Deck included), experimental and only tested with DAV (Steam) on a Steam Deck so far, for players who want to help test it: ModData's links to the game's files are made in a way that works there (hard links for files, Linux links for folders), so applying mods no longer stops with a links error
- Linux: Scan also finds games in the Linux Steam libraries, and the log names the Wine and Proton versions Frosty runs on
- Linux (Proton): no Steam launch options needed. Launch tells Proton to use Frosty's mod loader files in the game folder, and Steam copies start through Steam. Remove any WINEDLLOVERRIDES launch option you added for Frosty (not tested yet)
- New mod conflict warning: when two applied mods change the same meshes or textures and the winner replaces only part of the other (which can look like a mix of both in game), a box shows on Launch, Build/Rebuild ModData and Apply Mod(s). It groups the conflicts by what they change, shows which mod wins each file, and has a Turn Off button per mod and Ignore per conflict (remembered). Frosty never picks for you. Every conflict is also written to the log. Turn the box off with 'Warn About Mod Conflicts' (Options > Mods & ModData)
- Load Profile window: new Layout drop-down with two new layouts, Split View and Shelves. Each has Simple and Detailed views, categories, a search box and an Untested mark on games nobody has tested yet. Original stays the default and looks and works as before. Its top bar is in the same order as Shelves, with Layout and Supported Games on the right. The window can't be made so small that it cuts off its buttons or the game's options
- Load Profile window, Split View and Shelves layouts: make your own game categories (the folder button, or right-click the list) and drag games into them. Categories fold and unfold, with Expand All and Collapse All buttons. They're remembered and part of Backup and Restore. Online-only games always sit in a locked Not Supported category. Delete your categories to get the plain list back
- Load Profile window: new Supported Games button (in every layout) lists which games are tested, untested or not supported in this version
- New 'Input Mod Folders (experimental)' option (Options > Mods & ModData): pick one or more folders where you keep downloaded mods. Their .zip, .7z, .rar, .fbmod and .daimod files for the loaded game that aren't installed yet show in a Not Installed category at the bottom of Available Mods. Double-click one, or select several and right-click > Install, to install them. The folders are read in the background after Frosty opens, so startup doesn't wait, and only new or changed files are opened again. The category starts folded each time Frosty opens

UI:
- Frosty Mod Manager is now Universal Frosty Mod Manager and the Frosty Editor is now Universal Frosty Editor, with a new winter moon icon on the program, title bars and taskbar. The program files keep their names, so shortcuts still work
- UI Version 2: with Categories turned off, the Mod Collection has the same columns as UI Version 1, and they sort the same way
- The logo in the top left of the main window and the Load Profile window is the new moon too, drawn in your theme's colors
- UI Version 1: new Themes menu between Tools and Help. Pick a theme there, or switch between UI Version 1 and 2
- UI Version 2: the Theme drop-down can also switch between UI Version 1 and 2
- UI Version 2: subcategories in the category list fold and unfold. Click the arrow, double-click the category or use the Left and Right keys. New Expand All and Collapse All buttons above the list
- Options: Main Window and Mods & ModData have smaller groups inside them (Mod Lists and Mod Folders). Every group starts folded once, except Launch, so the window is easier to read. After that your folds are remembered as before
- UI Version 2: Options has a new layout, with its groups listed on the left under a search box and the picked group's settings on the right. Turn off 'Options Sidebar' (Options > Theme) for the page with tabs. UI Version 1 keeps the page with tabs
- UI Version 2: drag the right edge of the category list to make it wider or narrower. The width is remembered

QoL:
- Load Profile window, Split View and Shelves: put categories in your own order by dragging a category's header, or with Move Category Up and Down on its right-click menu. Sort only orders the games inside each category
- Load Profile window, Split View and Shelves: new 'Manual' choice in Sort. Nothing is sorted automatically, you drag games into the order you want and it's remembered
- The X (or Esc) on the mod apply window now asks before it stops an apply once ModData is being rewritten. Tick 'Don't ask again', or turn off 'Ask Before Stopping an Apply' (Options > Mods & ModData), to stop straight away like before
- Mod tooltips, the Applied Mods description panel and the Description tab show the mod's file name, so you can tell which .fbmod file a mod is. The Description tab also has a Show in Folder link
- Right-click a mod in Available Mods or Applied Mods and pick Show in Folder to open the mods folder with its file selected
- Clicking a mod in Applied Mods also selects it in Available Mods, opening its category and scrolling to it. Mods hidden by the Filter box are skipped. It's on by default. Turn off 'Find Applied Mods in Available Mods' (Options > Main Window) to stop it
- Input Mod Folders: the folder button opens a list where folders can be added, changed or removed one at a time
- Right-click a Not Installed mod or the Not Installed category > Open in Drawer: the Not Installed mods slide out in a drawer on the left, with a search box and an Install button. In UI Version 2 it opens between the categories and the mods. Drag its right edge to make it wider or narrower
- New 'Keep Not Installed Drawer Open' option keeps the drawer open all the time (Options > Mods & ModData)
- Right-click an installed mod in Available Mods > Remove Mod (or Remove N Mods). It asks first
- New 'Highlight New Mods' option (Options > Main Window, on by default): a category with a mod you just installed shows in bold with a * after its count until you click the mod, and the mod has a 'New' badge. Parent categories are highlighted too
- Available Mods: click a column title (Title, Version, Applied, Flags or Link) to sort by it inside each category. Click again to reverse it and a third time for the normal order. It's remembered
- The Filter box filters while you type, no Enter needed, and Esc clears it. Turn off 'Filter As You Type' (Options > Main Window) to press Enter like before
- Applying a mod no longer clears the Filter box
- New Clear New button next to the Filter box clears every New mark at once (badges, bold categories and the *). It shows while there are new mods
- Applying a mod clears its New mark
- Applied Mods right-click: new Unapply, the same as the X button. The mod stays installed
- The Untested and anti-cheat warnings have a 'Don't warn me again for this game' box. Turn them all back on with 'Show Turned Off Warnings Again' (Options > Mods & ModData)
- The Filter and the Applied filters update by themselves when mods are applied or removed, and when files are added to or deleted from your Input Mod Folders (they're read again when you switch back to Frosty)
- Hold Shift while the Mod Manager starts to pick another game when Remember Profile Choice is on, the same as in the Editor
- Input Mod Folders can't be set to Frosty's own Mods folder or a folder in it, since the mods there are already installed

Performance:
- Available Mods only draws the rows on screen, so sorting, filtering and scrolling stay quick with hundreds of mods

General:
- Online-only games Frosty will never support (Plants vs Zombies Garden Warfare, Anthem, Need for Speed Edge and Battlefield 2042) show '(Not Supported)' in the Load Profile window. Load and Quick Launch stay greyed out for them, and desktop shortcuts for them show a Not Supported message instead of launching
- The About window in the Mod Manager and Editor has a new Testers section thanking ɱετλτίκί and flowersforthemachines
- Games with anti-cheat that aren't 100% online, like Plants vs Zombies Garden Warfare 2, now have an Anti-cheat label in the Load Profile window and a warning before mods are applied (Launch, Build ModData and desktop shortcuts). Frosty never bypasses anti-cheat, so it may still stop mods from loading. Online-only games stay Not Supported

DAI:
- Converted .daimod mods and older Frosty mods now also change their files in DLC areas (Black Emporium, Trespasser, Jaws of Hakkon, The Descent). Converted complexions no longer freeze the game at the Black Emporium, and retextures show in the Winter Palace, without extra fix mods
- Converted .daimod hair and other model mods no longer freeze the game at the Black Emporium. A model's new data now goes into the DLC areas together with the model. ModData rebuilds once by itself
- Textures from converted .daimod mods no longer break up close, far away or on Low and Very Low texture quality (black, white or rainbow speckles, patchy or black outfits). They're kept whole and keep the game's own texture ids. ModData rebuilds once by itself
- An 'Official Patch' by Bioware mod left over from an older version (DAI Mod Manager's Patch.daimod, converted) can't be applied any more. If it's already applied it is taken off both lists with a message, and its files are moved to the Blocked folder in the DAI Mods folder. Backup leaves it out and Restore puts it in the Blocked folder. Adding it as a .fbmod is refused too

DAV:
- New filter button next to the Filter box shows only mods that need a custom swap library: mods that change the root description file (the file icon in the Flags column)
- These mods are also listed together in a Needs Custom Swap Library group at the top of Available Mods, and stay in their own categories too. Each works on its own, but two or more need a custom swap library or bodies can turn invisible in game, so the group and the filter button only show when two or more are installed. UI Version 2 lists it under All Mods in the categories pane. Right-click the group to rename it or open Naerys's guide to making a custom swap library (also linked next to the group's name and in the warning). Turn off 'Needs Custom Swap Library Group' (Options > Main Window) to hide the group
- Launch and Build ModData warn when two or more applied mods change the root description file, list them and say they need a custom swap library. When the mod conflict box shows too, it's all in one box. Tick 'Don't warn me again for this game' to turn it off
- The Dex Mods tab shows for every Veilguard player now. Without DAVExtender (Dex) installed it says so and links to Dex's Nexus Mods page. With Dex but no Dex mods in the pack, it says how they get there

Star Wars Battlefront (2015):
- Star Wars Battlefront (2015) is now a tested game. The Mod Manager no longer asks 'Untested Profile' when it's picked. The Editor still does (EA app only, Steam/Epic untested)
- Star Wars Battlefront (2015) has '(2015)' after its name everywhere in the Mod Manager and Editor, so it isn't mixed up with the 2004 game. Its settings and mods stay as they are

Mirror's Edge Catalyst:
- Frosty no longer includes xpawelsky's offline fix, because antivirus programs flag it as a false positive. Get it from https://github.com/xpawelsky/me-catalyst-offline-menu-fix and follow its install steps. Launch tells you when it's missing, and a fix that's already in the game folder keeps working

Bug Fixes:
- Cancelling a mod apply (the X button or Esc) no longer crashes the Mod Manager. It waits for the apply to stop, and the unfinished ModData is rebuilt on the next launch
- A mod made for another game now says which game it's for when you add it, instead of 'not a valid Frosty Mod', 'Archive contains no installable mods' or nothing at all. This covers .fbmod and .daimod files, mods inside .zip, .7z and .rar files, and drag and drop
- Mods for another game found in a game's Mods folder are moved to that game's Mods folder when Frosty starts, with a message listing them. A game that isn't set up in Frosty yet gets its folder ready for later. If that folder already has a file with the same name, Frosty asks whether to delete the stray copy (it goes to the Recycle Bin)
- A mod collection whose mods couldn't be installed now says so, instead of being left in the Mods folder without showing up
- Windows Defender is less likely to flag the Mod Manager as a Trojan (Bearfoos). The DatapathFix plugin now only loads for games that have it turned on, and saving Options no longer rewrites its exe unless its settings changed
- Applied Mods: a mod dropped below the last mod in the list no longer leaves a copy of its row stuck on screen. It now moves to the bottom of the list
- UI Version 2: the Author, Plugin file and Version on the Plugins page were too dark to read
- Options, Load Profile and other small windows: a double-click just below the title bar was taken as a title bar double-click, which made the window jump to full screen and back. Double-clicking the title bar of these windows does nothing now
- Applied Mods in Top wins: a dragged mod could land on the other side of the line shown while dragging, and the line jumped between rows. It now always lands where the line is
- UI Version 2: the Resource column on the Resources tab no longer shrinks to a sliver after 'Show conflicts only' is turned off and on again
- The main window, when it was closed maximized, opened the next time with everything drawn small in one corner of the screen
- Category names with an underscore, like _Graphics, now show the underscore in the Move to Category menus of Available Mods and the Load Profile window. The lists already sorted them right. Reported by flowersforthemachines

v1.7.8 - 2026.12.02.1
--------
DAI: ModData is rebuilt once on the next launch, nothing to delete.

New:
- New 'Layout' option (Options > Theme): pick UI Version 2 (experimental), a new layout for the main window. UI Version 1, the usual one, stays the default and can be picked again any time
- UI Version 2: a header with the game, the pack, Manage Pack, Launch and Build. 'Smaller Header' in the top bar shrinks it to one line
- UI Version 2: the Mod Collection on the left has a category list with counts, search, sort and In pack / Not in pack filters. With Manual Mod Categories on, drag mods onto a category to move them
- UI Version 2: the pack on the right is titled with its name and has on/off switches, Enable All, and Details and Resources tabs
- UI Version 2: Plugins and Log pages, plus Dex Mods for Veilguard. Themes, icons, Font Size and Floating Panes all work in it
- New Backup and Restore tools under Advanced (and Tools > Advanced). Back Up Settings saves everything the Mod Manager remembers for all games into one .frostybackup file: options, the game list, packs, load orders, categories and window layout. Back Up Settings and Mods also puts every mod for every game in it. You pick where the file is saved
- Restore From Backup brings a backup back and restarts Frosty. It refuses files that aren't Frosty backups, asks before it replaces anything and saves your current settings first, in Documents\Frosty Backups, so you can undo it. Mods you have that aren't in the backup are kept. If mods from the backup are already in your Mods folder it asks whether to copy them again
- The Load Profile window has a Restore Backup button, so a backup can be restored on a fresh install before any game is set up. The window is a little wider to fit it
- Decryption keys (.key files, like DragonAgeTheVeilguard.key) are never put in those backups. They have their own: Back Up Keys (Advanced) saves the key files from the Frosty folder into one .frostykeys file, with the name and place you pick. Never share that file
- Restore Keys (Advanced) puts the keys from a key backup back. It refuses other files and asks before it replaces a key you have. A replaced key is kept with .old added to its name. The Restore Backup button on the Load Profile window takes a key backup too

UI:
- The lines between list columns (Title, Version, Applied and so on in Available Mods) are easy to see in every theme, and easier to grab to resize a column. Turn off the new 'Column Dividers' option (Options > Theme) for the old faint lines
- New 'Floating Panes' option (Options > Main Window, or Tools > Floating Panes) splits the Mod Manager into three windows: the top bar, Available Mods and Applied Mods. Each can be moved and resized on its own and their positions are remembered. Off by default. Closing a pane window puts everything back in one window. Minimizing a pane hides only that pane, and its button on the top bar or a click on Frosty's taskbar button brings it back
- New 'Move Panes Together' option (Options > Main Window): with Floating Panes on, dragging the top bar moves the other two windows with it. Off by default
- Four new themes for Dragon Age Day: 'Dragon Age 1' (crimson and gold), 'Dragon Age 2' (violet and teal), 'Dragon Age 3' (templar blue and mage green) and 'Dragon Age 4' (all of those colors together). They have dragons and class icons in the title bar and in the corner of the Available Mods and Applied Mods panes. Pick them under Options > Theme at any time
- From December 1 to Dragon Age Day (December 4) Frosty shows the theme picked in the new 'Dragon Age Day Theme' option (Options > Dragon Age Day, 'Dragon Age 4' unless you change it), then goes back to your own theme. Set it to Off to keep your own theme
- From December 1 to December 4 the Mod Manager opens with a Dragon Age Day window that counts down the days and has a link to dragonageday.com. On the day itself it celebrates with a small animation. Tick 'Don't show this again' on it to hide it for good. Turn 'Dragon Age Day Window' back on under Options > Dragon Age Day to see it again. Tick 'Disable Dragon Age Day Theme' on it to go back to your own theme right away
- New 'Center Pane Art' option (Options > Theme) puts the Dragon Age themes' art in the middle of the two panes instead of the bottom right corner
- Much less ghosting (text and art shown twice or jumping) while dragging a window's left or top edge to resize it. If a window flashes black or lags while you resize it, turn off the new 'Smooth Window Resize' option (Options > Main Window)
- The top right corner of a window can be grabbed to resize it. The close button used to cover it
- New 'Font Size' option (Options > Theme) makes the text in every Mod Manager window larger or smaller, from 70% to 200%. Buttons, lists and icons grow with it so nothing gets cut off. 100% is the size it always was. Changes as soon as the options are saved
- The Mod Manager's icons are now line icons from the Lucide set (https://lucide.dev), the style the Build ModData and Advanced buttons already use. The new 'Icons' option (Options > Theme) has four more sets to try (Tabler, Phosphor, Material, Ionicons) and Original for the icons it had before

QoL:
- The main window opens where you left it, at the same size, and maximized if you left it maximized. It used to open at the default size in a different spot each time
- Options: the long Interface group is split into Theme, Dragon Age Day, Main Window and Startup and Loading. No setting was renamed or removed
- Options: a group you fold stays folded the next time you open Options
- Options: the Filter box also searches the names and descriptions you see, so typing CPU finds CPU Threads and CPU Priority. A group's name finds the whole group, and folded groups open while a filter is set
- Available Mods: categories that differ only in upper and lower case (Skyhold and skyhold) are one group now, named the way most of its mods spell it
- Available Mods: your column widths are remembered between starts. Tools > Reset Column Widths puts the default widths back
- Available Mods: the groups you fold stay folded the next time you start Frosty, remembered per game. A search still shows every group open
- Applied Mods: a category (separator) folds and unfolds the mods under it. Click its arrow or double-click it. Folded categories are remembered per game and pack and show how many mods they hold
- Applied Mods: folding never changes the load order. A folded category moves together with its mods when you drag it or use the arrow buttons, and a mod dropped into a folded category opens it
- New 'Manual Mod Categories' option (Options > Main Window, or right-click the Available Mods list): group Available Mods by categories you make yourself instead of the ones the mod authors set. It starts from the authors' categories. Right-click a mod to move it to a category or a new one, right-click a category to rename or delete it, or drag mods onto a category. Deleting a category sends the mods you moved into it back to their author's category, and the mods their author put in it to Misc. Saved per game. Off by default, and turning it off brings the authors' categories back and keeps yours for later
- Manual Mod Categories: categories can have subcategories, up to 5 levels deep (Armor > Head > Hoods). Right-click a category for New Subcategory, and Move to Category lists them. Deleting a subcategory moves its mods up into the category it was in. Each one folds on its own and folding a category hides its subcategories. Mods in a subcategory move right with it, the other columns stay in line
- Expand All and Collapse All buttons for the categories: in Available Mods at the right of the Filter box, in Applied Mods after the add category button, and for the groups in Options beside its Filter box. Also on the right-click menu of both mod lists. What they fold is remembered like a fold by hand
- Available Mods: each category shows how many mods it holds, like Armor (52). A category's number includes the mods in its subcategories. While searching it counts only the mods found

Performance:
- Frosty lets go of the memory a ModData build used as soon as the build ends. It used to hold it while sitting idle
- Applying mods uses the game data the Mod Manager loaded at startup instead of loading the cache a second time

General:
- The log has a new Memory line after a ModData build and after a cache build: the most memory used and how much is in use afterwards
- Frosty Editor changes moved to their own notes (EDITOR_PATCH_NOTES.md on GitHub). These notes and the update window now list Mod Manager changes only

DAI:
- Outfit mods made with Frosty Editor that cast long, stretched shadows, or whose coat tails and other loose parts shoot out into long spikes, are repaired while applying mods. The mod files aren't changed. The log says how many were repaired, and the ModData Build Log lists them by mod. Turn off the new 'Fix Stretched Mod Outfits' option (Options > Dragon Age Inquisition, or 'Fix Mod Outfits' on the Load Profile window) to apply them as they are
- Applying mods to DLC areas unpacks only the game data it rewrites, not every whole bundle a mod touches. That takes less memory and less time. ModData comes out the same

DAV:
- Building the cache is about 4 times faster (about 6 s instead of 24 s), and loading it each time Frosty starts is faster too (about 2 s instead of 6 s). The cache file comes out the same, nothing to delete
- Fixes the game closing a second or two after launch with mods on some Windows 10 PCs. Frosty now loads its mod support before the game checks the mod files. Turn off the new 'Veilguard Early Mod Loader' option (Options > Launch, or on the Load Profile window) to use the old method

Bug Fixes:
- Applied Mods: a long mod name no longer runs under 'High Priority' or 'Low Priority' and the number. It's cut short with ... instead
- Settings shared with the Editor (Launch Game Using Steam Protocol, Command Line Arguments, Launch Platform and so on) that you change in an older Frosty Mod Manager are no longer put back when this version starts
- ModData that an older Frosty rebuilt is rebuilt once on the next launch, so this version's fixes are in it. It could be used as it was before
- DAI and MEA: the DatapathFix plugin's note in the log no longer says Steam copies need it. It says which copy it found (Steam, Epic Games Store or EA app) and whether the plugin is needed (Steam/Epic untested)

v1.7.7.2 - 2026.12.01.1
--------
Small update. Frosty no longer stays running hidden after a desktop shortcut launch, which blocked Delete Cache and other tools. If a hidden copy from 1.7.7.1 is still running, this version asks to end it when it starts. No need to delete Caches or ModData after updating.

Bug Fixes:
- Desktop shortcuts: Frosty now closes once the game is launched instead of staying in the background. With Launch Platform, Diagnostic Logging or Dead Space it closes after the game does
- Delete Cache asks to close the game first when it's running, instead of asking to close another Mod Manager window that isn't on screen
- The spinner on the loading and progress windows stops when its window closes. It used to keep running unseen while Frosty was open, which slowly raised Frosty's memory use while idle

QoL:
- New 'Post Launch Behavior' option (Options > Launch) picks what Frosty does after it launches a game: Minimize (default, same as before), Do Nothing, Terminate or Minimize to System Tray. Desktop shortcuts aren't affected
- Terminate closes Frosty once the game is launched. If Launch Platform, Diagnostic Logging or Dead Space still need Frosty, it stays hidden and closes after the game does
- Minimize to System Tray hides Frosty to an icon by the clock. Double-click the icon to bring Frosty back, or right-click it for Restore, Launch and Exit
- The description at the bottom of the Options window shows what the picked Post Launch Behavior choice does
- Only one Frosty Mod Manager runs at a time now. Starting a second one asks whether to end the one already running. Desktop shortcuts still launch while Frosty is open. Turn off the new 'Single Instance' option (Options > Interface) to run several at once

v1.7.7.1 - 2026.11.30.1
--------
1.7.7 was taken down to fix a critical Dead Space issue. This version replaces it and has everything from 1.7.7. Dead Space and DAV: ModData is rebuilt once on the next launch, nothing to delete. Log files older than 14 days are now deleted by default (turn off Automatic Log Cleanup in Options > Logging to keep them). Mirror's Edge Catalyst: the game starts again with EA's servers shut down. Click OK on the server warning. NFS Unbound: if you applied mods with an older build, run Repair in the EA app, then delete the game's ModData folder. Dead Space: if you used another Frosty version for it before, Frosty offers to clean up after it when the game loads.

New:
- New Tools > Create Desktop Shortcut puts a shortcut on the desktop that starts the game with the selected pack, like Quick Launch. If ModData needs building, the Mod Manager opens first and builds it
- New Create Desktop Shortcut button next to Advanced does the same. Can be hidden in Options > Interface

UI:
- Selecting a mod in the Applied Mods tab shows its description in a resizable panel under the list, with a Full Details button for the Description tab
- Hovering a mod in the Available Mods or Applied Mods list shows a tooltip with the start of its description. New 'Mod Description Tooltips' option (Options > Interface), on by default
- The Options window can be resized in the Mod Manager and Editor and opens at its last size. Its description panel can be resized too and keeps its height
- Discord links are back in the About window and the Editor's start page, for this version (1.7+) and for the original Frosty. The Veilguard modding server link stays hidden
- Every game now gets the cache window's loading list and progress bar (Detailed view), including SWBF2 and MEA. Other games that load the same way are untested. It says 'Saving cache' while writing
- The Load Profile window lists games by name, platform and folder, sortable and resizable. For the old icons-only look, pick Simple in its View dropdown or in the new 'Load Profile View' option (Options > Interface)
- New Build/Rebuild ModData button next to Launch builds the pack's ModData without starting the game. If it's already up to date, it offers to rebuild it
- New Advanced button next to Launch to rebuild, open or delete the pack's ModData, and to delete the cache for this game or all games (Frosty then restarts into the same game). Every delete asks first. Also in Tools > Advanced, where Manage ModData is now too. To hide both buttons, turn off 'Build and Advanced Buttons' (Options > Interface)
- The Options window has an Apply button next to Save that saves without closing it
- Long lines in the Log tab wrap to the width of the panel. To go back to one line per entry, turn off 'Wrap Log Text' (Options > Interface)
- The cache window and the mod apply window keep one height in the Detailed view instead of growing and shrinking while they work

QoL:
- The Load Profile window has a new Quick Launch button that starts the selected game with its mods without opening the Mod Manager. If ModData needs building first, the Mod Manager opens and launches when it's done. With 0 mods it asks first
- The Load Profile window has a new Open Folder button that opens the selected game's folder
- Quick Launch on the Load Profile window offers to end a game that is still running before it launches another one, because the EA app signs you out when two run at once
- The Load Profile window's Select button is now called Load
- The Load Profile window has a CPU Threads dropdown next to Sort, the same setting as in Options, so it can be changed before the cache is built

Performance:
- DAI, MEA and SWBF2 (and other games with the same ebx writer): 'Applying Handlers' is much faster with big plugin merges (64 s down to about 1.5 s), and so is saving in the Editor
- SWBF2 and MEA: the cache build now uses the CPU Threads and CPU Priority options (only a little faster). Cache files are unchanged, so nothing is rebuilt
- CPU Threads now defaults to all of the CPU's threads instead of leaving two free. A number you already saved in Options is kept

General:
- Diagnostic Logging now also checks ModData's links, the files Frosty rewrote and antivirus/Windows settings before launch, and logs the crashing module, loaded DLLs and crash dumps after a crash
- Plugins made for Frosty 1.0.6.x load again (some may still fail). For SWBF2, copy Mophead's Swbf2 Gameplay Merger (Swbf2MergerPlugin.dll) from the old Frosty's Plugins folder (limited testing, EA app only, Steam/Epic untested)
- Diagnostic Logging breaks down the 'Applying Handlers' step per plugin handler (time taken and slowest resource). The log also times 'Writing Manifest' now, even with Diagnostic Logging off
- The detailed changelog (docs\CHANGELOG.md) is no longer in the download. It's still on GitHub, linked at the top of PATCH_NOTES.md
- The log now shows how long loading the game data took. After a cache build it also lists where the time went, for every game. Copy those lines into a report if a cache build is slow
- The log is now always saved to the Logs folder as a Log file with the date and time, one each time Frosty starts. Automatic Log Cleanup (Options > Logging) deletes old ones
- Automatic Log Cleanup is now on by default and deletes Frosty's log files older than 14 days (was off, 30 days). Turn it off in Options > Logging to keep every file. A choice you already saved in Options is kept
- New Tools > Open Log Folder opens the Logs folder with the current log selected

DAI:
- Dragon Age Inquisition has its save patch dropdown from Options on the Load Profile window too, so the patch can be picked before using Quick Launch
- The DAI save patch question at launch has a Cancel button and a 'Don't ask again' checkbox
- Building the cache is about 3 times faster (about 13 s instead of 38 s). The cache files come out the same, nothing to delete
- Closing the DAI save patch question with the X no longer launches the game. It now cancels the launch

Dead Space:
- When the game loads, Frosty offers to move files other Frosty versions left in the game folder (dpapi.dll, an ASI loader set to load ModData) to a backup folder, so a normal Steam launch is unmodded again. If the game files still have another version's mods in them, it explains how to repair the game, then rebuilds its cache and ModData. Can be turned off in Options > Dead Space (EA app untested)
- ModData is no longer rebuilt on every launch. After a game update it's rebuilt from scratch
- Screenshots, presets and other files add-ons save are moved to the game folder, so deleting ModData no longer loses them (delete them there). Can be turned off in Options > Dead Space (tested on Steam, EA app untested)
- Add-ons in the game folder (ReShade, OptiScaler, ASI loader) now work when launching from Frosty and survive deleting ModData. Can be turned off in Options > Dead Space (tested on Steam, EA app untested)
- No more "hasn't been tested" message when picking it in the Mod Manager, and it's listed with the tested games

Dead Space bug fixes:
- Other Frosty versions' files and their DSBackup folder are no longer linked into ModData, and ones already linked are removed
- Frosty no longer asks to rebuild the SDK. It now comes with one for the current game version (made from the Steam copy, EA app untested)
- Applying mods now writes them into ModData (before, the game stayed unchanged). ModData is rebuilt once. Based on HarGabt's Frosty 1.0.7 fork (github.com/HarGabt/FrostyToolsuite)
- Mods now load in game. Frosty starts the game from ModData (no loader DLL in the game folder), and starting it from Steam as usual stays unmodded (tested on Steam, EA app untested)

SWBF2:
- The DifficultyWeaponTableData plugin is back, so weapon table mods apply again. Replace an old DifficultyWeaponTableDataPlugin.dll from 1.0.6.3 with the new one (limited testing, EA app only, Steam/Epic untested)
- Applying mods that change large bundles (menu and frontend mods) is much faster (about 2 s instead of 50 s). Battlefield V and Star Wars: Squadrons get it too (untested)
- The Mod Manager no longer asks 'Untested Profile' when the game is picked. The Editor still does (editing SWBF2 is untested)

NFS Unbound:
- SDK updated for the current game version, and the SDK generator also tries the search patterns from the original Frosty 1.0.7
- Mods that change initfs files now apply
- The game's shader cache is linked into ModData
- No more "hasn't been tested" message when picking it in the Mod Manager, and it's listed with the tested games
- Applying mods no longer overwrites some of the game's own files, which made the game lock up. ModData is rebuilt once on the next launch (EA app only, Steam/Epic untested)

Mirror's Edge Catalyst:
- The game gets past the server warning at start again. Frosty puts xpawelsky's offline fix in the game folder on launch, and it stays there so the EA app can start the game too. Can be turned off in Options > Mirror's Edge Catalyst (EA app only, Steam untested)
- No more "hasn't been tested" message when picking it in the Mod Manager, and it's listed with the tested games

Bug Fixes:
- ModData is no longer rebuilt on every launch for games with no Update folder, like Mirror's Edge Catalyst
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
- Rebuilding ModData from an older layout no longer deletes the game's archive files through a link (seen with Dead Space ModData from 1.7.6). Linked folders are left alone
- DAI, MEA and SWBF2: the last value in some lists is no longer zeroed when the Editor saves or exports, or when a plugin like the Gameplay Merger merges mods
- Cancelling a launch no longer deletes ModData that was already finished or not changed yet
- Options: a setting's name is now bold only while it has an unsaved change, instead of turning bold or normal each time a box is ticked
- Selected tabs no longer have an underline

v1.7.6 - 2026.11.27.1
--------
No need to delete Caches or ModData after updating. DAI: if DAI Mod Manager's Patch.daimod ('Official Patch' by Bioware) is in your mod list, remove it and apply mods again.

UI:
- Mod Manager Options are sorted into groups (Launch, Mods & ModData, Logging, Interface, Performance, Updates), and 'Print Log' is now 'ModData Build Log' (Editor too). Saved settings are kept
- The Mod Manager has a new look with five themes (Options > Interface > Theme): Dark (default), Light, Frosty, Dark Frosty and Original (classic greys). The Editor gets the Dark look

QoL:
- Launching while the game is stuck in the background now offers to end it, from the Editor too (anything unsaved in the game is lost). New 'Terminate Stuck Game' option (Options > Launch), on by default

Performance:
- The 'Applying Thread Count' option is gone. Applying mods now follows CPU Threads and CPU Priority (Options > Performance), like building the cache

General:
- ModData Build Log files now go in the Logs folder, one dated file per build, instead of log.txt. An old log.txt in the Frosty folder can be deleted
- New 'Automatic Log Cleanup' option (Options > Logging), off by default, deletes Frosty logs past the 'Delete Logs Older Than' age (30 days by default). With it off, every log is kept

DAI:
- DAI Mod Manager's own Patch.daimod is no longer installed as a mod (Frosty doesn't need it), and patch-delta files inside a .daimod are skipped with a note
- .daimod settings work like DAI Mod Manager's: on/off options switch the right part, dropdowns pass the right value, and colour or file-swap mods import. Older settings carry over
- .daimod setting names with an underscore now show it, instead of underlining the next letter

Bug Fixes:
- The Installation Report window wraps long messages instead of cutting them off, and is a little larger
- The Launch Platform and DatapathFix plugins no longer break each other's launch. When both are on for a game, DatapathFix wins (only matters for Steam/Epic, untested)
- The Launch Platform plugin no longer closes Steam and the EA app right after the game starts, likely the cause of the missing Steam overlay (EA app tested, Steam/Epic untested)
- DAI and MEA: Steam copies with steam_appid.txt no longer get DatapathFix's first-launch question and keep the Steam overlay. If you already turned it on, turn it off in Options > DatapathFix Options (untested)

v1.7.5 - 2026.11.26.1
--------
DAI: each mod pack's ModData is rebuilt once on its next launch. Nothing to delete or re-import.

UI:
- Applying mods gets a Detailed window like the cache window (always Detailed in the Editor). New 'Progress View' option (Options > Manager) sets both to Detailed (default) or Simple, the old one-line look

General:
- Discord support links are hidden for now (their servers don't support this version). These will eventually return pointing to the original Frosty discord as well as my discord for this version.
- The download now includes README.md, PATCH_NOTES.md, QUICK_NOTES.md and docs\CHANGELOG.md, and QUICK_NOTES.md is caught up with 1.7.4
- New 'Diagnostic Logging' option (Options > Manager), off by default, saves a much more detailed log of the PC, game and mods in the Logs folder to send in (folder paths can show your Windows user name)

DAI:
- .daimods that match your game no longer get the 'different game version' warning (older imports keep it until re-imported or reconfigured). Files a later patch changed get a note
- .daimod texture mods converted with the original Frosty (1.0.6.4 or older) no longer show rainbow or black noise while loading, zooming or on Low texture quality
- Two texture mods for the same texture (.daimod or .fbmod) no longer mix into rainbow or black noise. The load order winner is used as if it were alone
- Mods that remove something from a DLC or multiplayer area now have it removed, so texture swaps there no longer leave old data behind
- Mods that change small files kept inside the game's bundles now take effect (mostly converted .daimods and old-format .fbmods)

Bug Fixes:
- The Launch Platform plugin is back for launching through the EA app, Steam or Epic (Options > Launch Options, off by default). Use the bundled DLL, not a 1.0.6.3 copy (Steam/Epic untested)
- A plugin that fails while a game is launched no longer closes the Mod Manager or the Editor. The error is logged and the launch goes on

v1.7.4 - 2026.11.25.1
--------
MEA: each mod pack's ModData is rebuilt once on its next launch, nothing to delete.

Performance:
- DAI and MEA: applying mods (building ModData) is faster, most of all with many mods
- Launching with an unchanged mod list no longer reads every mod's icon and screenshots, and the progress bar updates less often while mods are applied

General:
- The log shows how long each step of applying mods took, and the 3 slowest superbundles

DAI:
- DAI Mod Manager saves can be loaded (Frosty asks first, see Options > Dragon Age Inquisition). Back up saves: those made while a higher patch is reported only load through Frosty

MEA:
- The bundled Bioware Localization plugin now uses its 1.1.1.2 changes for MEA too, so mod texts are stored the way the game expects (only briefly checked, in Russian)

v1.7.3 - 2026.11.24.3
--------
No need to delete Caches or ModData. Each mod pack's ModData is rebuilt once, and an MEA cache from before 1.7.1 too.

Performance:
- Generating a new SDK after a game patch is much faster (DAV took about 15 minutes before). The SDK window now shows each step's time

General:
- After a Frosty update, the cache and ModData rebuild by themselves when needed, per game, so they no longer need deleting by hand. This update rebuilds ModData once
- Bioware Localization plugin: new 'Log verification texts' (debug logging) and 'Reuse original resource's text bits' (faster writing) options on its Options page, both off by default

DAI:
- .daimod mods can be installed straight from the downloaded .zip, .7z or .rar. Settings windows and Reconfigure... still work, and an .fbmod of the same mod in the archive is installed instead
- The bundled Bioware Localization plugin is updated to 1.1.1.2 (by KrrKs), so mod texts no longer go missing in game, mostly in non-English versions. MEA and DAV are unchanged
- A .daimod Frosty can't read is listed in the install errors instead of closing the Mod Manager

DAV:
- The EA app version no longer has to generate a new SDK on first open. Frosty now ships SDKs for both the Steam and EA app versions

MEA:
- A cache built before 1.7.1 is rebuilt by itself at the next start, so texture mods work without deleting Caches\masseffect.cache

Bug Fixes:
- DAI and MEA: an old-format mod (old .fbmod or converted .daimod) is no longer cut short when an earlier mod changed the same asset through a plugin
- DAI and MEA: Steam copies launch through Steam again without ticking 'Use Steam protocol', so mods load. Nothing changes with the DatapathFix plugin on (untested)
- The DatapathFix plugin's Enabled and First Launch settings are now kept per game, so its first-launch question is asked once per game. Existing settings carry over (Steam/Epic untested)
- DAI and MEA: the DAVExtender(Dex) menu entry, empty Dex Mods tab and log line no longer show up when d3d11.dll is in the game folder (e.g. ReShade)
- A mod that refers to an asset the game doesn't have shows the 'incompatible with the installed version' message again and the launch is cancelled cleanly
- Mod collections (.fbcollection) made before Veilguard support no longer show the 'Has DAVExtender(Dex) Archive' icon or get scanned for one at launch
- Other games: a .daimod is now refused with 'Mod was not designed for this game.' instead of being converted for the wrong game

v1.7.2 - 2026.11.24.2
--------
DAI: delete the game's ModData folder once after updating, so it's rebuilt at the smaller size.

DAI:
- ModData is much smaller (about 5 GB less in one setup), and the main menu and saves load faster with mods that add new chunks (e.g. 4k Map textures)

v1.7.1 - 2026.11.24.1
--------
DAI: delete the game's ModData folder once after updating. MEA: delete Caches\masseffect.cache once.

General:
- Other games are no longer blocked: they show an 'untested with this version' note and can be opened anyway

DAI:
- Old-format mods that replace textures (e.g. Cullen 4k Armor Textures) no longer show sparkles or pixelated, wrongly coloured textures. New chunks some mods add (e.g. Creation Magic Expanded) are back

MEA:
- Now a supported game, no more 'not supported' message when selecting it
- Texture mods (e.g. Beard Styles) no longer hang save loads and area transitions. The MEA cache must be rebuilt once
- Old-format texture mods are now split at the first streamed mip, as Frosty's texture importer does, instead of going whole into the bundle

v1.7 - 2026.11.21.1
--------
One Frosty Mod Manager for DAI and DAV, built on J-Lyt's Veilguard Frosty (v1.0.7 - 2026.08.21.0) with every v1.0.6.4-dai.1 change carried over.

General:
- Version is now 1.7, in the Mod Manager and the Editor
- Updated Credits and About window with the fork history and links
- Check for Updates now checks this fork's releases (github.com/dduttonnc/FrostyToolsuite). With no release or no connection it's only logged
- J-Lyt's SDK-style plugin projects have the correct project type, so Visual Studio 2022 can parse them, and the Release build no longer fails on DatapathFix

DAI:
- The game can be selected again, alongside DAV
- The cache uses the 1.0.7 cache format, so the first launch rebuilds it
- Fixed issue where it asked to regenerate its SDK and the regeneration failed (all game SDKs are included in the build again)
- Fixed issue where mods were applied without the 1.0.6.4 fixes for binary superbundles, patched toc chunks, missing base tocs and new bundles

DAV:
- Faster cache build, with the tocs and bundles of several superbundles loading at once on all CPU Threads
- Now uses the taller loading screen, with the superbundle count, per-bundle progress and the list of superbundles being loaded

Bug Fixes:
- Fixed issue where old-format .fbmod files failed to load ("Object reference not set to an instance of an object")
- Fixed issue where one mod or collection that failed to load closed the Mod Manager. It's now logged and skipped

v1.0.6.4-dai.1 - 2026.11.19.0
--------
Dragon Age: Inquisition build on CadeEvs' Frosty 1.0.6.4.

New:
- Added 'Reconfigure...' to the right-click menu of converted .daimod mods that have settings
- Configurable .daimod files keep a copy of the original and the chosen settings in 'DAI originals'

UI:
- Taller loading screen with the superbundle count, progress and the list of superbundles being loaded
- Load order modes 'List' and 'Priority' renamed to 'Bottom wins' and 'Top wins'

QoL:
- Re-importing an installed .daimod replaces it in place and starts from the last settings

Performance:
- Much faster cache build (about 30 s instead of 10-15 min)
- Faster mod apply: unmodified base bundles are skipped and mod data loads on several cores
- Added 'CPU Threads' and 'CPU Priority' options (Options > Performance), so Frosty doesn't take over the whole PC
- Added WorkerPool for loading and applying mods, limited by the CPU Threads option
- Server garbage collection enabled
- Cache data is compressed at zlib level 1, so cache files differ from older builds
- Writing the cache is no longer quadratic, and progress updates are throttled

General:
- Each .daimod import writes a summary to the log, and script 'LogLn' output goes there too
- Version shows as 1.0.6.4-dai.1 in the title bar, splash screen, About window and log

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

NOTE: Re-import .daimod files after updating. The fixes only apply when a mod is imported.

# 2. J-Lyt's Frosty

Frosty for Dragon Age: The Veilguard, built on the original Frosty's unreleased 1.0.7. Every version is v1.0.7 plus a build date. Editor-only changes are in EDITOR_PATCH_NOTES.md. https://github.com/J-Lyt/FrostyToolsuite

v1.0.7 - 2026.08.21.0
--------
Bug Fixes:
- Fixed issues with RIFF EBX assets

Technical Changes:
- SharedTypeDescriptors is no longer written to 'SharedTypeDescriptors.ebx'
- Use reflection ids from 'SharedTypeDescriptors' when writing RIFF EBX assets

v1.0.7 - 2026.03.25.1
--------
Improvements:
- Added an alternate method of creating symbolic links for ModData (Tools > Options)

Misc:
- Added additional validation when creating a profile within the Mod Manager

Technical Changes:
- Removed 'Patch' source from 'DragonAgeTheVeilguard' Profile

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
- Added option to modify game path for selected profile

Bug Fixes:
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
Improvements:
- Added validation when creating 'Separators' for the Applied Mods list
- Added support for DAVExtender(Dex) Mods
- Added 'Flags' column that indicates if a mod has a 'DAVExtender(Dex) Archive' or 'Root Description File'

Bug Fixes:
- Fixed issue where 'UseDefaultProfile' would attempt to load if a profile was present in a config file
- Fixed issue where ModData would not be regenerated when updating mods if it was in the same position within the Applied Mods list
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
Improvements:
- Added option to choose a custom mods directory for the Mod Manager
- Added sorting options for Applied Mods list in Mod Manager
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
- When an exception is generated, it will now be translated to English when possible.

Bug Fixes:
- Fixed issue where the mod manager would crash when creating ModData if an incompatible mod was applied

Misc:
- Added option to allow end-users to print log when creating ModData
- Changes to 'Actions' (now 'Resources') Tab within Frosty Mod Manager
- Added MessageBox to alert user if Frosty installation is in OneDrive
- Additional exception information will be added to the output (Type, HResult, message and source)
- The end-users operating system information and which application the exception occurred on will be added to the exception
- Added buttons 'Copy Exception', 'Copy Log' and 'Open Logs Folder' to the exception window

v1.0.7 - 2025.5.15.0
--------
Improvements:
- Mod Manager can now load menu extensions from plugins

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
- Minor QOL Improvements to applying mods

Bug Fixes:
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
Bug Fixes:
- Fixed issue where FirstMip/H32 data was not being stored for chunks
- Fixed various bundle related issues
- Fixed various crashing issues

Options:
- Added an option in the profile selection window to remove game profile

Misc:
- UI Fixes and Changes
- Prevented the user from selecting any profile except Dragon Age: The Veilguard

v1.0.7 alpha5v4
-----------------------
New Features:
- Added support for Localization modding & previewing (Revamped Bioware Localization Plugin)

Improvements:
- Added a column that shows Applied Mods. (Frosty Mod Manager)
- Mods can now be filtered depending on their applied state. (Frosty Mod Manager)

Bug Fixes:
- Fixed some crashing issues due to missing assets when rewriting bundles
- Improved Profile Launch asynchronous logic
- Fixed mod manager not exiting properly
- Added crash prevention for registry scan errors

# 3. Original Frosty Toolsuite

The original Frosty Toolsuite by GalaxyMan2015 and the Frosty team. https://github.com/CadeEvs/FrostyToolsuite (1.0.6.4 had no changelog of its own, so its entry below is taken from the repository). Editor-only changes are in EDITOR_PATCH_NOTES.md.

v1.0.6.4
--------
- Added startup action support to the Mod Manager (#332)
- Added an icon for Steam shortcuts (#330)
- Added post launch and minimize options to Manage ModData (#344)
- Minor quality of life improvements when applying mods (#328)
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
- Fixed launching issues on Steam
- Fixed bundle adding for manifest games
- Fixed crashing issues (#260, #261)
- Fixed small UI inconsistencies (#265, #267, #268)

v1.0.6.3 (Beta 2)
--------
- Fixed crashing issues when launching
- Added MenuExtension support to ModManager (#311)
- Added ReadOnly Star Wars Squadrons profile (#301)
- Added full Battlefield V profile (#301)

v1.0.6.3 (Beta 1)
--------
- Fixed crashing issues (#260, #261)
- Fixed small UI inconsistencies (#265, #267, #268)
- Fixed launching issues on Steam
- Fixed bundle adding for manifest games
- Improved performance of the EbxWriter
- Added option to manage ModData from the ModManager (#271)
- Added whitelist option for bundles (#275)
- Added rename and duplicate pack options to the ModManager (#280)

v1.0.6.2
--------
- Fixed memory issue and writing of cat files
- Fixed issue with bundle editing in older games
- Fixed crashing issues
- Improved applying speed in Mod Manager
- Added option to change ordering of Mod Manager's Applied Mods list

Plugin Changes
- Fixed issues with DAI texture edits
- Updated BWLocalizationPlugin

v1.0.6.2 (Beta 2)
--------
- Improved applying speed in Mod Manager (#159)
- Fixed issue with bundle editing in older games (#240, #248)
- Fixed crashing issues (#242)

Plugin Changes
- Fixed crash when the localization chunk doesnt exist but gets modified (#239)
- Moved DifficultyWeaponTableData into its own plugin (#247)

v1.0.6.2 (Beta 1)
--------
- Fixed memory issue and writing of cat files (#222)
- Fixed about menu support link being cut off (#224)
- Fixed issue with ealayer3 library (#235)

Plugin Changes
- Fixed crash in BiowareLocalizationPlugin (#232)

v1.0.6.2 (Alpha 2)
--------
- Fixed issue with logging legacy mods (#217)

Plugin Changes
- Fixed issue copying over to Mod Manager (#219)

v1.0.6.2 (Alpha 1)
--------
- Improved applying speed in Mod Manager (#159)
- Added option to change ordering of Mod Manager's Applied Mods list (#159)
- Fixed cache being written twice (#167)
- Fixed issues with DAI texture edits (#198)

Plugin Changes
- Added LaunchPlatformPlugin option for keeping platform open after game exit (#179)
- Updated BWLocalizationPlugin (#211)
- Fixed LaunchPlatformPlugin failing to launch Steam platform (#179)

Technical Changes
- Added additional information to update panel during cache writing (#167)
- Fixed issues with CStringControl and FsLocalizationStringDatabase (#172)

v1.0.6.1
--------
- Fixed NFS: Heat profile being read only
- Temporarily disabled Update Checker

v1.0.6
--------
- Added plugin support
- Added cancel button to Mod Applying process
- Added experimental NFS: Heat support
- Added Scan for Games functionality to Prelaunch window
- Added TypeInfo caching
- Added warnings for games containing EasyAntiCheat
- Added pack zipping and loading
- Added collections
- Moved to json format for Frosty Editor and Mod Manager configs
- Moved config files to local folder under AppData for global access between builds
- Revamped layout for Prelaunch window
- Redesigned theme

Plugin Changes
- Added Menu extension
- Added Option extension
- Added Localized String Database extension
- Added ThirdPartyDll extension
- Added Custom Handler extension
- Added Custom Asset Manager extension
- Added Startup Action extension
- Added ExecutionAction extension

v1.0.6 (Beta 5)
--------
- Fixed crash when selecting description tab of collection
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
- Added InitFs reading support for Plants vs Zombies: Garden Warfare 1 and 2 (#11)
- Added anti-aliasing to mod icons in the Mod Manager (#3)
- Added styling for ComboBox (#9)
- Added more functionality for moving mods under the Applied Mods list (#3)
- Added cancel functionality to actions tab in the Mod Manager (#37)
- Revamped styling for cancel functionality during loading process (#37)
- Modified DisplayModuleInId option to be false by default
- Fixed InitFs loading for Need for Speed: Rivals, Need for Speed: Online, and Battlefield 4 (#10)
- Fixed numerous profile banners (#19)
- Fixed hard crashing when config gets corrupted
- Fixed minor inconsistencies with UI

Technical Changes
- Removed the reading and writing of int32 in Texture resource for Star Wars Battlefront II (#2)

v1.0.6 (Alpha 5)
--------
- Added pack zipping and loading
- Config files are now stored in AppData
- Fixed an issue where the Mod Manager wouldn't save removing packs

v1.0.6 (Alpha 4)
--------
- Separated "Loading Mods" and "Applying Handlers"
- Added progress bar to "Applying Handlers"
- Modified the modlist to use the mod name instead of the file name

v1.0.6 (Alpha 3)
--------
- Added support for launching games on other platforms (EA Desktop, EpicGames, and Steam)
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
- Modified the CustomEditorExecution extension into ExecutionActions (Example within the TestPlugin project)

v1.0.6 (Alpha 2)
--------
- Redesigned Mod Manager
- Modified the "Enter Key" window to specify the developers cannot provide the encryption key
- Fixed an issue where the ModData cas files weren't getting deleted between launches
- Fixed an issue where Plants Vs Zombies Garden Warfare 1 would crash on startup
- Fixed an issue where the Mod Manager's version name was "1.0.5.10"
- Fixed an issue where the Mod Manager's Prelaunch window is titled "Frosty Editor"

Plugin Support
- Added Custom Asset Manager extension
- Added Startup Action extension
- Modified the PluginValidForProfile and PluginNotValidForProfile to now take in the Profile Version instead of the Profile Name

v1.0.6 (Alpha 1)
--------
- Added plugin support
- Added cancel button to Mod Applying process
- Added experimental NFS: Heat support
- Added Scan for Games functionality to Prelaunch window
- Added warnings for games containing EasyAntiCheat
- Revamped layout for Prelaunch window
- Redesigned theme

Plugin Support
- Added Menu extension
- Added option extension
- Added Localized String Database extension
- Added ThirdPartyDll extension
- Added Custom Handler extension

v1.0.5.9
--------
 - Added Battlefield: Hardline profile
 - Fix for FIFA20 launching issues

v1.0.5.8
--------
 - Added Plants vs Zombies: Battle for Neighbourville Read Only profile
 - Added the ability to update a games profile SDK when the game is updated
 - Added the ability to merge ShaderBlockDepot changes from multiple mods

v1.0.5.7
--------
- Added FIFA20 full profile
- Updated SDK for SWBF2
- Updated SDK for BFV
- Updated SDK for Anthem

v1.0.5.6
--------
- Fixed an issue where newer format EBX were not rewriting correctly

v1.0.5.5
--------
- Fix for legacy db changes causing game to crash in Madden20
- Small fix for ShaderBlockDepot boolean edits

v1.0.5.4
--------
- Added Madden20 full profile
- Added Plants vs Zombies Garden Warfare read only profile
- Added more inline classes to SWBF2 profile
- Fixed an issue that would result in the pitch in FIFA19 appearing white (as well as potentially other bundle related issues)
- Fixed a couple of type info generation related issues for Mass Effect

v1.0.5.1
--------
- Fixed importing mods made in a prior patch causing error/crash

v1.0.5
------
- Added read only profile for Anthem
- Added read only profile for Battlefield V
- Added read only profile for Need for Speed Rivals
- Added discord RPC functionality
- Added mod category grouping to the mod manager
- Added a patch summary window when a game has been updated showing which files have been added/modified/removed
- Added profile selection window to mod manager
- Added an options window for configuring some basic Frosty options
- Added FIFA19 full profile (editing now enabled)
- Improved start times of the application and apply times for most games
- Fixed affected files listing freezing up the UI when mods have thousands of edited files
- Updated SDKs to the latest patch version

v1.0.4.5
--------
- Added a Battlefield4 profile
- Fixed an issue with Windows 10 update 1809 unable to launch modded games
- Updated various SDKs to latest patch version
- And other nice things

v1.0.4.4
--------
 - Added a read-only FIFA19 profile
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
 - Fixed some 7z mod import issues

v1.0.4.2
--------
 - Fixed the modding process for Star Wars: Battlefront II after the latest patch changed the layout
 - Added taskbar progress to all tasks with a progress bar

v1.0.4.1
--------
 - Can now load other language databases via config using category Init and key Language (some examples include English,Russian,SimplifiedChinese,TraditionalChinese,etc.)
 - If language database for specified language does not exist, editor will not crash

v1.0.4
------
 - Config selection at launch
 - NFS Payback support
 - Dialog paths saved to INI
 - Various UI tweaks
 - daimod files can be imported and configured via Frosty Mod Manager

v1.0.3.1
--------
- Fixed texture replacement crashing in SWBF2
- Added verification for symbolic link creation, error produced if any failed to create.
- Fixed issue with ini file getting corrupted causing a crash, now ini is recreated (user must reselect executable)

v1.0.3final
-----------
- Added Star Wars: Battlefront 2 game profile
- Updated SDKs for various games
- Set bcrypt.dll to compile without any VC dependencies (may or may not fix peoples issues)

v1.0.3alpha4
------------
- Added Fifa18 game profile
- Added custom splash screen banners for each supported game
- Moved back to v1.0.2b bcrypt.dll until issues can be resolved properly

v1.0.3alpha3
------------
- Fixed bcrypt.dll compilation issues
- Fixed issue with DAI infinite load when a specific bundle was edited
- Fixed issue with DAI and insufficient memory, attempting to load localized texts

v1.0.3alpha2
------------
- Fixed out of date SDK used in MEA
- Packaged fifaconfig workaround with editor

v1.0.3alpha
-----------
- Fixed an issue with compressing certain files (Compression Failed error)
- LZ4 compression now used to compress data for games that use it (MEC, SWBF)
- Drastically reduced time and storage capacity it take to apply mods for all games
- Added support for DragonAge, NeedForSpeed, Fifa17

v1.0.1a
-------
- Hotfix to not try and open a superbundle if it does not exist, but the toc does.

v1.0.1
------
- All ThirdParty DLLs are now unblocked automatically
- Added an exception window for all unhandled global exceptions

v1.0.0 (Public Release)
-----------------------
- First release
