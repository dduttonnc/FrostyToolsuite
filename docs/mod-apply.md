# Applying mods and ModData

Frosty doesn't change the game's data files to apply mods. It does change a few files in the game folder at launch: the dlls listed under Launch, the Mirror's Edge Catalyst offline fix when the player put its dll in Frosty's folder (replaces a game dll, keeping a backup), FIFA 17 to 20's `fifaconfig.exe`, and the DatapathFix plugin, which swaps the game's exe on some setups. It builds a copy of the changed data in `ModData\<pack>` inside the game folder, links the rest to the game's data, and starts the game with `-dataPath` pointing there.

Everything here is in `FrostyModSupport/FrostyModExecutor.cs` unless a file is named.

## Who calls it

`FrostyModExecutor.Run(fs, cancelToken, logger, modsFolder, packName, extraArgs, modPaths)`:

- Launch and Build ModData in the main window (`MainWindow.ApplyMods`). Build ModData sets `BuildOnly`, Rebuild sets `ForceRebuild` too.
- Launch on the Load Profile window and desktop shortcuts (`QuickLaunch`). These first run it with `CheckOnly` to see whether ModData is up to date. If it isn't, the Mod Manager loads as usual and builds it from there. If it is, they run it again with `NoBuild` to launch.

Launch plugins (Launch Platform, DatapathFix) run before it, only when launching (`PluginManager.RunPreLaunchActions`). For SWBF2 copies from the EA app, Launch Platform is on by default (`LaunchDefaults`), since the EA app starts the game itself and that start gets no `-dataPath`. When the game doesn't show up within a minute, Launch Platform offers to restart the EA app and launch again. DatapathFix's leftovers are cleaned up before that, with the game's own exe put back first (`DatapathFixFiles.CleanUp`).

## Load order

`modPaths` is the pack's applied mods in their saved order, and a later mod beats an earlier one when both change the same asset. 'Bottom wins' shows that order as it is. 'Top wins' (saved as `ApplyModOrder` = `Priority`) only flips how the list is drawn, by docking the items from the bottom (`orderComboBox_SelectionChanged`). The mods are applied the same way in both.

## Does ModData need building?

`RunMods` decides before it loads anything. ModData is (re)built when:

- `<patch folder>\mods.json` is missing, or its list differs from the applied mods. Each entry has the mod's name, version, category, file name and a hash made of the file's size and last write time. For legacy mods (converted .daimods too) the hash also covers the `_NN.archive` files, and for a collection the mods it lists and their archives. The list is made before the mods are read, so a mod file replaced during a build is picked up next time.
- The game was patched: the `head` in ModData's layout.toc isn't the game's (`IsSamePatch`). The old ModData folder is deleted.
- `<patch folder>\moddata_version.txt` doesn't match. Its first line is the game's `DataVersions.ModDataVersion`, plus a few words for some options that change what is written (DAI, DAV, NFS Unbound and SWBF2, see `ModDataMarker`). Its second line stamps mods.json's time and size, so ModData that another Frosty version rebuilt is caught too. Lines three and four are only for the log line after Rebuild: hashes of what the mods change and of the files that were written.
- One of ModData's links to the game's data is missing or broken.
- Rebuild was asked for.

To make every player's ModData for one game rebuild once, raise that game's `ModDataVersion` in `FrostySdk/DataVersions.cs`.

## The build, step by step

The step names are the ones in the log and the progress window.

