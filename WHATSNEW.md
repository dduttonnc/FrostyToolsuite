# What's new in Universal Frosty Mod Manager (UFMM) 

The full list is in [QUICK_NOTES.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/QUICK_NOTES.md).

After updating, ModData is automatically rebuilt once for Dragon Age: Inquisition, The Veilguard, Mass Effect: Andromeda, Dead Space and NFS Unbound. Editor is in testing.

**Support Discord:** https://discord.gg/Fwxf3sxRu5

**Non-Discord Support:** https://www.nexusmods.com/dragonageinquisition/mods/4697?tab=bugs 

## New in 1.9 (not released yet)
- **DAI:**
  - **Combine Bundle Edits**: many character and outfit mods come with a bundle edit, so an area of the game loads the bodies and clothes they need. When several mods change the same area, Frosty now uses all their bundle edits together. Before, only the top mod's edit counted. Experimental, on by default.
  - **Keep the bundle edit files that come with your mods.** Frosty only combines the ones you have applied. It doesn't create missing ones.

## New in 1.8 vs 1.0.6.3 and 1.0.7
- **General:**
  - DAI, DAV, MEA, Dead Space and NFS Unbound all in one Mod Manager
  - Add categories manually (right-click a category to turn on manual mode) or let the MM handle it (set by mod creators).
  - Much faster SDK, cache, and Mod apply using optimized code in parallel (use CPU core settings in app) - especially for DAI/DAV.
  - **Delete Everywhere**: Right-click, Delete Everywhere. This deletes the mod from Frosty and all folders listed in options under input. Files go to the Recycle Bin.
  - **Safer restores**: before you restore a backup, UFMM shows what you would lose if anything
- **DAI:**
  - Full support for .daimods (no need to use DAI MM anymore and **MUST** set the game to a vanilla state if coming from DAI MM). 
  - Adds support for scripted .daimods and reconfiguring without reinstalling them
  - Hair that only showed on Ultra can show on all settings. Experimental, off by default.
  - Fixes mods that cause spiky shadows, spiky outlines, or "exploding" gear
- **DAV**
  - FSR Blurry Outfits: Turn on Repair Blurry Mod Outfits and outfit mods that blur or smear with FSR, XeSS, or frame generation look sharp again. Off by default.
  - Swap Library Mods: Frosty now combines the bundles of all your swap mods, so you usually don't need a custom swap library. Experimental, on by default.

## Fixed in 1.8

- **DAI:** converted .daimods like Blue Faction Uniforms no longer crash the game in Haven
- **MEA:** older 4K texture mods like Suvi Tweak no longer cause infinite loading
- **DSR on Steam:** Frosty starts Steam first when it's closed, so the game no longer stops with 'Unable to initialize SteamAPI'
- **DSR (2023):** Mods that change text in game now work properly
- **General**
  - No more silent crash on Windows 11 24H2 and later while a game opens
  - Import Pack makes the pack again, and Export Pack includes every file the mods need
  - A pack that still lists an uninstalled mod no longer crashes Frosty
  - Uninstalling a collection keeps the mods you had before it or that your packs use, and uninstalled mods go to the Recycle Bin
  - Packs with % or letters like é in the name can be launched
  - Mods bigger than 2 GB install from a .zip, .7z or .rar
  - Adding, removing and uninstalling lots of mods at once is much faster

## Coming from an older Frosty?

|                                              | Original Frosty 1.0.6.3                   | 1.0.7                                             | This version                                                        |
| -------------------------------------------- | ----------------------------------------- | ------------------------------------------------- | ------------------------------------------------------------------- |
| Veilguard, Dead Space (2023) and NFS Unbound | No                                        | Made for Veilguard, NFSU, or DSR in 3 different versions | All three, next to Inquisition, Andromeda and the Battlefront games |
| Several Veilguard swap mods at once          | No Veilguard support                      | Needs a custom swap library                       | Combined for you (experimental)                                     |
| Two mods change the same outfit              | Only in the conflict list                 | Only in the conflict list                         | Warns you before launch and lets you choose                         |
| Back up settings, packs and mods             | By hand                                   | By hand                                           | Full backup and restore built in                                    |
| Find installed games                         | Scan reads the Windows registry           | Scan reads the Windows registry                   | Scan also reads your Steam and Epic libraries (Epic untested)       |
| Mods over 2 GB in a .zip                     | Fails                                     | Fails                                             | Installs                                                            |
| Sharing a pack                               | Leaves out .archive files and collections | Leaves out .archive files and collections         | Complete                                                            |
| Linux and Steam Deck                         | No built-in support                       | No built-in support                               | Experimental                                                        |
| Look                                         | One theme                                 | One theme                                         | Several themes, icon sets, layouts and text sizes                   |
