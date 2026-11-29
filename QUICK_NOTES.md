# Frosty Mod Manager quick notes

The short version of what changed. Full notes: [PATCH_NOTES.md](PATCH_NOTES.md).

DAI = Dragon Age: Inquisition, DAV = Dragon Age: The Veilguard, MEA = Mass Effect: Andromeda.

Questions or problems? Join the Discord server: https://discord.gg/Fwxf3sxRu5

## 1.7.6

- ModData Build Log files now go in the Logs folder, one per build, instead of log.txt in the Frosty folder
- The Mod Manager Options page is sorted into groups: Launch, Mods & ModData, Logging, Interface, Performance and Updates. Saved settings are kept
- 'Print Log' is now called 'ModData Build Log'
- The 'Applying Thread Count' option is gone. Applying mods uses CPU Threads and CPU Priority (Options > Performance), like the cache
- Having both the Launch Platform and DatapathFix plugins on no longer breaks the launch. DatapathFix wins (Steam/Epic only, untested)
- The Launch Platform plugin now waits for the game to exit before closing Steam and the EA app (EA app tested, Steam/Epic untested)
- DAI and MEA: Steam copies are no longer asked to turn on the DatapathFix plugin. If it's on, turn it off in Options to get the Steam overlay back (untested)
- DAI: DAI Mod Manager's Patch.daimod is no longer installed as a mod. If 'Official Patch' by Bioware is in your mod list, remove it and apply again
- Long messages in the Installation Report window now wrap instead of being cut off
- DAI: .daimod settings windows now work like DAI Mod Manager's, including on/off options, colour settings and dropdowns
- New 'Automatic Log Cleanup' option (Options > Logging), off by default, deletes old Diagnostic Logging and ModData Build Log files
- Frosty offers to end a game stuck in the background when you launch, or explains how in Task Manager (new 'Terminate Stuck Game' option, on by default)
- New Mod Manager look with five themes (Options > Interface > Theme): Dark (default), Light, Frosty, Dark Frosty and Original (the classic Frosty greys)

## 1.7.5

- The window shown while mods are applied now looks like the cache window and can show each step and what each CPU thread is doing
- New 'Progress View' option (Options) for the apply and cache windows: Detailed (default) or Simple (one line, as before)
- DAI: .daimod texture mods converted with the original Frosty no longer show rainbow or black noise (ModData rebuilds once, no re-import needed)
- DAI: when two mods change the same texture, only the winning mod's texture is used
- DAI: mods that remove things from DLC and multiplayer areas now work there too (same one-time ModData rebuild)
- DAI: mods that change small files packed inside the game's data now take effect
- The Launch Platform plugin is back: start the game through the EA app, Steam or Epic (off by default, Steam/Epic untested)
- A plugin that fails at launch no longer closes the Mod Manager
- Discord support links are hidden for now (the Frosty team's servers don't support this version)
- The download now includes README, PATCH_NOTES, the detailed CHANGELOG and these quick notes
- DAI: converted .daimods that match your game skip the 'different game version' warning. A short note names any file a later patch changed
- New 'Diagnostic Logging' option (off by default) writes a much more detailed log to the Logs folder, ready to send in

## 1.7.4

- DAI and MEA: applying mods is faster, most of all with many mods
- Launching with an unchanged mod list is quicker, and the log times each step of applying mods
- MEA: now gets the Bioware Localization plugin 1.1.1.2 text fixes too (ModData rebuilds once)
- DAI: DAI Mod Manager saves load again (Frosty asks first, change or undo in Options > Dragon Age Inquisition). Back up saves first: new saves then only load through Frosty

## 1.7.3

- No more deleting Caches or ModData after an update: Frosty rebuilds them itself when needed. Both are now version-controlled.
- DAI: .daimod mods can be installed straight from a .zip, .7z or .rar
- DAV: the EA app version no longer asks for a new SDK
- New SDKs after a game patch are made much faster
- DAI: the Bioware Localization plugin is now 1.1.1.2, so mod texts no longer go missing (mostly non-English)
- DAI and MEA: old-format mods are no longer cut short while loading
- DAI and MEA: the Dex menu no longer shows up when ReShade is installed
- Clearer message when a mod doesn't fit your game version
- Old mod collections no longer show the Dex icon
- DAI: a broken .daimod no longer closes the Mod Manager
- DAI and MEA: Steam copies launch through Steam again (untested)
- DatapathFix plugin settings are now kept per game (Steam/Epic only, untested)

## 1.7.2

- DAI: ModData is much smaller (about 7 GB down to 2 GB in one setup) and loads faster

## 1.7.1

- MEA: now fully supported, and texture mods no longer hang when loading saves or changing areas
- DAI: replaced textures no longer sparkle or look pixelated
- Other games can be opened with an 'untested' note instead of being blocked

## 1.7

- One Mod Manager for DAI and DAV
- DAV: faster cache build and a new loading screen
- DAI: Frosty no longer asks for a new SDK
- A mod that fails to load is skipped instead of closing the Mod Manager
- Check for Updates looks at this fork's releases
