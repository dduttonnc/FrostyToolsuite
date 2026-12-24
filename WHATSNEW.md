# What's new in Universal Frosty Mod Manager 1.8

The full list is in [QUICK_NOTES.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/QUICK_NOTES.md).

After updating, ModData is rebuilt once for Dragon Age: Inquisition, The Veilguard, Mass Effect: Andromeda, Dead Space and NFS Unbound. It happens by itself on the next launch and there's nothing to delete.

## New in 1.8

- **Blurry Veilguard outfits**: turn on Repair Blurry Mod Outfits and outfit mods that blur or smear with FSR, XeSS or frame generation look sharp again. Off by default.
- **Veilguard swap mods together**: Frosty now combines the bundles of all your swap mods, so you usually don't need a custom swap library. Experimental, on by default.
- **Hair mods on every Mesh Quality in Inquisition**: hair that only showed on Ultra can show on all settings. Experimental, off by default.
- **Delete Everywhere**: right-click a mod to remove it from Frosty, every pack and your download folders in one go. Files go to the Recycle Bin.
- **Safer restores**: before you restore a backup, Frosty shows what you would lose, and Mods Only brings back just the mods.
- **Dead Space text mods work**, like the new names in DEAD SPACE - RE-ENGINEERED.

## Fixed in 1.8

- No more silent crash on Windows 11 24H2 and later while a game opens
- Import Pack makes the pack again, and Export Pack includes every file the mods need
- A pack that still lists an uninstalled mod no longer crashes Frosty
- Mods bigger than 2 GB install from a .zip, .7z or .rar
- Inquisition: converted .daimods like Blue Faction Uniforms no longer crash the game in Haven
- Andromeda: older 4K texture mods like Suvi Tweak no longer load forever
- Dead Space on Steam: Frosty starts Steam first when it's closed, so the game no longer stops with 'Unable to initialize SteamAPI'
- Adding, removing and uninstalling lots of mods at once is much faster

## Coming from an older Frosty?

| | Original Frosty 1.0.6.3 | J-Lyt's Frosty 1.0.7 | This version |
|---|---|---|---|
| Veilguard, Dead Space (2023) and NFS Unbound | No | Made for Veilguard | All three, next to Inquisition, Andromeda and the Battlefront games |
| Several Veilguard swap mods at once | No Veilguard support | Needs a custom swap library | Combined for you (experimental) |
| Two mods change the same outfit | Only in the conflict list | Only in the conflict list | Warns you before launch and lets you choose |
| Back up settings, packs and mods | By hand | By hand | Built in, with restore |
| Find installed games | Scan reads the Windows registry | Scan reads the Windows registry | Scan also reads your Steam and Epic libraries (Epic untested) |
| Mods over 2 GB in a .zip | Fails | Fails | Installs |
| Sharing a pack | Leaves out .archive files and collections | Leaves out .archive files and collections | Complete |
| Linux and Steam Deck | No built-in support | No built-in support | Experimental |
| Look | One theme | One theme | Several themes, icon sets, layouts and text sizes |

## Good to know

- Universal Frosty Mod Manager is a community fork, built on the work of the Frosty team, J-Lyt and HarGabt.
