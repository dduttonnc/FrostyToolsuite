# Frosty Mod Manager: detailed changes

The detail behind [PATCH_NOTES.md](../PATCH_NOTES.md): what changed in the code and which files. Same three sections, newest first:

1. [Frosty by dduttonnc](#1-frosty-by-dduttonnc): v1.7.9.1, v1.7.9, v1.7.8, v1.7.7.2, v1.7.7.1, v1.7.6, v1.7.5, v1.7.4, v1.7.3, v1.7.2, v1.7.1, v1.7 and v1.0.6.4-dai.1
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

Frosty Editor changes are in [EDITOR_CHANGELOG.md](EDITOR_CHANGELOG.md).

# 1. Frosty by dduttonnc

Code changes are marked with a `[DAI fix]` comment (`[DAV fix]`, `[MEA fix]`, `[DS fix]`, `[SWBF2 fix]`, `[MEC fix]`, `[NFSU fix]` and `[SWBF fix]` for those games' own changes, `[Linux fix]` for Wine and Proton).

## Not released yet

Data numbers: DAI ModData 10 -> 12.

### New
- Delete Everywhere, on applied, installed and Not Installed mods (list and drawer), several at once. `ModDelete.Planner` works from a fresh `InputMods.Scan`: an installed mod's `.fbmod`, `.archive` files and `DAI originals` copy, plus the input copies whose `DuplicateKey` (with `InstalledName`, so a `.daimod` matches its `.fbmod`) and SHA-256 content both match. An archive only counts when the mod is its only `.fbmod`/`.daimod` and it has no archive, `.fbpack` or `.fbcollection` in it. Split archives are left alone. Nothing in a game's Mods folder is treated as an input copy. A mod an installed collection lists is refused. `ModDelete.Run` takes the mod out of all packs, deletes its own file first, and puts the packs back when that file can't be deleted. An `.archive` stays when its `.fbmod` does. Pack entries are matched by file (`SameModFile`), since a pack keeps the old object after a mod is installed again (`FrostyModManager/ModDelete.cs` (new), `FrostyModManager/Windows/MainWindow.Delete.cs` (new), `FrostyModManager/Windows/DeleteModsWindow.xaml` (new), `FrostyModManager/Windows/DeleteModsWindow.xaml.cs` (new))
- New `RecycleBin.Send`: `IFileOperation` on its own STA thread, with a progress sink that stops the delete when Windows wouldn't use the Recycle Bin. Under Wine the file is moved to the Linux trash with its `.trashinfo`, in the folder Wine uses itself. Wine's own recycling asks and then deletes for good when the trash can't take a file, so it isn't used. Untested on Linux (`FrostyModManager/RecycleBin.cs` (new))
- `BackupTools.BackUp` takes the files about to be deleted and adds the ones outside the Mods folder under `Input Folder Mods/` (Restore ignores them). It returns null when no backup was saved, else the files left out, and Back Up First only deletes after a complete backup. New `BackupTools.ShowTask` waits for the task to end when its window is closed early with Alt+F4 (`FrostyModManager/BackupTools.cs`)
- Warning and report use `GameWarnings` keys `NoWarnDeleteEverywhere` and `NoDeleteEverywhereReport`, for all games at once, cleared by `ShowWarningsAgain` (`FrostyModManager/GameWarnings.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

### UI
- Installing a mod whose `gameVersion` isn't the game's `head` only adds the Installation Report line when the new global option `ReportOtherGameVersions` (Mods & ModData, default off) is on. `LoadMod` builds one warning for every game in `GameVersionWarning`: earlier or newer by comparing the numbers, both shown through `DiagnosticLog.DescribeGameVersion` (which names Veilguard patches), and a 'may have been' wording for 0 (converted .daimods that didn't match the game). It replaces the Veilguard per-patch strings and the number that only `FROSTY_DEVELOPER` builds showed. `ModDescriptionConverter` no longer puts '(WARNING: ...)' lines above the description: `FrostyModDescription` and the Applied Mods description pane show the warnings in a box with the warning icon (`ModWarningsConverter`). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Themes/Generic.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Remove Mod(s) renamed to Uninstall Mod(s) everywhere, `uninstallModButton_Click` split into `UninstallMods` and `AskUninstallMods`, which also take a mod that was installed again in the same session out of the current pack. Applied Mods menu: Disable/Enable, Unapply, Uninstall, Delete Everywhere (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.Delete.cs`, `FrostyModManager/DaiOfficialPatch.cs`)
- Options sidebar is now the Mod Manager's only Options page, in both layouts: `SetUpSidebar` only checks for the Editor, which keeps the tabs. `OptionsSidebar` and `UsesOptionsSidebar` removed. The old `OptionsWindowWidth/Height`, `OptionsFoldedGroups` and `OptionsFoldedOnce` keys are now Editor only (`FrostyPlugin/Windows/OptionsWindow.Sidebar.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml`)
- The property grid's ? icon above the description gets the tooltip 'Description of the selected setting' (`FrostyPlugin/Themes/Generic.xaml`)

### QoL
- `SdkUpdateWindow`: Skip on page one (`DialogResult` false, hidden when `TypeLibrary.GetSdkVersion()` is 0) and Cancel on page two. Cancel sets a `CancellationToken` on each `SdkUpdateTask`; the process wait, the pattern scan, `DumpClasses` and `CrossReferenceAssets` check it and return early, and the window closes only once the running step has returned. Cancel is off during Creating SDK. Idea from shoushou1106 (upstream PR #366), our own code. Marked `[SDK fix]` (`FrostyPlugin/Windows/SdkUpdateWindow.xaml`, `FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`, `FrostyPlugin/Sdk/ClassesSdkCreator.cs`)
- New `InputMods.WithoutDuplicates`, run by `UpdateNotInstalled`: per global `NotInstalledDuplicates` (All, Archived, Unarchived default; `ModManagerOptionsData.InputDuplicates`) a row of the other kind is dropped when all its `DuplicateKey`s (file name without a trailing ` (N)` download number, title, version) are in rows of the kept kind, then equal rows keep the best `FolderRank`, newest file, path. The drawer count adds the hidden number (`FrostyModManager/InputMods.cs`, `FrostyModManager/Windows/MainWindow.InputMods.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- `FolderListWindow`: numbered rows, Move Up and Move Down, Alt+Up/Down and a mouse drag that swaps rows without an OLE drag. List order is the folder priority. `InputFoldersChanged` only rescans when the set of folders changed (`FrostyPlugin/Windows/FolderListWindow.xaml`, `FrostyPlugin/Windows/FolderListWindow.xaml.cs`, `FrostyPlugin/Controls/Editors/FrostyFolderPathEditor.cs`, `FrostyModManager/Windows/MainWindow.InputMods.cs`)
- `BackupTools.Restore` asks through the new `RestoreBackupWindow` (Restore Everything, Mods Only, Cancel) instead of a message box. `NotInBackup` compares `manager_config.json` on disk with the backup's and lists games, packs, `ProfileCategories` and option keys only the current one has. Mods Only copies into the current mods folder, writes no settings, makes no safety copy and returns `modsOnly`. Default backup names end in `HH.mm` (`FrostyModManager/BackupTools.cs`, `FrostyModManager/Windows/RestoreBackupWindow.xaml` (new), `FrostyModManager/Windows/RestoreBackupWindow.xaml.cs` (new), `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)
- `SaveSafetyCopy` only deletes copies past the newest 10 (`SafetyCopiesKept`) that are also older than 30 days (`SafetyDaysKept`) (`FrostyModManager/BackupTools.cs`)
- Linux: new `WineSupport.HostDocuments` (`WINEHOMEDIR` plus `user-dirs.dirs`, home when there is no Documents) is the first of `SafetyFolders` and where `BackupTools`' file dialogs start. `MoveLinuxSafetyCopies` moves older safety copies there at startup, and `WineSupport.IsInPrefix` makes saving inside the prefix ask first. Marked `[Linux fix]`, tested on a Steam Deck (`FrostySdk/WineSupport.cs`, `FrostyModManager/BackupTools.cs`, `FrostyModManager/App.xaml.cs`)

### Performance
- `FrostyPack.AddMods`/`RemoveMods` change the list and call `Refresh` once (one `Config.Save`, one `AppliedModsUpdated`). Add, Remove and pack import use them. `UninstallMods` runs `RefreshFilter` once after its loop. `UpdateConflicts` finds resources through a name hash to index `Dictionary` instead of `FindIndex`, which hashed the name again for every entry. Delete Everywhere skips the Resources tab rebuild per mod and does one at the end (`FrostyModManager/FrostyPack.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.Delete.cs`)
- Startup pack load uses `FrostyPack.LoadMod` (no save), then writes each changed pack with `WriteToConfig` and calls `Config.Save` once. Before, every applied mod in every pack saved `manager_config.json` again (`FrostyModManager/FrostyPack.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)

### General
- `.daimod` is named for DAI only: the Install Mod file filter leaves it out for other games, `InputModFolders` description reworded, and the old-format line in `LogModDiagnostics` names it for DAI only (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- New `MirrorsEdgeOfflineFix.RemoveOldShippedCopy`, called at Mod Manager startup: deletes `ThirdParty\MecOfflineFix\Engine.BuildInfo_Win64_retail.dll` only when it is 30,720 bytes (the copy shipped in 1.7.7.1 to 1.7.9-A3; xpawelsky's release dll is 30,208), `LICENSE.txt` next to it when it is 2,911 or 2,851 bytes, then the folder if empty. Each step is caught on its own; a failed delete logs a warning asking the player to delete the folder. Sizes only, so antivirus isn't triggered by reading the file. Game folder copies are not touched. Marked `[MEC fix]` (`FrostyPlugin/MirrorsEdgeOfflineFix.cs`, `FrostyModManager/App.xaml.cs`)
- `AppDomain.UnhandledException` handler marked `[HandleProcessCorruptedStateExceptions, SecurityCritical]` writes the error to the log files and flushes them. Access violations and errors on other threads used to close Frosty with nothing logged. New `DiagnosticReport.LogPreviousCrash`, run in the background at startup, reads Application Error 1000 events (matched on the exe's full path) and .NET Runtime 1026 events since the previous `Log_` file was started, and logs a warning per crash with the event text (`FrostyModManager/App.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)

### DAI
- New `FixDaiHairLods`: a hair MeshSet whose LOD0 alone differs from the game's (`DaiHairLods.OnlyLod0Changed`) gets LOD0's sections, bones and buffer sizes in every LOD (`DaiHairLods.CopyLod0`) and LOD0's data in every LOD chunk, when per-game `DaiHairLodFix` is on or the player says yes to the new box (`NoWarnHairLods`). DAI `ModDataVersion` 10 to 11. Marked `[DAI fix]` (`FrostySdk/DaiHairLods.cs` (new), `FrostySdk/FrostySdk.csproj`, `FrostySdk/DataVersions.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/SharedConfig.cs`, `FrostyModManager/GameWarnings.cs`, `FrostyModManager/Windows/MainWindow.Conflicts.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- New `IsPlainFolderInsteadOfLink`: a plain folder where a base folder link belongs (`Data`, `Update/<DLC>`), with a different file id than the game's folder, makes `LinkUsable` false, so ModData is rebuilt. `RemovePlainFolder` deletes it with `DeleteKeepingGoing` and logs it, or stops with a message if it can't, and `RunSymbolicLinkProcess` no longer counts a plain folder as a made link. DAI only, not under Wine. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- `.daimod` import stamps `gameVersion` with the game's `head` only when `DaiPatchCheck.FindChangedFiles` checked at least one file and every enabled 'modify' ebx/res had an `originalSha1` that parsed, was found in the game and matched, on top of no changed files and no bundle fallback. An 'add' of an ebx/res the game already has counts as unchecked too, since it replaces the game's copy (new `uncheckedFiles` out count). Duplicates are matched on type and name, so a res no longer hides behind an ebx of the same name. A stamped mod also gets a second description line, 'The game files it changes match your game, but later patches could still affect it.', under the unchanged `(Converted from .daimod)` first line, which `DaiOfficialPatch`, `DaiCanReconfigure` and `FrostyModExecutor` (also in older versions) look for. Otherwise it stays 0 and the log gives the reason. Before, unhashed or missing files were skipped and a mod with nothing to check was stamped too. Chunks are not compared. Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml.cs`)

### DAV
- Linux, DAV Steam copies with no extra launch arguments: new `WineLaunch.LaunchOptionsHaveDataPath` reads the game's `LaunchOptions` from Steam's `userdata/<id>/config/localconfig.vdf` (user from `loginusers.vdf` MostRecent, else the newest file; read only). When its last `-dataPath` after `%command%` matches the pack, `LaunchGame` opens `steam://rungameid/<appid>` instead of `steam://run/<appid>//<args>/`, so Steam's custom arguments prompt doesn't show. Otherwise it logs the Launch Options line to add. Untested on Linux. Marked `[Linux fix]` (`FrostySdk/WineLaunch.cs`, `FrostyModSupport/FrostyModExecutor.cs`)

### Bug fixes
- Profiles that need a key (DAV, Dead Space, NFS Unbound): Launch, Build/Rebuild ModData and the desktop shortcut launch pass `Key1` to `FileSystemManager.Initialize`, so the file system made for applying mods reads the encrypted initfs like the one made at startup. Reported by shoushou1106 (upstream PR #358), our own code (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/QuickLaunch.cs`)
- With no FsFile mods, initfs_win32 is copied from the game when its date or size differs (copies keep the game's date), not only when the game's is newer, so a removed FsFile mod no longer leaves its initfs behind (`FrostyModSupport/FrostyModExecutor.cs`)
- `SdkUpdateWindow` tries the original Frosty's four type info patterns (1.0.6.x and 1.0.7) after `48391D...` for every profile, since the Veilguard base had dropped them. The SWBF/SWBF2-only fallback is folded in (`FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`)
- `FrostyModDescription`: the screenshots strip (`PART_ScreenshotArea`, row now `Auto`) starts collapsed and shows once a screenshot is loaded. Reported by AdamRaichu (upstream PR #369), our own code. Marked `[DAI fix]` (`FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Controls/FrostyModDescription.cs`)
- `SdkUpdateWindow`: closing the window (X) while a step runs is treated as Cancel, so the step can't keep using `AssetManager` while loading carries on (`FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`)
- `uninstallModButton_Click` deletes files through `DeleteModFiles`: the `.fbmod` and its own `<name>_NN.archive` files (`ModArchives`), keeping any file still listed by another installed mod or collection (`ModFilesInUse`, new `FrostyModCollection.ListedModPaths`). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Mod/FrostyModCollection.cs`)
- Installing a mod copies, and installing over an existing one deletes, only that mod's `<name>_NN.archive` files (`ModArchives`). The old `<name>*.archive` patterns also matched other mods. Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- Loose `.fbmod` install in `InstallMods`: refuses a source that is the Mods folder copy itself, or a target file still there after the same-name check (collection members), deletes orphan `<name>_NN.archive` files first, and turns copy `IOException`s into install errors, removing what was copied. Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- `UpdateDrawer` refreshes the list's default view. `Items.Refresh()` only raises a reset once a sorted view over a plain `List` is up to date, so the drawer kept its old rows (`FrostyModManager/Windows/MainWindow.InputMods.cs`)
- Linux: new `WineSupport.EndXalia` ends `xalia.exe` (Proton's gamepad helper, started by Proton's explorer for every session) through a toolhelp snapshot, called at Mod Manager startup and again when the main window has loaded. With Xalia running, the Installation Report froze the UI thread on Proton Experimental 11 (wine-mono's WPF); `PROTON_USE_XALIA=0` fixed it for the reporter, and so did a test build of this fix with no launch option. `FROSTY_KEEP_XALIA=1` skips it. `FrostyWindow`'s hook also swallows `WM_GETOBJECT` under Wine, so WPF never builds automation peers for Xalia or the on-screen keyboard helper, `tabtip.exe` (`FrostySdk/WineSupport.cs`, `FrostyControls/FrostyWindow.cs`, `FrostyModManager/App.xaml.cs`)
- Converted .daimods: when `DaiReuseGameChunkIds` moves a texture onto the game's chunk id it also returns the game's bundles for the texture (`textureGameBundles`), and `ProcessLegacyModResources` skips the texture's res and chunk actions for any other bundle except `chunks`. The chunk add there had become a modify, which only touches chunks a bundle already has, so those bundles got the header with no chunk and the game failed in `CreateTexture2D` with E_INVALIDARG (Blue Faction Uniforms in Frostback `dsg_0000_global`). Each texture left out gets a Diagnostic Logging line. DAI `ModDataVersion` 11 to 12. Reported by NoelMoonStone. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DataVersions.cs`)
- New `TaskbarProgress.For(window)`: a detached `TaskbarItemInfo` per window whose `Changed` event sends only `SetProgressState` and `SetProgressValue` through our own `ITaskbarList3`, sent again on `TaskbarButtonCreated`. `Window.TaskbarItemInfo` is no longer set anywhere, so WPF never calls `ThumbBarAddButtons`/`ThumbBarUpdateButtons`, which crashed with an AccessViolationException in explorerframe.dll (`TaskbarList::_ThumbBarUpdateButtons`) on Windows 11 24H2 and later. A plugin that reads `Window.TaskbarItemInfo` now gets null (`FrostyPlugin/Windows/TaskbarProgress.cs` (new), `FrostyPlugin/Windows/FrostyTaskWindow.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileTaskWindow.xaml.cs`, `FrostyPlugin/FrostyProfileTaskWindowLogger.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/DesktopShortcut.cs`)

## 1.7.9.1

Tag `2026.12.10.2`. No data numbers changed.

### Bug fixes
- SWBF2: new `StarWarsIISDK.dll` for game version 527683, made from the EA app copy (`FrostySdk/Profiles/StarWarsIISDK.dll`)
- Star Wars Battlefront (2015): new `StarWarsSDK.dll` for game version 1482633, made from the EA app copy (`FrostySdk/Profiles/StarWarsSDK.dll`)
- SWBF2 and Star Wars Battlefront (2015): `SdkUpdateWindow` also tries the type list registration pattern, since the first one is gone from the December 2026 exe. Function types named with their signature become `Delegate_<guid>`, and SDK compile errors always go to Errors.txt (`FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`, `FrostyPlugin/Sdk/ClassesSdkCreator.cs`)
- SWBF2: ShaderBlockDepot reads and writes block type 5 (`ShaderParamNameBlock`), whose parameter name tables stay shared between blocks on save, relocations included. Unknown block types throw (`Plugins/MeshSetPlugin/Resources/ShaderBlockDepot.cs`)
- A new launch's diagnostics game watcher replaces the previous one, and each game process is watched once (`FrostyPlugin/DiagnosticReport.cs`)

## 1.7.9

Tag `2026.12.10.1`. Data numbers: DAI ModData 6 -> 10.

### New
- Linux under Wine/Proton (`WineSupport.IsWine`, from ntdll `wine_get_version`): ModData file links are hard links and folder links are Linux symbolic links made by a `/bin/sh` script, since Proton 10's `CreateSymbolicLinkW` is a stub and Wine deletes the target when a Linux file link is deleted. Linux links under a folder are removed before each ModData delete (the delete is refused if that fails), Scan reads the Linux Steam libraries, log lines name Wine/Proton, and Diagnostic Logging counts ModData files with more than one hard link as links. Tested with DAV (Steam) on a Steam Deck (Proton 11) (`FrostySdk/WineSupport.cs` (new), `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/ManageModDataWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Linux (Proton): Wine loads its own cryptbase and version.dll, so Launch sets them to `native,builtin` under `AppDefaults\<exe>\DllOverrides` in Frosty's prefix and the game's Steam prefix (`user.reg`, backed up once). Steam copies launch through `steam://run`. Marked `[Linux fix]` (`FrostySdk/WineLaunch.cs` (new), `FrostySdk/FrostySdk.csproj`, `FrostyModSupport/FrostyModExecutor.cs`)
- New `ModConflicts.Find` lists applied mods whose mesh or texture res overlap where the lower mod keeps a file of its own in the same folder group (two levels above the file). `ModConflictsWindow` shows the groups with Turn Off and Ignore (per game `IgnoredModConflicts`). `CheckModConflicts` runs on Launch, Build ModData and Apply Mod(s) and logs every overlapping pair. Global `WarnModConflicts` (default on). Reads new format and legacy mods (`FrostyModManager/ModConflicts.cs`, `FrostyModManager/Windows/ModConflictsWindow.xaml`, `FrostyModManager/Windows/MainWindow.Conflicts.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Load Profile categories in both views of the Split View and Shelves layouts: player-made groups saved in global `ProfileCategories`, `ProfileCategoryAssignments` and `ProfileFoldedCategories`, gong drag and drop, right-click menu, Expand All and Collapse All. Not Supported is a fixed group nothing moves in or out of. Category order is the player's (header drag with a `FrostyProfileCategory` data object, or Move Up/Down). New Manual sort, a `ManualGameOrder` comparer over global `ProfileManualOrder`. No groups until one is needed, and a header double-click no longer loads the selected game (`FrostyModManager/Windows/PrelaunchWindow2.Categories.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Load Profile Layout drop-down (global `ProfileLayout`: Original, v3 shown as Split View, v4 shown as Shelves; an old v2 value opens Original). One `ConfigurationListView` moves between the layout roots. Original and Shelves top bars share one order: View, Sort, extras, then Layout and Supported Games. Original has no groups, drag, category menu or Manual sort (`CategoriesShown`). Split View and Shelves get their own templates, group styles, search filter, Untested converter and per-layout window sizes. `UpdateMinSize` sets the window's minimum size from the measured bars and the clicked game's options, and Shelves has its own CPU Threads drop-down bound to the Original one. Shelves Detailed cards use the new `CardColumnsPanel`: as many 380-wide columns as fit, never fewer than two (`FrostyModManager/Windows/PrelaunchWindow2.Layouts.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- `SupportedGamesWindow` lists every `ProfilesLibrary.ProfileKeys` profile as Supported (`PrelaunchWindow2.IsTested`), Not Supported (`IsNotSupported`, reason from `NotSupportedShort`) or Untested. Button in all three layouts (`FrostyModManager/Windows/SupportedGamesWindow.xaml`, `FrostyModManager/Windows/SupportedGamesWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostySdk/ProfilesLibrary.cs`)
- Input Mod Folders: global `InputModFolders` (folders split on ';', new `FrostyFolderListEditor` adds one per Browse). `InputMods.Scan` walks them on a background thread once the window is idle and reads only the header of each .fbmod/.daimod, loose or in .zip (System.IO.Compression, 7-Zip fallback), .7z and .rar, cached in `%LocalAppData%\Frosty\input_mods_cache.json` by path, size and write time. The Available Mods `ItemsSource` is now `AvailableModsSource`, a live list of `availableMods` followed by `NotInstalledMod` rows (not `IFrostyMod`, so nothing can apply or uninstall them). They group as 'Not Installed', last, folded at startup; a source is hidden once one of its mods is installed by file name or title. Install runs `InstallMods`. `IsCompressed` ignores case (`FrostyModManager/InputMods.cs` (new), `FrostyModManager/Windows/MainWindow.InputMods.cs` (new), `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/MainWindow.ModFiles.cs`, `FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/FrostyModManager.csproj`, `FrostyPlugin/Controls/Editors/FrostyFolderPathEditor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

### UI
- Rename to Universal Frosty Mod Manager / Editor: window titles, message box captions, tray, About, crash box, log, splash and assembly title. Exe names unchanged. New 16 to 256 px `AppIcon.ico` (`FrostyModManager/AppIcon.ico`, `FrostyPlugin/AppIcon.ico`, `FrostyEditor/AppIcon.ico`, `FrostyModManager/Controls/SplashHeader.xaml`, `FrostyPlugin/App.cs` and the files with captions)
- UIv2 with the category list off: `ShowV2Columns` puts the UIv1 `GridView`, item style and Reset Column Widths back (`FrostyModManager/Windows/MainWindow.UIv2.cs`)
- Title bar logo: new `AppLogoMoon` (two `EllipseGeometry`, Exclude) and `AppLogoFlake` geometries drawn with `AccentGradientBrush` and `IconBrush` in the `FrostyWindow` template. `FrostyDockableWindow.ShowAppLogo` shows it instead of the window's icon, set on the Load Profile, profile select, key prompt, install errors and mod conflicts windows (`FrostyControls/Themes/Generic.xaml`, `FrostyControls/FrostyDockableWindow.cs` and those windows' .xaml)
- `FillThemeMenu` builds the UIv2 Theme drop-down and the new UIv1 `themesMenuItem`: themes, then a UI Layout section that sets `UILayout` and runs `ApplyLayoutAndPanes` once the menu closes (`FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyModManager/Windows/MainWindow.xaml`)
- UIv2 category list: subcategories fold (arrow, double-click, Left/Right keys) and Expand All / Collapse All buttons. Folded state shares `AvailableModsFoldedGroups` with the grouped list (`FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.ModFiles.cs`)
- Property grid sub groups: a layout row named 'Group/Sub' puts its settings in a sub group (`IsSubCategory`, indented with `KeepsChildPadding`). Folding, Expand/Collapse All and the remembered folds include them as 'Group/Sub'. Options uses it for Main Window/Mod Lists and Mods & ModData/Mod Folders. Global `OptionsFoldedOnce`: the first open folds every group except Launch (`FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- UIv2 Options sidebar: global `OptionsSidebar` (default on, Options > Theme) with `UILayout` UIv2 hides the tabs and shows `sidebarList` (entries from `managerEntries`, game pages, plugin pages) and one grid per page. `FrostyPropertyGrid.ShowCategories` shows the entry's groups through a `ListCollectionView`, `FilterAsync` lets the search filter every page, `FilterBarVisible` hides the grid's filter row. Own size and fold keys (`OptionsSidebarWindowWidth/Height`, `OptionsSidebarFoldedGroups`), last entry in `OptionsSidebarPage` (`FrostyPlugin/Windows/OptionsWindow.Sidebar.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/FrostyCore.csproj`)
- UIv2 category list width: `v2SidebarGrip` (a `Thumb` on its right edge) sets `v2SidebarColumn`, at least 150 and leaving 250 for the mods, saved in global `V2CategoriesWidth` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.UIv2.cs`)

### QoL
- `ModTooltipConverter` always makes a tooltip with the title and `IFrostyMod.Filename`, plus the description excerpt when there is one. The Applied Mods description panel (`appliedModDescFile`) and `FrostyModDescription` (`PART_FilePanel`, `PART_ShowInFolder`) show the file name. New Show in Folder on both list menus runs `explorer /select` on the full `IFrostyMod.Path` (`FrostyModManager/Windows/MainWindow.ModFiles.cs` (new), `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Controls/FrostyModDescription.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/FrostyModManager.csproj`)
- New `FollowAppliedSelection`: a single mod clicked in Applied Mods (keyboard focus in the list) is selected in Available Mods, a collection's mod as its collection. Its group and parent groups are unfolded (`UnfoldModGroup`), UIv2 switches its category list to the mod's category, and mods the filter hides are skipped. Global option `AppliedSelectsAvailable` ('Find Applied Mods in Available Mods', Options > Main Window, default on) (`FrostyModManager/Windows/MainWindow.ModFiles.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Not Installed drawer: `notInstalledDrawer` in column 0 of the Available Mods grid (UIv2 moves it to `v2DrawerHost` between the category list and the mods), a `ListBox` over `notInstalledMods` sorted by title with its own search filter. Its Width animates 0 to 340. While it's open the Not Installed rows and the UIv2 category are hidden from Available Mods (`FrostyModManager/Windows/MainWindow.InputMods.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyModManager/Windows/MainWindow.ModList.cs`)
- Available Mods right-click: Remove Mod / Remove N Mods asks Yes/No, then runs `uninstallModButton_Click` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Highlight New Mods: global `HighlightNewMods` (default on) and per-game `NewMods` (file names). `InstallMods` marks every mod it adds, a click or keyboard move onto a mod clears it. `NewModGroupConverter` and `ModGroupCountConverter` bold the UIv1 group header and add '*', `V2Category.IsNew` does the same in the UIv2 sidebar. `NewModVisibilityConverter` shows a 'New' badge on the mod row in both layouts (`FrostyModManager/Windows/MainWindow.NewMods.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.ModFiles.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- New `FolderListWindow`: `FrostyFolderListEditor`'s folder button opens it to add, change, remove or open folders one at a time (`FrostyPlugin/Windows/FolderListWindow.xaml`, `FrostyPlugin/Windows/FolderListWindow.xaml.cs`, `FrostyPlugin/Controls/Editors/FrostyFolderPathEditor.cs`, `FrostyPlugin/FrostyCore.csproj`)
- Global `NotInstalledDrawerKeepOpen` opens the drawer at startup without the animation and hides its close button. A `Thumb` on the drawer's right edge resizes it (220 px up to the grid width minus 250), saved as global `NotInstalledDrawerWidth`. In UIv2 the drawer's contents slide in from the right (`TranslateTransform` on `notInstalledDrawerPanel`) (`FrostyModManager/Windows/MainWindow.InputMods.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Column sort: `GridViewColumnHeader.Click` cycles ascending, descending, off. `ModColumnSort` sorts inside the category (`ModCategoryGrouping.CompareCategories`), global `AvailableModsSort` (`FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/MainWindow.xaml`)
- Filter: `TextChanged` restarts a 250 ms timer that runs `RefreshFilter` (global `FilterAsYouType`, default on). Esc clears. The clear on `LostFocus` is gone, so Apply keeps the text (`FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- `clearNewButton` calls `NewMods.Clear`, shown while `NewMods.AnyNew`. Apply Mod(s) and double-click run `ClearNewMods` on the applied mods (`FrostyModManager/Windows/MainWindow.NewMods.cs`, `FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Applied Mods menu: `appliedModsUnapplyMenuItem` runs `removeButton_Click`, shown when a mod (not a category row) is selected (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- New `GameWarnings.Confirm` and `GameWarningWindow`: a warning with an optional list and link and a 'Don't warn me again for this game' box. A tick saves the profile in global `NoWarnUntested`, `NoWarnAntiCheat` or `NoWarnSwapLibrary` ('|' separated), only on Continue. `PrelaunchWindow2.ConfirmUntested` uses it instead of the Yes/No box. Options 'Show Turned Off Warnings Again' (`ShowWarningsAgain`, Mods & ModData) clears all three on save (`FrostyModManager/GameWarnings.cs`, `FrostyModManager/Windows/GameWarningWindow.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Live filters: `SelectedProfile_AppliedModsUpdated` queues one `RefreshFilter` at Background priority while the Applied or Not Applied filter or the Applied column sort is on. `Window.Activated` reads the Input Mod Folders again (`StartInputModScan`) once the first scan is done and the last one is over 5 s old, so files deleted or downloaded meanwhile leave or join Not Installed (`FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Shift at start skips `UseDefaultProfile2`: `App.ShiftAtStart` (read first in `Application_Startup`) or `App.ShiftHeld` when the remembered profile would load, the same `GetAsyncKeyState` check as the Editor (`FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- `ModManagerOptionsData.InputFolderProblem` refuses the Mods folder in use (custom or `Mods`) and folders in it, in the folder list (`FolderListWindow.FolderCheck` via `FrostyInputModFoldersEditor`) and in `Validate` on save (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Windows/FolderListWindow.xaml.cs`, `FrostyPlugin/Controls/Editors/FrostyFolderPathEditor.cs`)

### Performance
- Available Mods virtualizes: `IsVirtualizingWhenGrouping`, Standard mode, pixel scroll, and `BuildOnlyVisibleRows` turns `CanContentScroll` back on for the GridView `ScrollContentPresenter` (the theme template sets it off). `ModGroup_Loaded` sets each group's fold both ways from `foldedModGroups`, since a group is built again when it scrolls back. A column click only sets `CustomSort` (`FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyModManager/Windows/MainWindow.xaml`)

### General
- New `PrelaunchWindow2.IsNotSupported` for online-only profiles that will never be supported (`PVZ.Main_Win64_Retail`, `Anthem`, `NFSOL`, `BF2042`). `FrostyConfiguration.NotSupported` and `ListName` add '(Not Supported)' to the Load Profile list in both views. Load and Quick Launch stay disabled, a double-click shows a message, and a desktop shortcut, `-profile` start or remembered profile for one shows a Not Supported message instead of loading it. The Editor's list is unchanged (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/DesktopShortcut.cs`, `FrostyPlugin/FrostyConfiguration.cs`)
- New `[Testers]` section in the About window credits, thanking ɱετλτίκί and flowersforthemachines. Both files stay UTF-8 with BOM (`FrostyPlugin/Credits.txt`, `FrostyPlugin/CreditsFMM.txt`, `README.md`)
- Anti-cheat games that aren't 100% online (`PrelaunchWindow2.antiCheatProfiles`: `GW2.Main_Win64_Retail`, whose EA AntiCheat refuses `CryptBase.dll`) load like other games. `FrostyConfiguration.AntiCheat` adds '(Anti-cheat)' to `ListName`, Split View shows an Anti-cheat badge and its rows and Shelves names use `ListName`. `CheckAntiCheat` (Launch, Build ModData), `ConfirmAntiCheat` (Load Profile Launch) and desktop shortcuts show `AntiCheatWarning` through `GameWarnings.AntiCheat`. Nothing about the launch changes. GW2 skips the SDK update in `SplashWindow`, since its anti-cheat stops the dump. Marked `[GW2 fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.Layouts.cs`, `FrostyModManager/Windows/MainWindow.Conflicts.cs`, `FrostyModManager/DesktopShortcut.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModManager/Windows/SupportedGamesWindow.xaml.cs`, `FrostyPlugin/FrostyConfiguration.cs`)

### DAI
- `ProcessLegacyModResources` adds a modify action for every game bundle that holds an asset a legacy mod (converted .daimod, FBMODV1 to V3) modifies, so DLC bundles get it too. `ReconcileTextureChunks` then swaps the texture chunk there. Binary (DLC) bundles keep chunk meta in another order than chunks, so a removed chunk's meta is found by its `h32` (`m_removedChunkHashes`). DAI `ModDataVersion` 6 to 7. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`, `FrostySdk/DataVersions.cs`)
- `ProcessLegacyModResources` puts each texture chunk of a converted .daimod (description starts with '(Converted from .daimod)') back whole: range 0 to the chunk size, logical offset 0, firstMip 0. The converter's split at the header's first mip showed speckles up close and broken textures on Low. New `DaiReuseGameChunkIds` puts each texture's new chunk back under the game's chunk id (header patched, the chunk's per-bundle remove dropped and add made a modify), since brand-new ids showed garbage on Low and Very Low. DAI `ModDataVersion` 7 to 9. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DataVersions.cs`)
- New `DaiCarryMeshChunks`: for a mesh a legacy mod modifies, every game bundle the mod doesn't list gets the mesh's new chunks added and the game chunks the mod removes taken out, as in the listed bundles. Chunk ids come from the mesh's six LODs (`ReadDaiMeshChunkIds`), and each removed chunk's meta is found by the mesh name hash. `KeepWinningMeshChunks` drops a removal of any chunk the winning mesh still uses (two mods on one mesh). DAI `ModDataVersion` 9 to 10. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DataVersions.cs`)
- New `DaiOfficialPatch` spots a converted Patch.daimod (title 'Official Patch', author 'Bioware', '(Converted from .daimod)' description). It gets a warning and `FrostyPack.AddMod` skips it. At startup an applied one, or a pack entry whose file is in `Mods\DragonAgeInquisition\Blocked`, is taken off every pack, its files move to `Blocked` and a message says why. Installing it as a .fbmod is refused. Backup leaves it and `Blocked` out, Restore writes it to `Blocked`. Marked `[DAI fix]` (`FrostyModManager/DaiOfficialPatch.cs` (new), `FrostyModManager/BackupTools.cs`, `FrostyModManager/FrostyPack.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)

### DAV
- `HasRootResource` is set from a per-game table, `MainWindow.SwapLibraryFiles` (DAV: `levels/root/rootlevel/rootlevel/description`), so another game is one more line (`FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- `rootDescriptionFilterButton` keeps mods where `HasRootDescription` (the mod or a collection member has `HasRootResource`). Shown only while two or more installed mods have it (`SwapLibraryModCount`, collection members counted one by one) (`FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.xaml`)
- `ModCategoryGrouping.Convert` puts `HasRootDescription` mods in a group keyed `<Root Description>` (no player category can hold '<') as well as their own category (a name list, so WPF adds them to both), first in `GroupOrder` and in `GroupNames`, while global `RootDescriptionGroup` (default on), the list is grouped and two or more installed mods have the flag. `UpdateRootDescriptionButton` regroups when that changes. The UIv2 category list adds it under All Mods, and those mods stay in their categories there too. It shows as global `RootDescriptionGroupName`, default 'Needs Custom Swap Library'. Its right-click menu has Rename Group, Use the Default Name and a greyed Delete Group. Manual categories can't move mods into it (`FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/MainWindow.ListTools.cs`, `FrostyModManager/Windows/MainWindow.ModFiles.cs`, `FrostyModManager/Windows/MainWindow.UIv2.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Swap library warning on Launch and Build ModData: two or more enabled applied mods (collection members counted one by one) with `HasRootResource` (`SwapLibraryWarningMods`). `CheckModConflicts(..., withSwapLibrary: true)` puts it at the top of `ModConflictsWindow` (`swapPanel`, own tick box) when conflicts show, else `CheckSwapLibrary` opens it as a `GameWarnings.SwapLibrary` box. Text from `SwapLibraryWarning` ('both' for two mods). The group header, its right-click menu and the warning link to Naerys's swap library guide (`SwapLibraryTutorial`, a Google Doc) (`FrostyModManager/Windows/MainWindow.Conflicts.cs`, `FrostyModManager/Windows/ModConflictsWindow.xaml`, `FrostyModManager/Windows/ModConflictsWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml`)
- Dex page: `dexTabItem`, `v2DexTab` and the Dex menu show for every DAV profile. `dexInstalled` (d3d11.dll or DAVE.asi) drives `dexHintText` (not installed, or no dex.json in ModData) and the Install item. New `dexPagePanel` holds the hint, a Nexus link (`dexInstall_Click`) and `LoadedDEXMods`, and UIv2 moves the panel (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.UIv2.cs`)

### Star Wars Battlefront (2015)
- `ConfirmUntested` no longer asks 'Untested Profile' for `starwarsbattlefront` and lists it with the tested games. The Editor still asks. Marked `[SWBF fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- New `ProfilesLibrary.AddYear` adds " (2015)" to the profile's display name and to `FrostyConfiguration.GameName`, so the Load Profile list, title bar and messages in both programs name the right game. The profile key and saved settings don't change. Marked `[SWBF fix]` (`FrostySdk/ProfilesLibrary.cs`, `FrostyPlugin/FrostyConfiguration.cs`)

### Mirror's Edge Catalyst
- `ThirdParty\MecOfflineFix` is no longer shipped (antivirus false positives). `MirrorsEdgeOfflineFix.Install` still installs a dll put there, otherwise logs a warning with the download link. Launch shows 'Offline Fix Needed' with the link when the fix isn't in the game folder, turned off per game like the other warnings. Marked `[MEC fix]` (`FrostyPlugin/MirrorsEdgeOfflineFix.cs`, `FrostyModManager/Windows/MainWindow.Conflicts.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/GameWarnings.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModSupport.csproj`)

### Bug fixes
- A cancelled apply waits for the superbundle threads before ModData is deleted (they kept the .sb files open, so `Directory.Delete` threw and crashed the Mod Manager). Superbundles not started yet are skipped, the delete retries and only logs a warning if a file stays locked. The window says 'Cancelling...'. Once `ModDataChanging` is set the cancel asks first, unless global `ConfirmStopApply` ('Ask Before Stopping an Apply', Options > Mods & ModData, default on) is off; 'Don't ask again' turns it off. New `FrostyTaskWindow.EnableCancel`, and Esc no longer cancels twice (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Mods for another game: `VerifyMod` returns -2 for new-format mods too (new `FrostyModReader.ProfileName`) and gives the mod's profile. Install errors name both games with short names (new `GameNames`, `WrongGameMods`). Archives report each refused .fbmod, loose -1 and -3 no longer pass the version check, and a collection that fails to load is reported and removed. Startup moves wrong-game .fbmods (with their .archive files) to `Mods\<profile>` and lists them. If a file with that name is already there it asks Yes/No to send the stray copy to the Recycle Bin (`FrostyModManager/GameNames.cs` (new), `FrostyModManager/WrongGameMods.cs` (new), `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/IO/FrostyModReader.cs`, `FrostyModManager/FrostyModManager.csproj`)
- DatapathFix's launch step isn't created when the plugin is off for the game, its question is answered and no swapped exe is left, so its DatapathFix.exe isn't rewritten on every load. It's created at launch if turned on later. Options skips its Save when its page is unchanged. Marked `[DAI fix]` (`FrostyPlugin/Managers/PluginManager.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Applied Mods drag and drop: a drop gong doesn't handle (outside its lists) left its `DragDropPreview` popup open. New `ModListDragHandler` closes it after every drag, the window's `DragOver` refuses anything but files, and a transparent drop space under `appliedModsList` moves the mods to the end. Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.FloatingPanes.cs`)
- UIv2 Plugins page: the detail values had no `Foreground` and inherited a dark one. They use `FontColor` now (`FrostyModManager/Windows/MainWindow.xaml`)
- `WindowChrome.CaptionHeight` was 32 for every window, so the 10 px under the 22 px `FrostyDockableWindow` title bar acted as the caption. New `CaptionAreaHeight` (32, dockable 22) sets it and the right edge hit test. `FrostyDockableWindow` ignores `WM_NCLBUTTONDBLCLK` on the caption, since it has no maximize button (`FrostyControls/FrostyWindow.cs`, `FrostyControls/FrostyDockableWindow.cs`)
- Applied Mods drag and drop in Top wins: rows are docked from the bottom, but gong works in list order, so the drop landed past the shown line and the line jumped. `AppliedDropInfoBuilder` makes `AppliedDropInfo`, which sets the insert index from the half of the row under the mouse, and `AppliedInsertionAdorner` draws the line on that edge (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml`)
- Resources tab: GridView sizes an auto column on its first layout only, which could miss the rows in UIv2. `FitResourceColumn` resets the Resource column to auto once the list is shown, so it fits the names again (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- `WindowStateToThicknessConverter` reads the window rect when `WindowState` changes, so a window maximized before it showed kept its normal rect as the `WindowBorder` margin. `RefreshMaximizedMargin` updates it on `SizeChanged` and `LocationChanged` while maximized (`FrostyControls/FrostyWindow.cs`)
- Move to Category menus: WPF menu headers take a single `_` as an access key and hide it, so category names go through `MainWindow.MenuText`, which doubles each `_`. Also the Load Profile category menu. Reported by flowersforthemachines (`FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/PrelaunchWindow2.Categories.cs`)

## 1.7.8

Tag `2026.12.02.1`. Data numbers: DAI ModData 4 -> 6.

### New
- New Mod Manager option `UILayout` ('Layout', `UIv1` default or `UIv2`). UIv2 is a second layout in `MainWindow`: the same controls move into it and back, with its own row templates, a category list, Plugins and Log pages and a theme picker. Keys `UIv2CompactHeader`, `UIv2CategoryList`, `UIv2Sort`. Floating Panes floats its two cards. `PluginManager.Plugins` lists every plugin found (`FrostyModManager/Windows/MainWindow.UIv2.cs` (new), `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.ModList.cs`, `FrostyModManager/Windows/MainWindow.FloatingPanes.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/FrostyModManager.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Managers/PluginManager.cs`)
- New `BackupTools` (Mod Manager, Advanced menu): a backup is a zip named `.frostybackup` with `frosty_backup.json` (type, format, date, counts), `Settings/` holding the three config files, and for a full backup `Mods/<profile>/` from the active mods folder (`FrostyModManager/BackupTools.cs` (new), `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/FrostyModManager.csproj`)
- Restore checks the manifest, keeps every path inside the Mods folder, asks whether to copy mods already there with the same size and date again, saves the current settings to `Frosty Backups` in Documents (`SpecialFolder.MyDocuments`, 10 kept, falls back to `%LocalAppData%\Frosty\Backups`), writes the settings last and restarts. `.key` files are skipped both ways
- Key backup: `BackUpKeys` zips every `*.key` in the working folder as `.frostykeys` with `frosty_keys.json`. `RestoreKeys` takes only plain `Keys/<name>.key` entries up to 1 MB, asks before replacing a different key and keeps the old one as `.key.old`. On Load Profile `Restore(true)` accepts both file types (`FrostyModManager/BackupTools.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- `Config.SkipSaves` stops the closing Mod Manager saving its old settings over restored ones. Load Profile has a Restore Backup button and is 740 wide, was 660. `ProfilesLibrary.FindDisplayName` looks a name up without switching the loaded profile (`FrostyPlugin/Config.cs`, `FrostySdk/ProfilesLibrary.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)

### UI
- List column headers: the resize grip is 9 px wide across the column edge (was 4 px inside it) and draws a `SecondaryFontBrush` line that brightens on hover. New shared option `ColumnDividers` (Options > Interface, default on) sets `ColumnDividerOpacity` (`FrostyControls/Themes/Generic.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/SharedConfig.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml`, `FrostyEditor/App.xaml.cs`)
- New `FloatingPanes` option (Mod Manager only, default off): the two main panels move into owned windows and the main window shrinks to the title bar, menu and toolbar. Window positions are saved as `FloatingBarBounds`, `FloatingAvailableBounds` and `FloatingAppliedBounds`. A minimized pane is hidden and gets a button on the toolbar. `FloatingPanesMoveTogether` makes the panes follow the bar (`FrostyModManager/Windows/MainWindow.FloatingPanes.cs` (new), `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)
- New themes `DragonAge1` to `DragonAge4` (FrostyControls/Themes/Colors). Every theme file has new keys for the art, empty in the other themes: `EventDecoGeometry` to `EventDeco5Geometry` with a brush each and `EventDecoOpacity` (five spots in the title bar, FrostyWindow template), `PaneDecoLeftGeometry` and `PaneDecoRightGeometry` with a brush each, `PaneDecoOpacity`, `PaneTintLeftBrush` and `PaneTintRightBrush` (art and a tint in the Mod Manager's two panes). New shared option `DragonAgeDayTheme` (default `DragonAge4`, or Off): from December 1 to 4 (`FrostyThemeManager.IsDragonAgeDayEvent`) `BaseOptionsData.ApplyTheme` applies it without changing the saved `Theme`. For testing, the launch argument `-dragonageday` acts as December 4 and `-dragonageday1` to `-dragonageday3` as those days.
- New `DragonAgeDayWindow` (FrostyModManager/Windows): counts down with `FrostyThemeManager.DaysToDragonAgeDay`, has a link to dragonageday.com and runs its animations from code on December 4. The Load Profile window shows it once it has loaded while `IsDragonAgeDayEvent` is true and the new Mod Manager option `DragonAgeDaySplash` ('Dragon Age Day Window', default on) is on. Its checkbox turns that option off.
- `DragonAgeDayWindow`: the 'Disable Dragon Age Day Theme' check box writes `DragonAgeDayTheme` = Off (unticked: the theme picked before, or `DragonAgeDayDefaultTheme`) and calls `ApplyTheme` at once. It starts ticked when the option is already Off.
- The pane art scales with the pane (a star-sized grid over each pane in MainWindow.xaml). Mod Manager option `CenterPaneArt` ('Center Pane Art', default off) switches between the corner and the centered grid through the app resources `PaneDecoCornerVisibility` and `PaneDecoCenterVisibility`.
- `FrostyWindow` hooks its own window messages (`ResizeWndProc`, added after the window chrome's hook so it runs first). While the left or top edge is dragged it answers `WM_NCCALCSIZE` after a `DwmFlush` with a client area one pixel taller than the window, which stops the old frame from being shown at the new position. Shared option `SmoothResize` ('Smooth Window Resize', default on) turns that off. `WM_NCHITTEST` returns the top edge and top right corner over the caption buttons while the window is not maximized.
- New Mod Manager option `FontSize` ('Font Size', 70 to 200, default 100). `FrostyFontScale` scales each window's template root with a `LayoutTransform` as it loads, and its size, minimum size and caption height with it. Windows that remember their size save it at 100% (`FrostyControls/FrostyFontScale.cs` (new), `FrostyControls/FrostyWindow.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/Windows/MainWindow.FloatingPanes.cs`)
- New Mod Manager option `IconSet` ('Icons': `Lucide`, `Tabler`, `Phosphor`, `Material`, `Ionicons` or `Original`, default `Lucide`). `FrostyIconSet` points the `IconFontFamily` resource at `ThirdParty\Frosty<set>.ttf`, a font with that set's icons on the code points of the Segoe icons, and `FrostyIconTint` swaps the few PNG icons for ones drawn from the same font's glyphs. Each set's license is in `ThirdParty\<set>-LICENSE.txt` (`FrostyControls/FrostyIconSet.cs` (new), `FrostyControls/FrostyIconTint.cs`, `FrostyControls/FrostyThemeManager.cs`, `FrostyControls/Themes/Generic.xaml`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/ThirdParty/Frosty*.ttf` (new))

### QoL
- The main window saves its normal bounds at 100% Font Size and its maximized state on close and before a restart (`MainWindowBounds`, `MainWindowMaximized`) and restores them on `SourceInitialized` when the title bar is on a screen. With Floating Panes on they are left as they were (`FrostyModManager/Windows/MainWindow.FloatingPanes.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Mod Manager Options: the Interface group is split into Theme, Dragon Age Day, Main Window and Startup and Loading in `ModManagerOptionsData.categoryLayout`. Config keys are unchanged. The Editor keeps its Interface group.
- Options window: folded groups are remembered in `OptionsFoldedGroups` as "page/group" entries (`FrostyPropertyGrid.GetCollapsedCategories` and `SetCollapsedCategories`, `OptionsWindow`). The grid's filter only matched the property name (`WorkerThreads`), never the display name ('CPU Threads'). With the new `FrostyPropertyGrid.FilterDisplayText`, set by the Options window, it also matches display names, descriptions and group names. Other property grids filter as before.
- Available Mods list (new `MainWindow.ModList.cs`): `ModCategoryGrouping` is the group converter and the sort for the list, so categories that differ only in case share one group, also after a mod is installed (that path grouped case-sensitively). Column widths are saved on close as `AvailableModsColumnWidths` (global, "Header=width" entries) and Tools > Reset Column Widths restores the XAML defaults. Folded groups are saved as `AvailableModsFoldedGroups` (per game) from the group expander's Expanded and Collapsed events and applied in its Loaded event.
- Applied Mods categories (new `MainWindow.AppliedCategories.cs`): a separator row owns the rows shown under it up to the next separator, so membership follows the Load Order view. `FrostyAppliedMod` has `IsFolded`, `IsHiddenInCategory` and `RowVisibility` (bound by `AppliedModItemStyle`) and raises `PropertyChanged`. Folded categories are saved as `AppliedModsFoldedCategories` (per game, "pack/category" entries). While a category is folded the Up and Down buttons move whole blocks (`MoveAppliedRows`) and `AppliedModsDropHandler` puts folded mods back under their category after a drop (`AppliedModsDropped`).
- Manual categories for Available Mods (`MainWindow.ModList.cs`): option `ManualModCategories` (global, default off). The group description now passes the mod itself to `ModCategoryGrouping`, which uses the player's category for the mod file when there is one. Saved per game as `ModCategoryAssignments` ("file:category" entries), `ModCategoryNames` (categories the player made, so empty ones are shown through `GroupNames`) and `ModCategoryAliases` ("old:new" entries for an author's category that was renamed, or deleted, which points it at Misc). The right-click menu is built in `BuildCategoryMenu`, and `AvailableModsDropHandler` moves dropped mods to the category under the mouse. Drag and drop on the list is only on in Manual mode.
- Subcategories (Manual mode): a category is a path, "Armor/Head/Hoods", saved the same way in `ModCategoryAssignments`, `ModCategoryNames`, `ModCategoryAliases` and `AvailableModsFoldedGroups`. The list still has one group level: each path is its own group, sorted part by part (`ModCategoryGrouping.ComparePaths`) so it follows its parent, and `ModGroupHeaderConverter` shows the last part, moved 18 px per level. `UpdateSubcategoryVisibility` hides the groups under a folded one. Aliases also match a parent, so renaming or deleting a category takes the author's subcategories along. `MaxCategoryDepth` = 5. The Title cell of a mod row gets the same indent through `ModGroupHeaderConverter` (parameter "indent"), so only that cell moves. Titles trim with an ellipsis.
- Group headers in Available Mods are a MultiBinding on `ModGroupCountConverter`: the group, its `ItemCount`, and the list's `Items` and `Items.Count`. In Manual mode a path counts every group with `IsSameOrInside`, so it includes its subcategories. `Items.Count` changes with any add, remove or filter, which updates a parent's total when only a child changed.
- Expand All and Collapse All: Available Mods sets every group's Expander (`SetAllModGroupsExpanded`, so each one is saved by `ModGroup_Toggled` as before), Applied Mods adds or removes every category of the pack in `AppliedModsFoldedCategories` (`SetAllAppliedCategoriesFolded`). `FrostyPropertyGrid.FoldButtons` shows `PART_ExpandAllButton` and `PART_CollapseAllButton` beside the filter (`SetAllCategoriesExpanded`); only the Options window sets it. The Applied Mods right-click menu now also opens without Reconfigure when the pack has categories.

### Performance
- `FrostyModExecutor.ReleaseBuildData` clears the mod data and asset lists when a build ends, also on errors, and compacts the large object heap once (`FrostyModSupport/FrostyModExecutor.cs`)
- In the Mod Manager the executor uses `App.AssetManager` and `App.ResourceManager` when they belong to the same game folder and game version, instead of loading the cache again. The Editor still loads its own (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/Managers/AssetManager.cs`)

### General
- New `MemoryPeak` samples the working set and private bytes every 100 ms. The ModData build logs a "Memory:" line with the peak, what is in use after the build's data is released and the number of full collections. The cache build adds the same line to its timing report (`FrostySdk/MemoryPeak.cs` (new), `FrostySdk/LoadTimings.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- New `SharedConfig`: the settings both programs use are read and written through `shared_config.json` in `%LocalAppData%\Frosty`. The first run starts it from `manager_config.json`, each program keeps a copy in its own file, and a file watcher picks up the other program's saves while running (`FrostyPlugin/SharedConfig.cs` (new), `FrostyPlugin/Config.cs`, `FrostyPlugin/FrostyCore.csproj`)
- The shared options moved from `ModManagerOptionsData` to `BaseOptionsData`. `EditorOptionsData` has a `categoryLayout` and the new 'Share Settings With Mod Manager' (`ShareSettings`, Editor only, default on). The Options window shows the game pages in the Editor and reloads when the other program saves (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Notes are split per program. The Editor has `EDITOR_PATCH_NOTES.md`, `EDITOR_QUICK_NOTES.md`, `docs/EDITOR_CHANGELOG.md` and `FrostyEditor/EditorChangeLog.txt`. `FrostyEditor/ChangeLog.txt` is now the Mod Manager's and keeps its path, because published Mod Managers read it there (`FrostyModManager/FrostyModManager.csproj`, `README.md`)

### DAI
- New `DaiShadowRepair` runs after the mods are loaded. A visible or shadow section with more than 63 bones is split into the LOD's empty section with the same name, material, vertex layout and categories. It is cut where its triangles stop sharing vertices, or else the triangles that touch the dropped bones move to the spare section, which draws from the same vertices with the shared bones on the same slots in both bone lists. With no spare section the least used bones are merged into the heaviest bone the same vertex already has. Bone lists are added before the res pointer table, chunk sizes don't change. Option `DaiShadowRepair` ('Fix Stretched Mod Outfits', Options > Dragon Age Inquisition, per game, default on) is part of `moddata_version.txt`, so switching it rebuilds ModData. The log gets one summary line; the ModData Build Log lists each repaired mesh and each mesh left over the limit under its mod. The Load Profile window has the same setting as a Yes/No dropdown left of the patch dropdown (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModSupport/DaiShadowRepair.cs` (new), `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DataVersions.cs`, `FrostyModSupport/FrostyModSupport.csproj`)
- The binary superbundle path of `SuperBundleAction.Run` reads patched bundles with `LegacyDeltaSbReader` and opens base bundles as a `FileWindowStream`. New `matchByName` mode unpacks data only for entries whose name hash or chunk id isn't in the base bundle with the same sha1, which are the entries apply writes. Falls back to `LegacyBinarySbReader`. Same output (`FrostyModSupport/Actions/StandardModExecutor.cs`, `FrostySdk/IO/LegacyDeltaSbReader.cs`, `FrostySdk/IO/FileWindowStream.cs`)

### DAV
- The cache build reads each bundle's asset lists straight from its bytes on the worker threads (`LoadVeilguard`), and the cache file is read and written in blocks. Other games are unchanged, caches are byte-identical. Marked `[DAV fix]` (`FrostySdk/Managers/Loaders/CasAssetLoader.Veilguard.cs` (new), `FrostySdk/IO/CacheReadStream.cs` (new), `FrostySdk/Managers/Loaders/CasAssetLoader.cs`, `FrostySdk/Managers/Loaders/LoadPipeline.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/FrostySdk.csproj`)
- `StartupShim.Apply` drops a `version.dll` proxy (`FrostyModSupport/ThirdParty/FrostyStartup/version.dll`, built from the C source in `src/` with mingw-w64) into the game folder on launch. The game imports version.dll at startup, so the proxy loads before any game code; it forwards the version APIs to `%WinDir%\System32\version.dll` and pulls in CryptBase.dll as a load-time dependency, so the signature bypass is active before the game validates mod data. Some Windows 10 setups loaded CryptBase.dll too late and the game closed about a second after launch. A `version.dll.frosty` marker holds the installed file's SHA256 so Frosty only replaces or removes its own copy and leaves another tool's version.dll in place. Shared option `EarlyModLoader` ('Veilguard Early Mod Loader', Options > Launch, default on); off removes it and uses the old CryptBase-only method. Marked `[DAV fix]` (`FrostyModSupport/StartupShim.cs` (new), `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/SharedConfig.cs`, `FrostyModSupport/FrostyModSupport.csproj`, `FrostyModSupport/ThirdParty/FrostyStartup/` (new))

### Bug fixes
- Applied Mods row template: the Grid had three columns but the priority label and number used columns 3 and 4, so both fell into the last column on top of the name. It has five now, and the name trims.
- `SharedConfig.StampOwn` saves a short hash of each shared value in the program's own config (`SharedSettingsCheck`). At startup a value that no longer matches was changed by an older Frosty, so it goes into `shared_config.json` instead of being put back (`FrostyPlugin/SharedConfig.cs`, `FrostyPlugin/Config.cs`)
- `moddata_version.txt` has a second line with the time and size of `mods.json`. Older versions delete `mods.json` but keep the marker when they rebuild, so a mismatch rebuilds ModData once. Markers without the line are trusted (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- DAI and MEA: `PluginManager.CreateExecutionAction` swaps DatapathFix's startup note for one that names the copy found (`steam_appid.txt` = Steam, `.egstore` = Epic, else EA app), through `FrostyLogger.TextOverride`. The plugin itself is untouched. Steam/Epic untested (`FrostyPlugin/Managers/PluginManager.cs`, `FrostyPlugin/FrostyLogger.cs`)

## 1.7.7.2

Tag `2026.12.01.1`. No data numbers changed.

### Bug fixes
- Shortcut launches exit right after the launch unless `PostLaunch.NeededWhileGameRuns` (now public). `CloseAfterGame` and the shortcut's exit also call `Application.Shutdown` (`FrostyModManager/DesktopShortcut.cs`, `FrostyModManager/PostLaunch.cs`)
- `DeleteCache` checks for the running game before `OtherFrostyRunning` (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- `FrostySpinner` starts its rotation in code and only while visible. The template's `Forever` storyboards kept running after the window closed. The Mod Manager's splash clears the managers' logger, which kept the closed window in memory (`FrostyControls/FrostySpinner.cs`, `FrostyControls/Themes/Generic.xaml`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml.cs`)

### QoL
- New option 'Post Launch Behavior' (`PostLaunchBehavior`, Options > Launch, global, default Minimize). `PostLaunch.Apply` replaces the fixed minimize after Launch in the Mod Manager and on Load Profile. Shortcut launches are unchanged (`FrostyModManager/PostLaunch.cs` (new), `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)
- Terminate closes the window. With Launch Platform on, Diagnostic Logging on or Dead Space loaded it hides instead and `CloseAfterGame` (moved from `DesktopShortcut`) closes it once the game is gone (`FrostyModManager/PostLaunch.cs`, `FrostyModManager/DesktopShortcut.cs`)
- Minimize to System Tray hides the window behind a WinForms `NotifyIcon` with Restore, Launch and Exit. The icon is removed on restore, exit and crash. New `System.Windows.Forms` reference (`FrostyModManager/TrayIcon.cs` (new), `FrostyModManager/App.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)
- New `ChoiceDescriptions` attribute adds the picked choice's line to a dropdown setting's description in the property grid (`FrostyPlugin/Misc/CustomComboData.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Single Instance' (`SingleInstance`, Options > Interface, global, default on). `SingleInstance.Check` runs at startup and when a shortcut falls back to the full Mod Manager, waits for a parent Frosty that restarted itself, then asks to end the other copies (close first, then kill). `InstanceMarks` (named events per process) tell it when the other copy is applying mods or waiting for a game (`FrostyModManager/SingleInstance.cs` (new), `FrostyPlugin/InstanceMarks.cs` (new), `FrostyModManager/App.xaml.cs`, `FrostyModManager/DesktopShortcut.cs`, `FrostyModManager/PostLaunch.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`, `FrostyPlugin/FrostyCore.csproj`)

## 1.7.7.1

Tag `2026.11.30.1`. Replaces 1.7.7 (tag `2026.11.29.1`), which was taken down for the Dead Space fix below. Data numbers: Dead Space ModData 1 -> 2, DAV ModData 1 -> 2, NFS Unbound ModData 1 -> 2.

### New
- Tools > Create Desktop Shortcut (`DesktopShortcut.Create`) saves a `.lnk` with the game's icon that runs `-shortcut "<profile>" "<pack>"`. That start skips Load Profile, uses `QuickLaunch.Launch` and exits once the game closes. `EndOtherGames` moved to `QuickLaunch` (`FrostyModManager/DesktopShortcut.cs` (new), `FrostyModManager/App.xaml.cs`, `FrostyModManager/QuickLaunch.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`)
- Toolbar button `createShortcutButton` right of Advanced runs the same. New option 'Desktop Shortcut Button' (`ShortcutButton`, Options > Interface, default on) hides it (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

### Dead Space
- New `DeadSpaceOtherFrosty` runs before the cache loads. It finds HarGabt's proxy `dpapi.dll` and `datapath` files, a `global.ini` with `OverloadFromFolder` pointing at ModData (plus that fork's `winmm.dll` when no `.asi` plugins need it) and offers to move them to `Backups\Dead Space\<date>` in Frosty's folder. It compares the game's Data with a `DSBackup` folder (RichardHafer's and undermuz's versions copy mods into Data) and, when they differ, explains how to repair. Once clean, the cache is deleted and ModData marked for rebuild. `PrepareExeInModData` no longer links those files or `DSBackup` and removes ones already in ModData. Option `DeadSpaceCheckOtherFrosty` (Options > Dead Space, per game, default on), off = old behaviour. Marked `[DS fix]` (`FrostyPlugin/DeadSpaceOtherFrosty.cs` (new), `FrostyPlugin/FrostyCore.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)

### NFS Unbound
- `WriteInitFs` decrypts its initfs like Heat and Dead Space. Marked `[NFSU fix]` (`FrostySdk/Managers/FileSystemManager.cs`)
- The game's `shadercache` folder is linked into ModData (other games keep `shader_cache`). Marked `[NFSU fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- `ConfirmUntested` no longer asks 'Untested Profile' for it and lists it with the tested games. The Editor still asks. Marked `[NFSU fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- The SDK generator tries the original 1.0.7 type info patterns before ours. New SDK generated with it for game version 541607. Marked `[NFSU fix]` (`FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`, `FrostySdk/Profiles/NFSUnboundSDK.dll`)
- New cas files start after the highest existing index, like Dead Space. Unbound has a gap at `cas_175`, and the files after it went through ModData links into the game's `cas_176`-`cas_179`. Data number: NFS Unbound ModData 1 -> 2. Marked `[NFSU fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DataVersions.cs`)

### Mirror's Edge Catalyst
- `MirrorsEdgeOfflineFix.Install` runs on launch, copies the game's `Engine.BuildInfo_Win64_retail.dll` to `..._original.dll` and puts the fix DLL from `ThirdParty\MecOfflineFix` in its place. Option `MirrorsEdgeOfflineFix` (Options > Mirror's Edge Catalyst, per game, default on), turning it off restores the game's file. The DLL is built from xpawelsky's me-catalyst-offline-menu-fix, source unchanged (MIT, with MinHook, BSD 2-Clause), license text next to it and both credited in the About window. Marked `[MEC fix]` (`FrostyPlugin/MirrorsEdgeOfflineFix.cs` (new), `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/FrostyModSupport.csproj`, `FrostyModSupport/ThirdParty/MecOfflineFix/` (new), `FrostyPlugin/CreditsFMM.txt`, `FrostyPlugin/DiagnosticReport.cs`)
- `ConfirmUntested` no longer asks 'Untested Profile' for it and lists it with the tested games. The Editor still asks. Marked `[MEC fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)

### Bug fixes
- `GetBaseLinks` no longer adds the `Update` link when the game has no `Update` folder. The dead link failed `LinkUsable`, so ModData was rebuilt on every launch. Marked `[MEC fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- `GetNextCas` deletes a link sitting at the new cas path before writing, so mod data never goes into a game file (`FrostyModSupport/Actions/CasModExecutor.cs`)

Tag `2026.11.29.1`. Data numbers: Dead Space ModData 1 -> 2, DAV ModData 1 -> 2, so their ModData is rebuilt once.

### UI
- The Applied Mods tab shows the selected mod's description in a new resizable panel (`appliedModDescPanel`). Full Details opens the Description tab (`ShowModDescription`). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Added mod description tooltips (`ModTooltipConverter`) on the available, collection and applied mod lists. New 'Mod Description Tooltips' option (`ModTooltips`, Interface, global, on by default). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`)
- The Options window is resizable and saves its size per program (`OptionsWindowWidth`, `OptionsWindowHeight`). Its page description is resizable too (`FrostyPropertyGrid.DescriptionResizable`). Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- Discord links are back in the About window and Editor start page (`App.ShowDiscordLinks`): this version (https://discord.gg/Fwxf3sxRu5) and the original Frosty Toolsuite (https://discord.gg/sB8ZUAT). The Veilguard Support link is removed (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`, `README.md`, `QUICK_NOTES.md`)
- New Build/Rebuild ModData button. `FrostyModExecutor.Run` gets `BuildOnly` (stops before the launch steps) and `ForceRebuild`. Launch plugins are skipped. The running game check always runs for a build, but a plain build only does it once it knows ModData needs rebuilding. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- New Advanced button and Tools > Advanced: Build/Rebuild (same as the button), Delete ModData (`DeleteModData`, never follows links, reports what it couldn't delete), Open ModData Folder, Manage ModData (moved here from the Tools root), Delete Cache (`CacheTools`, only cache files). Line icons from Lucide (license in `FrostyModManager/ThirdParty/Lucide-LICENSE.txt`, credited in the README and About window) as `PathGeometry` resources in `FrostyModManager/Themes/Generic.xaml`. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/CacheTools.cs` (new), `FrostyModManager/FrostyModManager.csproj`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/CreditsFMM.txt`, `README.md`)
- After a cache delete, or a Yes when Build ModData finds the game was updated since Frosty started, the Mod Manager restarts into the same game (`-profile` argument), without touching Remember Profile Choice. New option 'Build and Advanced Buttons' (`ToolbarTools`, Interface, on by default). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The Mod Manager's Load Profile window lists one game per row, sortable (`ProfileSort`) and resizable. New 'Load Profile View' option (`ProfileView`, Interface): Detailed (default) or Simple, the old grid (`FrostyModManager/Windows/PrelaunchWindow2.xaml(.cs)`, `FrostyPlugin/FrostyConfiguration.cs`, `FrostyPlugin/Config.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Options window: new Apply button (`applyButton_Click`) saves without closing. `FrostyPropertyGrid.MarkSaved` makes bold mean changed since the last save, Options only. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`)
- The Log tab wraps long lines. New 'Wrap Log Text' option (`LogWrap`, Interface, on by default) sets the `LogTextWrapping` and `LogScrollBar` resources. Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Detailed progress view: the list keeps room for the most lines it has shown (`DetailsSizer`) and the apply list is padded to its tallest (`ProgressDetails`), so the cache and apply windows stop resizing. Marked `[DAI fix]` (`FrostyPlugin/DetailsSizer.cs`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)

### QoL
- Load Profile window: new Quick Launch button (`QuickLaunch`). `FrostyModExecutor.Run` gets `CheckOnly` (only reports `NeedsBuild`) and `NoBuild` (launches only when ModData is ready). When a build is needed the Mod Manager loads and launches (`App.LaunchAfterLoad`). After such a launch, Load or another game restarts Frosty (`-profile "<name>" -play`). If another listed game is running, Quick Launch first offers to end it (`EndRunningGame` with a game name and `nextGame`). Marked `[DAI fix]` (`FrostyModManager/QuickLaunch.cs` (new), `FrostyModManager/FrostyModManager.csproj`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- Load Profile window: new Open Folder button, and the smallest width is now 570 so the buttons fit (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Load Profile window: View dropdown left of Sort switches Detailed and Simple without reopening the window (`ApplyView`), and saves the same `ProfileView` setting as Options. Marked `[DAI fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Load Profile window: Select is renamed Load, with a divider after Quick Launch. New CPU Threads dropdown after Sort saves `WorkerThreads` like Options. Smallest width is now 660. Marked `[DAI fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)

### Performance
- DAI, MEA, SWBF2 and other games using `EbxWriter`: lookups replace list searches. Same output, much faster handler step (SWBF2 about 1.4 s instead of 64 s). Marked `[SWBF2 fix]` (`FrostySdk/IO/EbxWriter.cs`, `FrostySdk/IO/EbxReader.cs`)
- New shared cache-loading pipeline (`LoadPipeline<TToc>`) and splash list (`LoadingList`), with read-ahead for SWBF2, MEA and similar games. Caches are byte-identical and DAI, DAV and Dead Space loading is unchanged (`FrostySdk/Managers/Loaders/LoadPipeline.cs` (new), `CasAssetLoader.cs`, `LegacyAssetLoader.cs`, `ManifestAssetLoader.cs`, `StandardAssetLoader.cs`, `FrostySdk/Managers/AssetManager.cs`, `FileSystemManager.cs`, `FrostySdk.csproj`)
- `WorkerPool.DefaultThreads` is now `Environment.ProcessorCount` (was two fewer), also for the Editor. A saved `WorkerThreads` is kept. Marked `[DAI fix]` (`FrostySdk/WorkerPool.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

### General
- More Diagnostic Logging checks: ModData links (`CheckLinks`), rewritten files (`CheckRewrittenFiles`), security settings (`LogSecurity`), loaded game modules and crash details. Exit code 0x000186AA (EA app restart) counts as normal (`FrostyModSupport/ModDataDiagnostics.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Plugins built for 1.0.6.x are adapted at load. `LegacyPluginAdapter` (Mono.Cecil 0.11.5) rewrites their stale references in memory, with the old load as fallback. Marked `[SWBF2 fix]` (`FrostyPlugin/Managers/LegacyPluginAdapter.cs` (new), `FrostyPlugin/Managers/PluginManager.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostyPlugin/FrostyCore.csproj`, `FrostyModManager/FrostyModManager.csproj`, `FrostyEditor/FrostyEditor.csproj`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`)
- Diagnostic Logging times each handler type, split into game data, ebx read/write and compression (`HandlerTiming`). 'Writing manifest' now logs its time and shows as done. Marked `[SWBF2 fix]` (`FrostySdk/HandlerTiming.cs` (new), `FrostySdk/FrostySdk.csproj`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/IO/EbxReader.cs`, `FrostySdk/IO/EbxWriter.cs`, `FrostySdk/Utils.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- `docs/CHANGELOG.md` is no longer copied into the build and stays on GitHub only. `PATCH_NOTES.md` now links to it there (`FrostyModManager/FrostyModManager.csproj`, `PATCH_NOTES.md`)
- New `LoadTimings`: the log gets 'Loading the game data took' and, after a cache build, a per-step breakdown for every loader. 'Applied Mods in' shows the thread count (`FrostySdk/LoadTimings.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/Managers/Loaders/LoadPipeline.cs`, `FrostySdk/Managers/Loaders/CasAssetLoader.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- The Mod Manager always saves the Log tab's text to `Logs\Log_<date>.txt` (`DiagnosticLog.StartLogFile`). Automatic Log Cleanup also deletes `Log_*.txt`, and its defaults are now on and 14 days (`AutoLogCleanup`, `DefaultLogCleanupDays`). Marked `[DAI fix]` (`FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/FrostyLogger.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`)
- New Tools > Open Log Folder opens `Logs` with the current log selected (`openLogFolder_Click`). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)

### DAI
- Load Profile window: Dragon Age Inquisition gets the patch dropdown from Options (`DaiPatchVersion`), on its row in Detailed view and beside Remember Profile in Simple view. The list and the lowering warning are shared with Options (`DaiPatchVersion.GetChoices`, `LoweringWarning`). Marked `[DAI fix]` (`FrostyPlugin/DaiPatchVersion.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- DAI save patch question (`AskDaiSavePatchVersion`): now Yes/No/Cancel, the X and Cancel stop the launch, and a 'Don't ask again' checkbox turns off `DaiPatchVersionAsk`. `FrostyMessageBox` shows the checkbox for the `rememberAction` overload, which had no checkbox before. The Load Profile Launch asks before the plugins load. Marked `[DAI fix]` (`FrostyControls/FrostyMessageBox.cs`, `FrostyControls/Themes/Generic.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/QuickLaunch.cs`)
- In the cache build, patched (delta) bundles unpack only the entries whose sha1 isn't in the base bundle (`LegacyDeltaSbReader`) and bundles are read through `FileWindowStream` on the worker threads. Caches are byte-identical. Marked `[DAI fix]` (`FrostySdk/IO/LegacyDeltaSbReader.cs`, `FrostySdk/IO/FileWindowStream.cs`, `FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)

### Dead Space
- `IsSamePatch` reads `layout.toc` from `native_data` (`DeadSpace` added to both no-Patch lists), so ModData is no longer rebuilt every launch and a game update rebuilds it. Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- New 'Save Add-on Files to the Game Folder' option (`DeadSpaceSaveAddOnFiles`, on by default) moves add-on files from ModData there and links them back (`SaveAddOnFiles`). Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Windows/ManageModDataWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Game folder add-ons are linked into ModData (`PrepareExeInModData`). New 'Use Add-ons From the Game Folder' option (`DeadSpaceGameFolderAddOns`, new Dead Space tab, on by default). Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- No "Untested Profile" message in the Mod Manager (`SelectConfiguration`). The Editor's list is unchanged, DS editing is untested. Marked `[DS fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- The bundled `DeadSpaceSDK.dll` is replaced with one generated from the Steam copy (head 219540), so Frosty no longer asks to rebuild the SDK. EA app head not checked (`FrostySdk/Profiles/DeadSpaceSDK.dll`)
- Mods are now written into ModData via the no-Patch-folder apply path, based on HarGabt's 1.0.7 fork. New cas files follow the highest `cas_NN.cas` (`HighestCasIndex`). Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/Managers/FileSystemManager.cs`, `FrostySdk/Utils.cs`, `FrostySdk/DataVersions.cs`)
- Launches from ModData, since the game ignores `-dataPath`. `PrepareExeInModData` hard-links the exe and DLLs into the pack folder each launch. Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`)

### SWBF2
- `DifficultyWeaponTableDataPlugin` is back, restored from 1.0.6.4, added to the solution and copied into both Plugins folders. The 1.0.6.3 DLL doesn't load (`Plugins/DifficultyWeaponTableDataPlugin/*`, `FrostyEditor/FrostyEditor.sln`)
- Much faster mod apply (about 2 s instead of 50 s), same output, also for Battlefield V and Star Wars: Squadrons (`ManifestBundleAction.Run`, `WriteManifest`). Marked `[SWBF2 fix]` (`FrostyModSupport/Actions/ManifestModExecutor.cs`, `FrostySdk/Managers/FileSystemManager.cs`)
- No "Untested Profile" message in the Mod Manager (`SelectConfiguration`). The Editor's list is unchanged, editing is untested. Marked `[SWBF2 fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)

### Bug fixes
- ModData base links (`GetBaseLinks`) are checked on every build and missing ones relinked. A missing or dangling link (`LinkUsable`) before a launch now triggers a one-time rebuild (`FrostyModSupport/FrostyModExecutor.cs`)
- The toc/sb link pass after applying mods retries once and, if that fails too, deletes ModData and returns -1 like the first pass, instead of writing `mods.json` anyway (`FrostyModSupport/FrostyModExecutor.cs`)
- `FrostyModDetails.LoadImage` returns null on a decode error, so a mod with a bad icon or screenshot no longer gets dropped or crashes the install (`FrostyPlugin/Mod/FrostyModDetails.cs`)
- Load Profile Scan also reads Steam libraries (`libraryfolders.vdf`) and Epic manifests, and logs unreadable keys or folders instead of stopping. The Editor's scan is unchanged (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- `CleanPackName` also drops invalid file name characters and trailing dots, and returns `Unnamed` for a blank name. Delete Pack keeps a shared folder and reports a failed delete (`FrostyModManager/PackHelper.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- The pack dialog trims names before the duplicate check, Rename now checks too, Duplicate's `Config.Add` call is fixed and imported packs get a free name (`UniquePackName`) (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/AddProfileWindow.xaml.cs`)
- Message fixes: the 'One ore more' typo and wrong message titles. The link error mentions Alternate SymLink Method, and the Terminate Stuck Game description is shorter and correct (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/Windows/CollectionSettingsWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- ModData cleanup never deletes through links (`PathGoesThroughLink`, `DeleteWithoutFollowingLinks`), so cleaning up 1.7.6 Dead Space ModData no longer deletes the game's `Data\Win32` archives (`FrostyModSupport/FrostyModExecutor.cs`)
- A cancelled launch only deletes ModData while it is half-written (`ModDataChanging`) (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Editor and plugin handlers: `EbxWriter` (EbxVersion 2 and 4) uses the 1.0.6.3 array loop again, fixing array alignment and padding. Output matches 1.0.6.3 apart from import order (`FrostySdk/IO/EbxWriter.cs`)
- The selected `FrostyTabItem` no longer has the accent underline, only the accent outline (`FrostyControls/Themes/Generic.xaml`)
- Log and Diagnostics files are appended and closed on each write (`LogFile`, lines batched for 200 ms) instead of held open, so their size shows while Frosty runs. Marked `[DAI fix]` (`FrostySdk/DiagnosticLog.cs`)

## 1.7.6

Tag `2026.11.27.1`. No data numbers raised, so nothing is rebuilt.

### UI
- Mod Manager Options regrouped into Launch, Mods & ModData, Logging, Interface, Performance and Updates (new `IPropertyGridLayout`). 'Print Log' is now 'ModData Build Log' (Editor too), config keys unchanged (`FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Mod Manager restyle with live color themes (`FrostyThemeManager`): Dark, Light, Frosty, DarkFrosty, Original. New 'Theme' option (`Theme`, Interface, global, default Dark), Editor stays Dark. Restyle isn't marked line by line (`FrostyControls/FrostyThemeManager.cs`, `FrostyControls/Themes/Colors/*.xaml`, `FrostyControls/Themes/Generic.xaml`, `FrostyControls/FrostyControls.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml(.cs)`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/Themes/Controls/Notification.xaml`, `FrostyPlugin/Windows/*.xaml`, `FrostyPlugin/Controls/FrostyHighlightTextblock.cs`, `FrostyPlugin/Controls/Editors/FrostyReadOnlyEditor.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Controls/SplashHeader.xaml`, `FrostyModManager/Windows/*.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`)

### QoL
- A running game no longer just blocks the launch: `EndRunningGame` offers to end it, in the Editor too. New 'Terminate Stuck Game' option (`TerminateStuckGame`, Launch, on by default) (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)

### Performance
- Removed the `ApplyingThreadCount` option (General) and its key in `manager_config.json`. FIFA/Madden, SWBF2, Battlefield V and Star Wars: Squadrons now apply through `WorkerPool` too (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)

### General
- `PrintLog` (ModData Build Log) writes `Logs\ModDataBuild_<yyyy-MM-dd_HH-mm-ss>.txt` next to the exe instead of `log.txt`, and Automatic Log Cleanup deletes these too (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- New 'Automatic Log Cleanup' (`AutoLogCleanup`, off by default) and 'Delete Logs Older Than' (`LogCleanupDays`, 14/30/60/90, default 30) options under Logging. `DiagnosticLog.Start` no longer keeps only the newest 10 files (`FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`)

### DAI
- `.daimod` import refuses DAI Mod Manager's `Patch.daimod` with an import error and skips any other `patch="2"` (delta) resource with a warning. ModData is unchanged (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- `.daimod` settings scripts match DAI Mod Manager v0.59. `SetResourceEnabled(int)` takes the `<resource>` list position, and missing calls like `ChangeResourceId` and `AddColorElement` are added (`FrostyModSupport/FrostyLegacyScripting.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- `.daimod` enum dropdowns give scripts the list position again, save by name and still read old settings. Script-changed chunks get new ranges (`DaiCalcTextureRange`), only enabled entries' data is archived (`FrostyModSupport/FrostyLegacyScripting.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- `.daimod` setting labels are plain `TextBlock`s, so an underscore shows instead of becoming an access key. ModData is unchanged (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)

### Bug fixes
- The Installation Report (`InstallErrorsWindow`) wraps long messages instead of cutting them off: fixed column widths, `DockPanel` cells, rows grow with the text, no horizontal scroll bar, window 720 x 360 (`FrostyModManager/Windows/InstallErrorsWindow.xaml`)
- The Launch Platform plugin skips its launch actions when `DatapathFixEnabled` is on and the DatapathFix plugin is loaded, so the two no longer clash. Steam/Epic untested (`Plugins/LaunchPlatformPlugin/Actions/LaunchExecutionAction.cs`, `Plugins/LaunchPlatformPlugin/Options/LaunchOptions.cs`)
- The Launch Platform plugin no longer closes the launchers when an EA app bootstrap copy of the game exits (`CloseLaunchersAfterGame`). Tested with the EA app, Steam/Epic untested (`Plugins/LaunchPlatformPlugin/Actions/LaunchExecutionAction.cs`)
- DAI and MEA: `PluginManager.SkipDatapathFixQuestionForSteamCopy` turns `DatapathFixEnabled` off for Steam copies without asking, since they launch through `steam://run`. Existing answers are left alone. Steam untested (`FrostyPlugin/Managers/PluginManager.cs`)

## 1.7.5

Tag `2026.11.26.1`. Data numbers: DAI ModData raised to 4, so DAI ModData is rebuilt once. MEA and DAV unchanged.

### UI
- Detailed view for the apply window: finished steps with times, the current step and each running superbundle job, built by `ProgressDetails`. `FrostyTaskLogger` now implements `ILoadingListLogger` (`FrostyPlugin/Windows/FrostyTaskWindow.xaml(.cs)`, `FrostyPlugin/FrostyTaskLogger.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`)
- The Detailed apply window looks like the cache window: the splash banner is now a shared `SplashHeader` control, shown by new `FrostyTaskWindow.ShowWithHeader`. Simple keeps the old small window (`FrostyModManager/Controls/SplashHeader.xaml(.cs)`, `FrostyModManager/Windows/SplashWindow.xaml(.cs)`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml(.cs)`, `FrostyModManager/FrostyModManager.csproj`)
- New 'Progress View' option (Mod Manager Options, `ProgressView`, global, Detailed by default) for the cache and apply windows. Simple looks as in 1.7.4 and earlier (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`)

### General
- `README.md`, `PATCH_NOTES.md`, `QUICK_NOTES.md` and this file go into every build (Content links). `QUICK_NOTES.md` gets the missing 1.7.4 items, `README.md` drops its Discord badges and says to use Build Solution (`FrostyModManager/FrostyModManager.csproj`, `QUICK_NOTES.md`, `README.md`)
- The General Support and Veilguard Support Discord links (About window, Editor start page) are hidden until new `App.ShowDiscordLinks` is set to true. Rich presence is unchanged (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`)
- New 'Diagnostic Logging' option (Mod Manager Options, Manager, `DiagnosticLogging`, off by default). `FrostySdk.DiagnosticLog` and `Frosty.Core.DiagnosticReport` log the system, game, mods, ModData build, launch and game crashes, also to `Logs\Diagnostics_<date>.txt` (`FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostyPlugin/FrostyLogger.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Managers/PluginManager.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)

### DAI
- `.daimod` import warns about ebx and res a later patch changed (`DaiPatchCheck.FindChangedFiles`). Otherwise the mod gets the game's head as `gameVersion`, so no 'different game version' warning (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- Fixed rainbow or black noise on texture .daimods converted before 1.0.6.4-dai.1 (FBMODV3). `ReconcileTextureChunks` (next line) now removes the game's chunk they left in the bundle (`FrostyModSupport/FrostyModExecutor.cs`)
- Fixed overlapping texture mods. New `ReconcileTextureChunks` leaves each bundle only the chunk the winning DxTexture header names and drops other mods' chunks for that texture (`FrostyModSupport/FrostyModExecutor.cs`)
- Binary superbundles (DLC and multiplayer levels, `_o` overrides) now apply mod remove actions for ebx, res and chunks (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- Modified ebx and res not marked inline no longer keep the game's `idata`, so the game loads the modded data. Mostly affects converted .daimods and old-format .fbmods (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- ModData version 4, so older ModData is rebuilt once with the fixes above (`FrostySdk/DataVersions.cs`)

### Bug fixes
- The Launch Platform plugin is in `Plugins` again, back to t3m1X's v1.0.1.0 from 1.0.6.3 (Steam fix, 'Keep Platform Launched'). `RunPreLaunchActions`/`RunPostLaunchActions` log plugin launch errors instead of crashing. Steam/Epic untested (`Plugins/LaunchPlatformPlugin/`, `FrostyPlugin/Managers/PluginManager.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)

## 1.7.4

Tag `2026.11.25.1`. Data numbers: MEA ModData raised to 2, so MEA ModData is rebuilt once. DAI and DAV unchanged.

### Performance
- Old-format mods (converted .daimods, FBMODV1-3): `ReadLegacyResourceData` reads and hashes a mod's resources on `WorkerPool` first. Mod order still decides the winner (`FrostyModSupport/FrostyModExecutor.cs`)
- `Utils.GenerateSha1` uses `SHA1CryptoServiceProvider` (one per thread) instead of `SHA1Managed`, same hash, several times faster (`FrostySdk/Utils.cs`)
- DAI and MEA: untouched delta bundles in a modded superbundle are copied byte for byte from the game's sb instead of read with `DbReader` and written again with `DbWriter` (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- DAI and MEA: superbundle jobs start with the largest .sb first. Results are still collected in the original order, so the cas files are written in the same order (`FrostyModSupport/FrostyModExecutor.cs`)
- `GenerateModInfoList` and the apply mod list no longer load each mod's icon and screenshots: new `FrostyMod(path, loadImages)` overload, old constructor unchanged (`FrostyPlugin/Mod/FrostyMod.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- `ReportProgress` only updates the window when the bar moves by 0.1%, not for every modified asset in the handler step (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI and other games with binary superbundles: new `Utils.CompressFiles` compresses a modded delta bundle's changed and new assets on `WorkerPool`. Output is unchanged (`FrostySdk/Utils.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`)
- `WorkerPool.For` helpers run before queued jobs that haven't started, so a `For` inside a superbundle job no longer waits behind the queue on one thread (`FrostySdk/WorkerPool.cs`)

### General
- The log shows each apply step's time and the 3 slowest superbundles with their unpack and compression times (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`)

### DAI
- Binary superbundles (e.g. the DLC levels) match base and patch assets with lookup tables instead of `FindIndex` scans, so big level bundles no longer take quadratic time (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- Options (`DaiPatchVersion`, 0 = real patch) and launch prompt (`DaiPatchVersionAsk`) set ModData's `package.mft` patch so DAI Mod Manager saves load. New saves then need Frosty or DAI Mod Manager (`FrostyPlugin/DaiPatchVersion.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)

### MEA
- The BiowareLocalizationPlugin 1.1.1.2 write changes now apply to MEA too. `ResourceUtils.IsVeilguard` replaces `ResourceUtils.IsDai`, only DAV keeps CRLF text and its old write path (`Plugins/BiowareLocalizationPlugin/`)
- ModData version 2 for the localization change. DAI and DAV stay at 1 (`FrostySdk/DataVersions.cs`)

## 1.7.3

Tag `2026.11.24.3`. First release with per-game data numbers (MEA cache revision 1, ModData version 1 for every game), so nothing needs deleting by hand.

### Performance
- Shared SDK generator: 'Creating SDK' is much faster with dictionaries in `CreateSDK` and `ProcessClass` and a paged `MemoryReader`, same SDK source. The SDK window shows each step's time (`FrostyPlugin/Sdk/ClassesSdkCreator.cs`, `FrostyPlugin/IO/MemoryReader.cs`, `FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`)

### General
- New `DataVersions` (per-game cache revision and ModData version, `moddata_version.txt`): a mismatch rebuilds only that cache or pack. Raise a game's number when its cache or ModData output changes (`FrostySdk/DataVersions.cs`, `FrostySdk/FrostySdk.csproj`, `FrostySdk/Managers/AssetManager.cs`, `FrostyModSupport/FrostyModExecutor.cs`)

### DAI
- `InstallMods` also extracts `.daimod` entries from archives (zip, 7z, rar) and passes them to `DaiImportMod`, so an archive with only .daimods installs. No new dependency (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Compression/LZMA.cs`, `FrostyModManager/Compression/IDecompressor.cs`)
- BiowareLocalizationPlugin 1.1.1.2 (KrrKs, upstream PR #348) merged, DAV support kept, new options `PrintVerificationTexts` and `ReuseOriginalResourceTextBits` (off). Its write changes are DAI-only (`ResourceUtils.IsDai`), ModData version not raised (`Plugins/BiowareLocalizationPlugin/`)
- A `DaiImportMod` exception is logged and listed in the install errors instead of closing the Mod Manager. Other games refuse .daimods with 'Mod was not designed for this game.' (`FrostyModManager/Windows/MainWindow.xaml.cs`)

### DAV
- For the EA app head (3377309), `ProfilesLibrary.SetGameHead` picks the new `DragonAgeTheVeilguardSDK_EA`, so EA app installs no longer regenerate the SDK. Steam installs are unchanged (`FrostySdk/ProfilesLibrary.cs`, `FrostySdk/Managers/FileSystemManager.cs`, `FrostySdk/FrostySdk.csproj`, `FrostySdk/Profiles/DragonAgeTheVeilguardSDK_EA.dll`)

### MEA
- Cache revision 1 (header version 5) rebuilds pre-1.7.1 caches, DAI and DAV caches stay at 4. ModData version 1 for every game, so ModData is rebuilt once (`FrostySdk/DataVersions.cs`)

### Bug fixes
- DAI and MEA: when an old-format mod replaces an asset an earlier mod changed through a handler, `ProcessLegacyModResources` again skips only that asset, not the whole mod (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI and MEA: `LaunchGame` uses `steam://run` whenever `steam_appid.txt` is in the game folder, even with 'Use Steam protocol' off (not with DatapathFix enabled). Steam untested (`FrostyModSupport/FrostyModExecutor.cs`)
- `Config` redirects the DatapathFix plugin's `DatapathFixEnabled` and `DatapathFixFirstLaunch` keys to the loaded game's options, so each game has its own answer. Steam/Epic untested (`FrostyPlugin/Config.cs`)
- The DAVExtender check now requires DAV for both `d3d11.dll` and `DAVE.asi`, so other games with a `d3d11.dll` (ReShade) no longer get the Dex menu and tab (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- The friendly incompatible-mod message also catches the unwrapped `NullEntryException` that `WorkerPool.ForEach` rethrows, not only `AggregateException` (`FrostyModSupport/FrostyModExecutor.cs`)
- `HasDexResource` treats null like empty, so an old `.fbcollection` without a Dex field no longer counts as having one (`FrostyPlugin/Mod/FrostyModDetails.cs`)

## 1.7.2

Tag `2026.11.24.2`. DAI: delete ModData once.

### DAI
- The 8 binary DLC `chunkgroups/chunksNN` superbundles only get added chunks that replace a game chunk. Brand-new chunks only go into `win32/chunks0` (`FrostyModSupport/Actions/StandardModExecutor.cs`)

## 1.7.1

Tag `2026.11.24.1`. DAI: delete ModData once. MEA: delete the MEA cache once. MEA changes are marked `[MEA fix]`.

### DAI
- Chunks go through the 1.0.6.4 `chunks` pseudo-bundle again, keeping the mod's `chunks` actions. Fixes sparkles and pixelated textures, and new chunks landing in no toc (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`)

### MEA
- MEA counts as supported, like DAI and DAV, and no longer shows "not supported". Other games get an "untested with this version" Yes/No note instead of a refusal (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)
- Old-format (FBMODV1) texture mods are split at the header's `firstMip` like `Utils.CompressTexture`, so saves load again and area transitions no longer hang (`FrostyModSupport/FrostyModExecutor.cs`)

### Bug fixes
- MEA and other `StandardAssetLoader` games: toc chunks get their superbundle's index, so `chunks0.toc` is written again, fixing hangs on save loads and area transitions. Delete the MEA cache once (`FrostySdk/Managers/Loaders/StandardAssetLoader.cs`)

## 1.7: DAI and Veilguard in one build

One Mod Manager for DAI and DAV (the old DAI build and J-Lyt's DAV build shared `%LocalAppData%\Frosty` and failed on each other's profiles).
Base: J-Lyt's branch `DragonAge` (https://github.com/J-Lyt/FrostyToolsuite, 68f741f "v1.0.7 - 2026.08.21.0"), with the DAI fixes (v1 to v8, described below under their 1.0.6.4 file names) ported onto it. Developed on `dav/experimental`.
Shows as 1.7 - 2026.11.21.1 (FileVersion 1.7.0.0). Changes on top of J-Lyt's branch:

### Performance
- v8 cache build: parallel `LegacyAssetLoader`, prepared binary bundle data, zlib level 1 cache data, `WorkerPool` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/Utils.cs`, `FrostySdk/WorkerPool.cs`, `FrostySdk/Interfaces/ILogger.cs`, `FrostySdk/FrostySdk.csproj`)
- DAI and DAV: mod apply on the worker pool with thread-safe archive ref counts, and `.daimod` removal entries skipped (`FrostyModSupport/FrostyModExecutor.cs`)

### General
- v1-v7 Mod Manager changes, splash loading list, CPU Threads / CPU Priority options, server GC, version suffix (`FrostyModManager/Windows/MainWindow.xaml(.cs)`, `ConfigWindow.xaml.cs`, `FrostyPack.cs`, `SplashWindow.xaml(.cs)`, `App.xaml.cs`, `App.config`, `Properties/AssemblyInfo.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The solution lists four plugins (AnimationEditorPlugin, UnifyAssetsPlugin, DatapathFixPlugin, MeshVariationDbPlugin) as SDK-style, so Visual Studio 2022 loads them. DatapathFix(DEBUG) always builds `Debug - Veilguard`, so DatapathFixPlugin finds `DatapathFix(DEBUG).exe` (`FrostyEditor/FrostyEditor.sln`)
- Version 1.7 (FileVersion 1.7.0.0) everywhere, Editor title included. Credits list the fork chain (Wavebend, CosmicDreamsofCode, J-Lyt, dduttonnc) and link this fork, the original Frosty and Frosty v2 (`FrostyModManager/Properties/AssemblyInfo.cs`, `FrostyEditor/Properties/AssemblyInfo.cs`, `FrostyEditor/App.xaml.cs`, `FrostyPlugin/App.cs`, `FrostyPlugin/CreditsFMM.txt`)
- Check for Updates compares the latest `dduttonnc/FrostyToolsuite` release tag (the build date) with `App.BuildVersion`, shows newer `ChangeLog.txt` entries and Yes opens the release page. Errors are only logged (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyPlugin/Windows/UpdateCheckerWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`, `FrostyEditor/ChangeLog.txt`)

### DAI
- Can be picked again in the profile pickers (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)
- 1.0.6.4 mod-apply fixes 1.0.7 lacked: `!cas` binary superbundle test (upstream dcd9e2a), patched toc chunk and missing base toc fixes, new bundles in the toc (#249), v2/v5/v8 (`Standard.cs` became `StandardModExecutor.cs`) (`FrostyModSupport/Actions/StandardModExecutor.cs`)

### DAV
- Faster cache build, superbundles are read ahead on the worker pool (CPU Threads). The splash shows DAI's "Loading Data N/M" line and superbundle list (`dav/splash-ui`, still being tested) (`FrostySdk/Managers/Loaders/CasAssetLoader.cs`)

### Bug fixes
- All game SDKs in `FrostySdk/Profiles` are copied into the build again, as upstream 1.0.7 did, so DAI no longer asks to regenerate its SDK (which fails on 1.0.7) (`FrostySdk/FrostySdk.csproj`)
- A mod or collection that fails to load at startup is logged and skipped instead of closing the Mod Manager. No more collection message boxes from a worker thread (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- Old-format `.fbmod` files (early Frosty Editor versions) load again instead of failing J-Lyt's DAV root-level check. Load errors log the full exception (`FrostyModManager/Windows/MainWindow.xaml.cs`)

Differences from the 1.0.6.4 DAI build (all fine in game so far):

### DAI
- The cache uses 1.0.7's format (version 4), so the first launch rebuilds it. Old 1.0.6.4 caches are not reused
- 1.0.7 tracks toc chunks per superbundle. Converted `.daimod` chunks are modified in the tocs that hold them, and only new ones are added to every `chunks` superbundle

## 1.0.6.4-dai.1: DAI build

Base: branch `1.0.6.4` of https://github.com/CadeEvs/FrostyToolsuite, moved up from tag `v1.0.6.3` on 2026-11-17 (1.0.6.4 is 1.0.6.3 plus small upstream fixes #327 to #344, tested in game).
Branch: `dai-fixes` on https://github.com/dduttonnc/FrostyToolsuite (v1 to v6 in one commit, "My DAI build", later versions in their own commits).
Every change is marked in the code with a `[DAI fix]` comment.

## Build version (1.0.6.4 builds)

Shows as 1.0.6.4-dai.1 in the title bar, splash screen, About window and log: the upstream base plus a fork suffix (`-dai.1`, `-dai.2`, ... one per release).

- `AssemblyVersion` and `AssemblyFileVersion` stay 4-part (now 1.0.6.4, upstream's 1.0.6.4 branch still says 1.0.6.3) and the suffix lives only in `AssemblyInformationalVersion`. To release, bump that one string (`FrostyModManager/Properties/AssemblyInfo.cs`)
- The displayed version reads the informational version, falling back to the 4-part one, and the Developer build still adds " (Developer)" (`FrostyModManager/App.xaml.cs`)
- Mods aren't affected: the `.fbmod` format version and the game version written into converted mods are separate numbers. Exported packs record the displayed version in their manifest, which nothing reads

| Version | Change | Summary |
|---|---|---|
| v1 | Fix Dragon Age: Inquisition .daimod import | Converter and config window rewrite, bundle removal fix |
| v2 | More DAI fixes from code review | Import crash, chunk meta, thread safety |
| v3 | Fix texture streaming ranges in converted .daimod files | Black/rainbow textures at a distance |
| v4 | Load game data for .daimod bundle checks | Add vs modify decided from the real game data |
| v5 | Leave empty texture ranges out | Infinite load screen with some texture mods |
| v6 | Clearer load order labels | "List"/"Priority" renamed to "Bottom wins"/"Top wins" |
| v7 | Reconfigure converted .daimod files | Right-click > Reconfigure... changes a mod's settings in place |
| v8 | Faster cache build and mod apply | Cache build about 32 s instead of 10-15 min (`perf/` branches) |

## Pull requests to CadeEvs/FrostyToolsuite (base 1.0.6.4)

| PR | Contents |
|---|---|
| #350 | Load order labels (v6) |
| #351 | Bundle removal order and `chunkMeta` removal (v1 `Standard.cs`, v2) |
| #352 | Empty chunk range (v5) |
| #353 | Thread safety: archive ref counts (v2) |
| #354 | .daimod import: converter, config window, texture ranges, game data check (v1 to v4), depends on #351 |
| #355 | Reconfigure for converted .daimod files (v7), depends on #354 |

- All six were moved from 1.0.6.3 to 1.0.6.4 on 2026-11-17 (1.0.6.3 gets no more updates) and merge cleanly there, with #355 on top of #354
- #353 lost its `addedBundles` part, which 1.0.6.4 already has (#327)

## v1: Fix Dragon Age: Inquisition .daimod import

The `.daimod` to `.fbmod` converter lives in `InstallMods`, with new helpers `DaiXmlText`, `DaiHexToBytes`, `DaiDecompressedLength`, `DaiParseFirstMip`, `DaiReadMipValue`, `DaiBuildBundleIdMap` and `DaiResolveBundleAction` (`FrostyModManager/Windows/MainWindow.xaml.cs`).

- DAI: `.daimod` additions are no longer dropped. Add vs modify is decided per bundle from the game data, falling back to the `.daimod`'s own flag (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: archive offsets are calculated in resource-id order like the archive itself (were XML order), so they no longer point at the wrong data (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: fixed an off-by-one when registering texture/audio chunks in the `chunks` bundle, so the right resource is used and each run's last chunk is registered (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: `firstMip` is read from the chunk meta as a little-endian int (was parsed as one big-endian hex number), with a 0-15 sanity check (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: remove actions are no longer ignored. They become real remove bundle actions, with entries marked `isRemoval` that carry no data (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: size and hash are recalculated after a configuration script changes data. Script-changed texture chunks with a streaming offset keep their old size info, with a warning (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: XML comments, a missing `<bundles>` section, bad chunk ids or out-of-range resource ids give a warning instead of crashing the import (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: each import logs `[DAI] <mod>: N bundle modifications, N additions, N removals` to the Mod Manager log (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: closing the config window without Save cancels that mod's import, with a warning, instead of importing it unconfigured with every variant enabled (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: script compile errors are listed as import errors with line numbers instead of crashing the import. Scripts compile from any working directory (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: script runtime errors are reported as import errors instead of crashing the Mod Manager (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: dropdowns pass the enum value instead of the list position (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: a value still being typed when Save is pressed is committed (`CommitAll`) instead of lost (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: unknown setting names return 0 instead of crashing (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: bad resource indexes are ignored and logged (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: duplicate setting ids no longer abort the import (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: decimal settings accept both `1,5` and `1.5` (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: script `LogLn` output goes to the Mod Manager log as `[DAI script] ...` (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: removal-only entries from converted `.daimod` files carry no data, so they're skipped when mod data is loaded (`FrostyModSupport/FrostyModExecutor.cs`)
- Removing two or more entries from one bundle no longer removes the wrong ones. Entries are now removed from the end of the ebx, res and chunk lists first (`FrostyModSupport/Actions/Standard.cs`)

## v2: More DAI fixes from code review

- DAI: a res with a type id of 0x80000000 or higher no longer crashes the `.daimod` import with an overflow error (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- Removing a chunk also removes its matching `chunkMeta` entry (only when `chunks` and `chunkMeta` are the same length), so later chunks no longer get their neighbour's `firstMip`/`h32` (`FrostyModSupport/Actions/Standard.cs`)
- Archive reference counts are updated under a lock in new `AddArchiveRef`/`ReleaseArchiveRef`, fixing a race that could crash or lose an asset when applying any `.fbmod` (`FrostyModSupport/FrostyModExecutor.cs`)
- Fixed a race on added bundles: the per-superbundle `HashSet` is locked when written, ported from upstream (#327). Since the move to 1.0.6.4 it's upstream's own code (`FrostyModSupport/FrostyModExecutor.cs`)

## v3: Fix texture streaming ranges in converted .daimod files

- DAI: fixed black or rainbow textures at a distance. When a chunk's `firstMip` disagrees with its texture header, `DaiCalcTextureRange` recalculates it and the streaming range using the `Utils.CompressTexture` layout (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: single-mip textures and chunks not split into blocks at that mip keep their listed values, and the `[DAI]` log line reports how many ranges were corrected (`FrostyModManager/Windows/MainWindow.xaml.cs`)

## v4: Load game data for .daimod bundle checks

- DAI: the v1 add-vs-modify check now runs. `DaiGetAssetManager` loads the asset database from Frosty's cache during a `.daimod` import, which takes a little longer (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: when a bundle still can't be found, the log shows the missing name, the closest name Frosty has and how many bundles were loaded (`FrostyModManager/Windows/MainWindow.xaml.cs`)

## v5: Leave empty texture ranges out

- DAI: fixed an infinite load screen with some texture mods. The always-loaded range of added or modified chunks is only written when `rangeStart` and `rangeEnd` differ (`FrostyModSupport/Actions/Standard.cs`)

Compared with DAI Mod Manager: it also removes the matching `chunkMeta` entry when it removes a chunk (like the v2 fix) and doesn't change texture headers.

## v6: Clearer load order labels

- Load order labels "List" and "Priority" are now "Bottom wins" and "Top wins", in a wider box. The saved setting is still List/Priority, so existing configs keep working (`FrostyModManager/Windows/MainWindow.xaml`)

## v7: Reconfigure converted .daimod files

Upstream PR #355 (branch `pr6-daimod-reconfigure`, based on #354).

- DAI: converted mods get a right-click Reconfigure... option in both mod lists. It reopens the config window with the last settings and swaps the mod in place (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: Reconfigure... only shows on converted mods with settings: a saved settings file, or a pre-v7 description that lists chosen settings (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: importing a configurable `.daimod` keeps a copy and its `<name>.settings.json` in `<mods folder>\DAI originals\`, which mod loading ignores. Uninstalling the mod removes them (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: for mods imported before v7, the first Reconfigure asks for the original `.daimod`. Settings are pre-filled best-effort from the mod's description, so check them before Save (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: nothing changes until Save. Reconfigure converts into a temporary folder, so closing without Save, a script error or a failed conversion leaves the installed mod as it was (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: re-importing an installed `.daimod` starts from the last settings and replaces the mod in place, instead of showing it twice until a restart (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: the converter moved, mostly unchanged, from `InstallMods` into `DaiConvertMod`, shared by import (`DaiImportMod`) and Reconfigure. `AddMod` is split into `LoadMod` plus add (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: the `.daimod` is opened read-only during conversion (it used to ask for write access) (`FrostyModManager/Windows/MainWindow.xaml(.cs)`)
- DAI: the config window pre-fills every setting type from the saved settings, clamped to the script's min/max. Removed settings are ignored, new ones use the default (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: `GetSettingValues` returns the chosen settings for saving (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: the config window title names the mod (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- DAI: new `ReplaceMod` puts the re-converted mod in the old one's place in a pack, keeping its position and enabled state (`FrostyModManager/FrostyPack.cs`)

## v8: Faster cache build and mod apply

Branch `perf/cache-build-and-apply`, with `perf/parallel-load` adding multi-core loading on top. No change to what gets written, only how fast.
Cache build about 32 s instead of 10-15 min on a 16-thread CPU. Each step was checked in game.

- Writing the cache is no longer quadratic. The ebx, res and chunk loops go over the values once instead of calling `Values.ElementAt(i)` per entry, and the cache file is identical (`FrostySdk/Managers/AssetManager.cs`)
- Cache progress updates (splash screen and taskbar) are throttled to one per whole percent instead of one per entry (`FrostySdk/Managers/AssetManager.cs`)
- Superbundles are read and parsed ahead, up to one per core, and added in the original order, so the cache comes out the same. Branch `perf/parallel-load` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)
- `AssetManager.ProcessTocChunks` is split so a toc read elsewhere can be processed. Branch `perf/parallel-load` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`, `FrostySdk/Managers/AssetManager.cs`)
- Binary superbundles now load on several cores: patched bundles are unpacked about one per core at a time and added in toc order. Branch `perf/parallel-load` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)
- The forced garbage collection after each binary superbundle is gone. Branch `perf/parallel-load` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)
- Binary bundle unpacking runs across superbundle boundaries, so the next binary superbundles start while the current one is still being added. Branch `perf/binary-overlap` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)
- The splash screen shows "Loading Data N/M (up to T at once): <superbundle>" and the progress bar fills as superbundles finish. Branch `perf/splash-progress` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)
- While data loads, the Mod Manager's splash screen is taller and lists every superbundle in flight with its state. Branch `perf/splash-files` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`, `FrostyModManager/Windows/SplashWindow.xaml(.cs)`)
- The loader only sends that list to a logger that implements the new `ILoadingListLogger`, so the Editor is unchanged. Branch `perf/splash-files` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`, `FrostySdk/Interfaces/ILogger.cs`)
- Patched binary bundle entries are matched to the base game through a dictionary by Sha1 instead of comparing each with every base entry. The first match still wins. Branch `perf/parallel-load` (`FrostySdk/Managers/AssetManager.cs`)
- Matching and recompression (`PrepareBundleData`) are split from recording in the cache (`AddPreparedBundleData`), so the first runs on any thread and the second still runs in order. Branch `perf/parallel-load` (`FrostySdk/Managers/AssetManager.cs`)
- Cache recompression uses zlib level 1 instead of 9 (new `Utils.CompressFileForCache`, game files unchanged). Same data, but `_sbdata.cas` is a bit larger and not byte-identical to older caches. Branch `perf/parallel-load` (`FrostySdk/Managers/AssetManager.cs`, `FrostySdk/Utils.cs`)
- A bundle's entries are compressed for the cache in parallel. Branch `perf/parallel-load` (`FrostySdk/Managers/AssetManager.cs`)
- New 'CPU Threads' option (Options > Mod Manager Options > Performance), default logical processors minus 2, at least 1. Applied at startup and on save, like CPU Priority. Branch `perf/cpu-limit` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`)
- New 'CPU Priority' option on the same page, Low (default) to High. It only affects Frosty's own threads, so the launched game starts at normal priority. Branch `perf/cpu-limit` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- New `WorkerPool` runs the loader, cache compression and mod-apply work on its own threads, so CPU Threads and CPU Priority apply to them. Branch `perf/cpu-limit` (`FrostySdk/WorkerPool.cs`, `FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- Nothing ever waits on a job that hasn't started, so 1 thread works too, only slower. Branch `perf/cpu-limit` (`FrostySdk/WorkerPool.cs`)
- Not covered by the CPU options: garbage collection (server GC) still uses every core in short bursts, and the non-DAI apply paths (Heat, manifest) are unchanged. Branch `perf/cpu-limit`
- Server garbage collection (`gcServer`) is on, so the collector uses all cores instead of pausing every thread and working on one. Uses more memory. Branch `perf/parallel-load` (`FrostyModManager/App.config`)
- DAI: base bundles that no mod changes are no longer parsed when applying mods, since they're never written back (the toc keeps pointing at the game's copy) (`FrostyModSupport/Actions/Standard.cs`)
- Each `.sb` file is opened once per superbundle instead of once per bundle (`FrostyModSupport/Actions/Standard.cs`)
- Duplicate checks on written data use a set instead of scanning a list (`FrostyModSupport/Actions/Standard.cs`)

## Confirmed in game (17 Nov 2026)

- A `.fbmod` that adds a new audio chunk (Bi-Bachelors' Voiceovers) plays correctly, the path the v1 chunk registration and v2 chunk meta fixes touch
- Scarless Cullen - DA2 Beard 4k v2 Trespasser loads (v5), and Cullen Face Retexture - No scar FIXED v1.1 looks right at every distance (v3)
- Converted `.daimod` romance mods (Bi Cullen 2.0, CullenRomance Parts 1 and 2, MRM_Full) work once the load order is right

## Known issues / next fix

- Single-mip textures whose header claims a first mip they don't have (e.g. the normal map in Cullen Face Retexture) are left as they are, no visible problem so far
- Converted mods are stamped with game version 0, so Frosty shows a "different game version" warning on each one. Cosmetic and existing behaviour (fixed in 1.7.5 for mods that match the game)
- If an earlier `.fbmod` changed an asset through a merge handler and a later `.daimod` replaces the same asset, Frosty keeps the merged version (existing behaviour)
- Frosty's re-creation of the old DAI Mod Manager script API (`FrostyLegacy.cs`) hasn't been checked against the original (it was in 1.7.6, against DAI Mod Manager v0.59)

## Notes for users of this build

- Re-import `.daimod` files after updating. Fixes only apply at import time
- Don't keep DAI Mod Manager output (e.g. `Update\Patch_ModManager Merge`) in the game folder, since it overrides Frosty's data. If one was ever installed, delete Frosty's cache so it rebuilds

# 2. J-Lyt's Frosty

Frosty for Dragon Age: The Veilguard, built on the original Frosty's unreleased 1.0.7. Its notes are in section 2 of [PATCH_NOTES.md](../PATCH_NOTES.md), and the code is at https://github.com/J-Lyt/FrostyToolsuite (branch `DragonAge`). Frosty by dduttonnc 1.7 starts from its build "v1.0.7 - 2026.08.21.0" (commit 68f741f).

# 3. Original Frosty Toolsuite

The original Frosty Toolsuite by GalaxyMan2015 and the Frosty team. Its notes are in section 3 of [PATCH_NOTES.md](../PATCH_NOTES.md), and the code is at https://github.com/CadeEvs/FrostyToolsuite. Frosty by dduttonnc 1.0.6.4-dai.1 starts from its branch `1.0.6.4`.