1. **Loading the cache.** Reuses the Mod Manager's loaded asset manager when it's for the same game folder and `head`, otherwise loads one (see [cache.md](cache.md)).
2. **Loading mods.** Collections are expanded into their mods. New format mods go through `ProcessModResources`, legacy ones (including converted .daimods) through `ProcessLegacyModResources`. Both fill the same tables:
   - `m_modifiedEbx`, `m_modifiedRes`, `m_modifiedChunks`: the winning version of each changed asset
   - `m_modifiedBundles`: per bundle hash, what to Add, Modify and Remove
   - `m_addedBundles`, `m_modifiedSuperBundles`, `m_addedSuperBundles`
   - `m_archiveData`: sha1 to compressed data, with a reference count so data no mod uses any more is dropped
   - A handler edit replaces an unchanged game file that an earlier mod only added to bundles. Another mod's full file stays, and the log warns.
   - Text tables are the exception (`IFullVersionHandler`, `FullVersionTexts` in BiowareLocalizationPlugin): a mod's full table, like a translation, is combined with other mods' single texts in load order. A full table wins over an earlier edit only where its text differs from the game's, and a later full table replaces an earlier one.

   Then, for DAI only, `CombineDaiBundleLists` combines the bundle lists of areas that several mods change (it doesn't add bundles that no mod lists), see [dai.md](dai.md).
3. **Applying handlers.** Custom handlers (from plugins) turn their merged data into the final asset. Then, for DAI only, `ReconcileTextureChunks` and the outfit repair (`RepairDaiShadowSections`), see [dai.md](dai.md). For DAV, in this order, `RepairDavDepthCopies` (off by default), `FillEmptyMeshParts` and `FillMissingListIds`, see [dav-and-mea.md](dav-and-mea.md). The first two get their routine from the mesh plugin through `ExecutionAction`, since FrostyModSupport can't reference a plugin.
4. **Cleaning up ModData.** From here on `ModDataChanging` is set, so a cancel asks first (unless 'Ask Before Stopping an Apply' is off). Old tocs, sbs, cats and mods.json are deleted (layout.toc and the links stay). Missing links to the game are made: elevated `mklink` commands in a `run.bat` (every % doubled, `chcp 65001` first when a path has non-English letters), or .NET symlinks when 'Alternate SymLink Method' (`UseAltSymLink`) is on. Under Wine or Proton (`WineSupport`) file links are hard links and folder links are Linux symbolic links made with `ln -s` in a `/bin/sh` script. Wine can't delete a Linux folder link, and deleting a Linux file link from Windows code deletes the file it points to, so every Linux link in a folder is removed from Linux before Frosty deletes or cleans that folder. Hard links to read-only game files go the same way, and read-only copies are made writable, as Windows code can't delete a read-only file. The game's cas files are linked and its cas.cat files copied.
5. **Applying mods.** Tasks on `WorkerPool`, using the action class for the game (one per superbundle, except FIFA 19/20 and Madden 20, one per catalog):

   | Action (file in `Actions/`) | Games |
   |---|---|
   | `SuperBundleAction` (StandardModExecutor) | DAI, MEA and every game not listed below |
   | `CasBundleAction` (CasModExecutor) | DAV, Dead Space, NFS Unbound, NFS Heat, Anthem, PvZ BfN, FIFA 21/22, Madden 22/23 |
   | `ManifestBundleAction` (ManifestModExecutor) | SWBF2, BFV, Squadrons |
   | `FifaBundleAction` (FifaModExecutor) | FIFA 19/20, Madden 20 |

   For DAI and MEA the biggest superbundles start first. Each task writes a new toc and sb for its superbundle if a mod touches it. A patch toc or sb nothing changed is linked from the game instead, and a superbundle that only exists in the base data and isn't touched gets nothing in the patch folder.
6. **Writing archive data.** New data goes into new cas files numbered after the game's last one, and each catalog gets a new cas.cat that lists the game's entries and the new ones (`WriteArchiveData`). For SWBF2, data other than the bundles themselves goes into the first catalog only, since many catalogs share it. `CasBundleAction` games (DAV, Dead Space and the others in its row) have no cas.cat and write their new cas files during step 5 instead, one open file per catalog, because a split superbundle has a toc in several install folders and each toc entry names its own folder.
7. **Writing manifest.** initfs (for SWBF2 `BattlefrontModelMemory` raises the model memory in it after the mods, if that option is on), layout.toc (for DAI every superbundle with an .sb in ModData's patch folder is marked `delta`), Dex mods (DAV) and last of all mods.json and moddata_version.txt. Writing those two last means a build that stops part way is rebuilt next time.

A nearly full drive stops the build (`MinFreeSpaceGB`, 10 GB by default). `CheckRoomForBuild` runs before step 4, so a pack that can't fit leaves ModData alone. `CheckFreeSpace` runs during steps 5 and 6, and then `StopForDiskSpace` deletes the unfinished ModData.

A cancel waits (up to 5 minutes) for the superbundle tasks to finish before ModData is touched (`WaitForBundleTasks`), since they keep the .sb files open.

The game keeps ModData's files open, and the EA app can start it again seconds after `EndRunningGame` ended it. So the check runs again before step 4 and, after a build, before the launch. A game that comes back within a minute is ended once more without asking. `CleanModData` retries the deletes of step 4 (and of ModData from an older game patch) while a file is in use, and `Run` turns a file in use in a later step into a message.

## The ModData folder (DAI)

```
<game>\ModData\<pack>\
  Data\                      link to <game>\Data
  Update\<each DLC folder>\  link to <game>\Update\<DLC folder>
  Update\Patch\package.mft   written on every launch and build (patch version, see dai.md)
  Update\Patch\Data\
    layout.toc, initfs_win32
    mods.json, moddata_version.txt
    <superbundle>.toc / .sb  rewritten by the apply, or links to the game's
    <catalog>\cas.cat        rewritten
    <catalog>\cas_NN.cas     links to the game's, plus new ones with mod data
```

MEA is the same idea with `Patch` in place of `Update\Patch\Data` and the whole `Update` folder linked. Games with no patch folder (DAV, Dead Space, NFS Unbound, Battlefield V) rebuild the `Data` folder layout instead and link each cas file. Dead Space ignores `-dataPath`, so its exe is placed inside ModData and started from there (`PrepareExeInModData`).

## Launch

After ModData is ready (or was already up to date):

- DAI: `DaiPatchVersion.WriteModDataManifest` writes ModData's package.mft (see [dai.md](dai.md)). This also runs for Build ModData.
- Every game except DAI, BF4, NFS 2015 and NFS Rivals: Frosty's `CryptBase.dll` (`FrostyModSupport/ThirdParty`) is copied into the game folder, and an old `bcrypt.dll` there is deleted. It's the signature bypass that lets these games accept modified data. **We haven't documented how it works inside.**
- DAV: the `version.dll` early loader (`StartupShim`), see [dav-and-mea.md](dav-and-mea.md).
- Mirror's Edge Catalyst: the offline fix, when it's on. Frosty doesn't ship it any more (antivirus false positives), so it's only copied from `ThirdParty\MecOfflineFix` if the player put xpawelsky's dll there. Otherwise Launch warns when it isn't in the game folder (`MainWindow.CheckMecOfflineFix`).
- Linux (Proton): Wine swaps a DLL it also ships (cryptbase, version) for its own copy unless told otherwise, so `WineLaunch` sets `HKCU\Software\Wine\AppDefaults\<exe>\DllOverrides` to `native,builtin` for them. Frosty's own prefix gets it through the registry. For a Steam copy the game runs in `steamapps\compatdata\<app id>\pfx`, so the same key is added to the end of that prefix's `user.reg` (Wine merges a key that appears twice; the file is backed up once as `user.reg.frosty-backup`). If that prefix doesn't exist yet, Frosty asks the player to start the game once from Steam.
- `LaunchGame` starts `<profile key>.exe -dataPath "<ModData\pack>"` plus the game's command line arguments. Steam copies of DAI and MEA (a `steam_appid.txt` in the game folder, DatapathFix off) and the 'Launch Game Using Steam Protocol' option go through `steam://run/<app id>//<args>/` instead. Under Proton, so do Steam copies of any game (an `appmanifest` in a Linux Steam library, DatapathFix and Launch Platform off): Proton's steam.exe passes the link to Linux Steam, which starts the game in its own prefix with its own saves. DatapathFix is turned off once for those copies (`TurnOffUnneededDatapathFix`), because with it on `LaunchGame` starts the exe in Frosty's own prefix instead. For DAV with no extra arguments, when the game's Launch Options in Steam (`localconfig.vdf`) already pass the pack's `-dataPath`, Frosty opens `steam://rungameid/<app id>` with no arguments, since Steam asks before passing outside arguments but not its own Launch Options.
- Dead Space (Steam copies): `SteamFirst.Wait` runs before `LaunchGame`. It starts Steam if it's closed and waits until `HKCU\Software\Valve\Steam\ActiveProcess` has a signed-in account (`ActiveUser`) and the `pid` of the running steam.exe, at most as long as the Longest Wait for Steam option says. Without Steam the game stops with "Unable to initialize SteamAPI".
- Dead Space: `ShowFirstStartMessage` runs right after that. Windows keeps shaders per exe path and each pack starts the game from its own ModData folder, so a new pack's first start is slow. It shows when the Show the First Start Message option is on and the pack has no `FrostyLastLaunch.txt` yet, or the last start in it was cut short: closed after 20 to 180 seconds, with no earlier start that lasted longer. Under 20 seconds can be the EA app starting the game again, so that doesn't count. The file holds `start|closed|mark` (UTC ticks). The mark is `ready` once a start lasted 180 seconds or its close time isn't known, and `short` while the last real start was cut short.

## Logs

- The normal log gets each step's time, the slowest superbundles and a memory line.
- 'ModData Build Log' (`PrintLog`) saves a `ModDataBuild_<date>` file in `Logs` listing the superbundles, bundles and chunks the mods added or changed. Developer builds always write it.
- 'Diagnostic Logging' adds detail on links, files and checks (`DiagnosticLog`).
