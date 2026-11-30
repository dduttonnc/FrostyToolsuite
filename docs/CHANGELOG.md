# Frosty Toolsuite: detailed changes

The detail behind [PATCH_NOTES.md](../PATCH_NOTES.md): what changed in the code and which files. Same three sections, newest first:

1. [Frosty by dduttonnc](#1-frosty-by-dduttonnc): v1.7.7.1, v1.7.6, v1.7.5, v1.7.4, v1.7.3, v1.7.2, v1.7.1, v1.7 and v1.0.6.4-dai.1
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

# 1. Frosty by dduttonnc

Code changes are marked with a `[DAI fix]` comment (`[MEA fix]`, `[DS fix]`, `[SWBF2 fix]` and `[MEC fix]` for those games' own changes).

## Not released yet

- New option 'Post Launch Behavior' (`PostLaunchBehavior`, Options > Launch, global, default Minimize). `PostLaunch.Apply` replaces the fixed minimize after Launch in the Mod Manager and on Load Profile. Shortcut launches are unchanged (`FrostyModManager/PostLaunch.cs` (new), `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)
- Terminate closes the window. With Launch Platform on, Diagnostic Logging on or Dead Space loaded it hides instead and `CloseAfterGame` (moved from `DesktopShortcut`) closes it once the game is gone (`FrostyModManager/PostLaunch.cs`, `FrostyModManager/DesktopShortcut.cs`)
- Minimize to System Tray hides the window behind a WinForms `NotifyIcon` with Restore, Launch and Exit. The icon is removed on restore, exit and crash. New `System.Windows.Forms` reference (`FrostyModManager/TrayIcon.cs` (new), `FrostyModManager/App.xaml.cs`, `FrostyModManager/FrostyModManager.csproj`)
- New `ChoiceDescriptions` attribute adds the picked choice's line to a dropdown setting's description in the property grid (`FrostyPlugin/Misc/CustomComboData.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`)

## 1.7.7.1

Tag `2026.11.30.1`. Replaces 1.7.7 (tag `2026.11.29.1`), which was taken down for the Dead Space fix below. Data numbers: Dead Space ModData 1 -> 2, DAV ModData 1 -> 2, NFS Unbound ModData 1 -> 2.

- Dead Space: new `DeadSpaceOtherFrosty` runs before the cache loads. It finds HarGabt's proxy `dpapi.dll` and `datapath` files, a `global.ini` with `OverloadFromFolder` pointing at ModData (plus that fork's `winmm.dll` when no `.asi` plugins need it) and offers to move them to `Backups\Dead Space\<date>` in Frosty's folder. It compares the game's Data with a `DSBackup` folder (RichardHafer's and undermuz's versions copy mods into Data) and, when they differ, explains how to repair. Once clean, the cache is deleted and ModData marked for rebuild. `PrepareExeInModData` no longer links those files or `DSBackup` and removes ones already in ModData. Option `DeadSpaceCheckOtherFrosty` (Options > Dead Space, per game, default on), off = old behaviour. Marked `[DS fix]` (`FrostyPlugin/DeadSpaceOtherFrosty.cs` (new), `FrostyPlugin/FrostyCore.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- Mirror's Edge Catalyst: `MirrorsEdgeOfflineFix.Install` runs on launch, copies the game's `Engine.BuildInfo_Win64_retail.dll` to `..._original.dll` and puts the fix DLL from `ThirdParty\MecOfflineFix` in its place. Option `MirrorsEdgeOfflineFix` (Options > Mirror's Edge Catalyst, per game, default on), turning it off restores the game's file. The DLL is built from xpawelsky's me-catalyst-offline-menu-fix, source unchanged (MIT, with MinHook, BSD 2-Clause), license text next to it and both credited in the About window. Marked `[MEC fix]` (`FrostyPlugin/MirrorsEdgeOfflineFix.cs` (new), `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/FrostyModSupport.csproj`, `FrostyModSupport/ThirdParty/MecOfflineFix/` (new), `FrostyPlugin/CreditsFMM.txt`, `FrostyPlugin/DiagnosticReport.cs`)
- Mirror's Edge Catalyst: `ConfirmUntested` no longer asks 'Untested Profile' for it and lists it with the tested games. The Editor still asks. Marked `[MEC fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- `GetBaseLinks` no longer adds the `Update` link when the game has no `Update` folder. The dead link failed `LinkUsable`, so ModData was rebuilt on every launch. Marked `[MEC fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- NFS Unbound: new cas files start after the highest existing index, like Dead Space. Unbound has a gap at `cas_175`, and the files after it went through ModData links into the game's `cas_176`-`cas_179`. Data number: NFS Unbound ModData 1 -> 2. Marked `[NFSU fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DataVersions.cs`)
- `GetNextCas` deletes a link sitting at the new cas path before writing, so mod data never goes into a game file (`FrostyModSupport/Actions/CasModExecutor.cs`)
- NFS Unbound: `WriteInitFs` decrypts its initfs like Heat and Dead Space. Marked `[NFSU fix]` (`FrostySdk/Managers/FileSystemManager.cs`)
- NFS Unbound: the game's `shadercache` folder is linked into ModData (other games keep `shader_cache`). Marked `[NFSU fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- NFS Unbound: `ConfirmUntested` no longer asks 'Untested Profile' for it and lists it with the tested games. The Editor still asks. Marked `[NFSU fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- NFS Unbound: the SDK generator tries the original 1.0.7 type info patterns before ours. New SDK generated with it for game version 541607. Marked `[NFSU fix]` (`FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`, `FrostySdk/Profiles/NFSUnboundSDK.dll`)
- Tools > Create Desktop Shortcut (`DesktopShortcut.Create`) saves a `.lnk` with the game's icon that runs `-shortcut "<profile>" "<pack>"`. That start skips Load Profile, uses `QuickLaunch.Launch` and exits once the game closes. `EndOtherGames` moved to `QuickLaunch` (`FrostyModManager/DesktopShortcut.cs` (new), `FrostyModManager/App.xaml.cs`, `FrostyModManager/QuickLaunch.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`)
- Toolbar button `createShortcutButton` right of Advanced runs the same. New option 'Desktop Shortcut Button' (`ShortcutButton`, Options > Interface, default on) hides it (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

Tag `2026.11.29.1`. Data numbers: Dead Space ModData 1 -> 2, DAV ModData 1 -> 2, so their ModData is rebuilt once.

- ModData base links (`GetBaseLinks`) are checked on every build and missing ones relinked. A missing or dangling link (`LinkUsable`) before a launch now triggers a one-time rebuild (`FrostyModSupport/FrostyModExecutor.cs`)
- The toc/sb link pass after applying mods retries once and, if that fails too, deletes ModData and returns -1 like the first pass, instead of writing `mods.json` anyway (`FrostyModSupport/FrostyModExecutor.cs`)
- `FrostyModDetails.LoadImage` returns null on a decode error, so a mod with a bad icon or screenshot no longer gets dropped or crashes the install (`FrostyPlugin/Mod/FrostyModDetails.cs`)
- Load Profile Scan also reads Steam libraries (`libraryfolders.vdf`) and Epic manifests, and logs unreadable keys or folders instead of stopping. The Editor's scan is unchanged (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- `CleanPackName` also drops invalid file name characters and trailing dots, and returns `Unnamed` for a blank name. Delete Pack keeps a shared folder and reports a failed delete (`FrostyModManager/PackHelper.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- The pack dialog trims names before the duplicate check, Rename now checks too, Duplicate's `Config.Add` call is fixed and imported packs get a free name (`UniquePackName`) (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/AddProfileWindow.xaml.cs`)
- Message fixes: the 'One ore more' typo and wrong message titles. The link error mentions Alternate SymLink Method, and the Terminate Stuck Game description is shorter and correct (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/Windows/CollectionSettingsWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Dead Space: `IsSamePatch` reads `layout.toc` from `native_data` (`DeadSpace` added to both no-Patch lists), so ModData is no longer rebuilt every launch and a game update rebuilds it. Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- Dead Space: new 'Save Add-on Files to the Game Folder' option (`DeadSpaceSaveAddOnFiles`, on by default) moves add-on files from ModData there and links them back (`SaveAddOnFiles`). Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Windows/ManageModDataWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Dead Space: game folder add-ons are linked into ModData (`PrepareExeInModData`). New 'Use Add-ons From the Game Folder' option (`DeadSpaceGameFolderAddOns`, new Dead Space tab, on by default). Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Dead Space: the bundled `DeadSpaceSDK.dll` is replaced with one generated from the Steam copy (head 219540), so Frosty no longer asks to rebuild the SDK. EA app head not checked (`FrostySdk/Profiles/DeadSpaceSDK.dll`)
- Dead Space: no "Untested Profile" message in the Mod Manager (`SelectConfiguration`). The Editor's list is unchanged, DS editing is untested. Marked `[DS fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Dead Space: mods are now written into ModData via the no-Patch-folder apply path, based on HarGabt's 1.0.7 fork. New cas files follow the highest `cas_NN.cas` (`HighestCasIndex`). Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/Managers/FileSystemManager.cs`, `FrostySdk/Utils.cs`, `FrostySdk/DataVersions.cs`)
- Dead Space: launches from ModData, since the game ignores `-dataPath`. `PrepareExeInModData` hard-links the exe and DLLs into the pack folder each launch. Marked `[DS fix]` (`FrostyModSupport/FrostyModExecutor.cs`)
- ModData cleanup never deletes through links (`PathGoesThroughLink`, `DeleteWithoutFollowingLinks`), so cleaning up 1.7.6 Dead Space ModData no longer deletes the game's `Data\Win32` archives (`FrostyModSupport/FrostyModExecutor.cs`)
- The Applied Mods tab shows the selected mod's description in a new resizable panel (`appliedModDescPanel`). Full Details opens the Description tab (`ShowModDescription`). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Added mod description tooltips (`ModTooltipConverter`) on the available, collection and applied mod lists. New 'Mod Description Tooltips' option (`ModTooltips`, Interface, global, on by default). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`)
- The Options window is resizable and saves its size per program (`OptionsWindowWidth`, `OptionsWindowHeight`). Its page description is resizable too (`FrostyPropertyGrid.DescriptionResizable`). Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- Discord links are back in the About window and Editor start page (`App.ShowDiscordLinks`): this version (https://discord.gg/Fwxf3sxRu5) and the original Frosty Toolsuite (https://discord.gg/sB8ZUAT). The Veilguard Support link is removed (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`, `README.md`, `QUICK_NOTES.md`)
- More Diagnostic Logging checks: ModData links (`CheckLinks`), rewritten files (`CheckRewrittenFiles`), security settings (`LogSecurity`), loaded game modules and crash details. Exit code 0x000186AA (EA app restart) counts as normal (`FrostyModSupport/ModDataDiagnostics.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- SWBF2: `DifficultyWeaponTableDataPlugin` is back, restored from 1.0.6.4, added to the solution and copied into both Plugins folders. The 1.0.6.3 DLL doesn't load (`Plugins/DifficultyWeaponTableDataPlugin/*`, `FrostyEditor/FrostyEditor.sln`)
- Plugins built for 1.0.6.x are adapted at load. `LegacyPluginAdapter` (Mono.Cecil 0.11.5) rewrites their stale references in memory, with the old load as fallback. Marked `[SWBF2 fix]` (`FrostyPlugin/Managers/LegacyPluginAdapter.cs` (new), `FrostyPlugin/Managers/PluginManager.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostyPlugin/FrostyCore.csproj`, `FrostyModManager/FrostyModManager.csproj`, `FrostyEditor/FrostyEditor.csproj`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`)
- SWBF2: much faster mod apply (about 2 s instead of 50 s), same output, also for Battlefield V and Star Wars: Squadrons (`ManifestBundleAction.Run`, `WriteManifest`). Marked `[SWBF2 fix]` (`FrostyModSupport/Actions/ManifestModExecutor.cs`, `FrostySdk/Managers/FileSystemManager.cs`)
- Diagnostic Logging times each handler type, split into game data, ebx read/write and compression (`HandlerTiming`). 'Writing manifest' now logs its time and shows as done. Marked `[SWBF2 fix]` (`FrostySdk/HandlerTiming.cs` (new), `FrostySdk/FrostySdk.csproj`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/IO/EbxReader.cs`, `FrostySdk/IO/EbxWriter.cs`, `FrostySdk/Utils.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- DAI, MEA, SWBF2 and other games using `EbxWriter`: lookups replace list searches. Same output, much faster handler step (SWBF2 about 1.4 s instead of 64 s). Marked `[SWBF2 fix]` (`FrostySdk/IO/EbxWriter.cs`, `FrostySdk/IO/EbxReader.cs`)
- SWBF2: no "Untested Profile" message in the Mod Manager (`SelectConfiguration`). The Editor's list is unchanged, editing is untested. Marked `[SWBF2 fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- New shared cache-loading pipeline (`LoadPipeline<TToc>`) and splash list (`LoadingList`), with read-ahead for SWBF2, MEA and similar games. Caches are byte-identical and DAI, DAV and Dead Space loading is unchanged (`FrostySdk/Managers/Loaders/LoadPipeline.cs` (new), `CasAssetLoader.cs`, `LegacyAssetLoader.cs`, `ManifestAssetLoader.cs`, `StandardAssetLoader.cs`, `FrostySdk/Managers/AssetManager.cs`, `FileSystemManager.cs`, `FrostySdk.csproj`)
- Editor, DAI and MEA: projects keep their edits again. `CreateProjectReader` uses `new EbxReader(inStream)` as in 1.0.6.3 (the passthru constructor skipped the header), for other EbxVersion 2 games too (`FrostySdk/IO/EbxReader.cs`)
- Editor, SWBF2: 1.0.6.3 projects open again. Project versions under 19 with type tables (`HasEmbeddedTypeDescriptors`) use `EbxReader` instead of `EbxReaderV2`, version 19 projects unchanged (`FrostySdk/IO/EbxReader.cs`)
- New Build/Rebuild ModData button. `FrostyModExecutor.Run` gets `BuildOnly` (stops before the launch steps) and `ForceRebuild`. Launch plugins are skipped. The running game check always runs for a build, but a plain build only does it once it knows ModData needs rebuilding. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- New Advanced button and Tools > Advanced: Build/Rebuild (same as the button), Delete ModData (`DeleteModData`, never follows links, reports what it couldn't delete), Open ModData Folder, Manage ModData (moved here from the Tools root), Delete Cache (`CacheTools`, only cache files). Line icons from Lucide (license in `FrostyModManager/ThirdParty/Lucide-LICENSE.txt`, credited in the README and About window) as `PathGeometry` resources in `FrostyModManager/Themes/Generic.xaml`. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/CacheTools.cs` (new), `FrostyModManager/FrostyModManager.csproj`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/CreditsFMM.txt`, `README.md`)
- After a cache delete, or a Yes when Build ModData finds the game was updated since Frosty started, the Mod Manager restarts into the same game (`-profile` argument), without touching Remember Profile Choice. New option 'Build and Advanced Buttons' (`ToolbarTools`, Interface, on by default). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- A cancelled launch only deletes ModData while it is half-written (`ModDataChanging`) (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- Editor and plugin handlers: `EbxWriter` (EbxVersion 2 and 4) uses the 1.0.6.3 array loop again, fixing array alignment and padding. Output matches 1.0.6.3 apart from import order (`FrostySdk/IO/EbxWriter.cs`)
- The Mod Manager's Load Profile window lists one game per row, sortable (`ProfileSort`) and resizable. New 'Load Profile View' option (`ProfileView`, Interface): Detailed (default) or Simple, the old grid (`FrostyModManager/Windows/PrelaunchWindow2.xaml(.cs)`, `FrostyPlugin/FrostyConfiguration.cs`, `FrostyPlugin/Config.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- `docs/CHANGELOG.md` is no longer copied into the build and stays on GitHub only. `PATCH_NOTES.md` now links to it there (`FrostyModManager/FrostyModManager.csproj`, `PATCH_NOTES.md`)
- Options window: new Apply button (`applyButton_Click`) saves without closing. `FrostyPropertyGrid.MarkSaved` makes bold mean changed since the last save, Options only. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`)
- The selected `FrostyTabItem` no longer has the accent underline, only the accent outline (`FrostyControls/Themes/Generic.xaml`)
- Load Profile window: new Quick Launch button (`QuickLaunch`). `FrostyModExecutor.Run` gets `CheckOnly` (only reports `NeedsBuild`) and `NoBuild` (launches only when ModData is ready). When a build is needed the Mod Manager loads and launches (`App.LaunchAfterLoad`). After such a launch, Load or another game restarts Frosty (`-profile "<name>" -play`). If another listed game is running, Quick Launch first offers to end it (`EndRunningGame` with a game name and `nextGame`). Marked `[DAI fix]` (`FrostyModManager/QuickLaunch.cs` (new), `FrostyModManager/FrostyModManager.csproj`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- Load Profile window: new Open Folder button, and the smallest width is now 570 so the buttons fit (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Load Profile window: Dragon Age Inquisition gets the patch dropdown from Options (`DaiPatchVersion`), on its row in Detailed view and beside Remember Profile in Simple view. The list and the lowering warning are shared with Options (`DaiPatchVersion.GetChoices`, `LoweringWarning`). Marked `[DAI fix]` (`FrostyPlugin/DaiPatchVersion.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- DAI save patch question (`AskDaiSavePatchVersion`): now Yes/No/Cancel, the X and Cancel stop the launch, and a 'Don't ask again' checkbox turns off `DaiPatchVersionAsk`. `FrostyMessageBox` shows the checkbox for the `rememberAction` overload, which had no checkbox before. The Load Profile Launch asks before the plugins load. Marked `[DAI fix]` (`FrostyControls/FrostyMessageBox.cs`, `FrostyControls/Themes/Generic.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/QuickLaunch.cs`)
- Load Profile window: View dropdown left of Sort switches Detailed and Simple without reopening the window (`ApplyView`), and saves the same `ProfileView` setting as Options. Marked `[DAI fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Load Profile window: Select is renamed Load, with a divider after Quick Launch. New CPU Threads dropdown after Sort saves `WorkerThreads` like Options. Smallest width is now 660. Marked `[DAI fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- `WorkerPool.DefaultThreads` is now `Environment.ProcessorCount` (was two fewer), also for the Editor. A saved `WorkerThreads` is kept. Marked `[DAI fix]` (`FrostySdk/WorkerPool.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The Log tab wraps long lines. New 'Wrap Log Text' option (`LogWrap`, Interface, on by default) sets the `LogTextWrapping` and `LogScrollBar` resources. Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Detailed progress view: the list keeps room for the most lines it has shown (`DetailsSizer`) and the apply list is padded to its tallest (`ProgressDetails`), so the cache and apply windows stop resizing. Marked `[DAI fix]` (`FrostyPlugin/DetailsSizer.cs`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- DAI: in the cache build, patched (delta) bundles unpack only the entries whose sha1 isn't in the base bundle (`LegacyDeltaSbReader`) and bundles are read through `FileWindowStream` on the worker threads. Caches are byte-identical. Marked `[DAI fix]` (`FrostySdk/IO/LegacyDeltaSbReader.cs`, `FrostySdk/IO/FileWindowStream.cs`, `FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`)
- New `LoadTimings`: the log gets 'Loading the game data took' and, after a cache build, a per-step breakdown for every loader. 'Applied Mods in' shows the thread count (`FrostySdk/LoadTimings.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/Managers/Loaders/LoadPipeline.cs`, `FrostySdk/Managers/Loaders/CasAssetLoader.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- The Mod Manager always saves the Log tab's text to `Logs\Log_<date>.txt` (`DiagnosticLog.StartLogFile`). Automatic Log Cleanup also deletes `Log_*.txt`, and its defaults are now on and 14 days (`AutoLogCleanup`, `DefaultLogCleanupDays`). Marked `[DAI fix]` (`FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/FrostyLogger.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`)
- Log and Diagnostics files are appended and closed on each write (`LogFile`, lines batched for 200 ms) instead of held open, so their size shows while Frosty runs. Marked `[DAI fix]` (`FrostySdk/DiagnosticLog.cs`)
- New Tools > Open Log Folder opens `Logs` with the current log selected (`openLogFolder_Click`). Marked `[DAI fix]` (`FrostyModManager/Windows/MainWindow.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`)

## 1.7.6

Tag `2026.11.27.1`. No data numbers raised, so nothing is rebuilt.

- `PrintLog` (ModData Build Log) writes `Logs\ModDataBuild_<yyyy-MM-dd_HH-mm-ss>.txt` next to the exe instead of `log.txt`, and Automatic Log Cleanup deletes these too (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Mod Manager Options regrouped into Launch, Mods & ModData, Logging, Interface, Performance and Updates (new `IPropertyGridLayout`). 'Print Log' is now 'ModData Build Log' (Editor too), config keys unchanged (`FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- New 'Automatic Log Cleanup' (`AutoLogCleanup`, off by default) and 'Delete Logs Older Than' (`LogCleanupDays`, 14/30/60/90, default 30) options under Logging. `DiagnosticLog.Start` no longer keeps only the newest 10 files (`FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`)
- The Installation Report (`InstallErrorsWindow`) wraps long messages instead of cutting them off: fixed column widths, `DockPanel` cells, rows grow with the text, no horizontal scroll bar, window 720 x 360 (`FrostyModManager/Windows/InstallErrorsWindow.xaml`)
- Removed the `ApplyingThreadCount` option (General) and its key in `manager_config.json`. FIFA/Madden, SWBF2, Battlefield V and Star Wars: Squadrons now apply through `WorkerPool` too (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- The Launch Platform plugin skips its launch actions when `DatapathFixEnabled` is on and the DatapathFix plugin is loaded, so the two no longer clash. Steam/Epic untested (`Plugins/LaunchPlatformPlugin/Actions/LaunchExecutionAction.cs`, `Plugins/LaunchPlatformPlugin/Options/LaunchOptions.cs`)
- The Launch Platform plugin no longer closes the launchers when an EA app bootstrap copy of the game exits (`CloseLaunchersAfterGame`). Tested with the EA app, Steam/Epic untested (`Plugins/LaunchPlatformPlugin/Actions/LaunchExecutionAction.cs`)
- DAI and MEA: `PluginManager.SkipDatapathFixQuestionForSteamCopy` turns `DatapathFixEnabled` off for Steam copies without asking, since they launch through `steam://run`. Existing answers are left alone. Steam untested (`FrostyPlugin/Managers/PluginManager.cs`)
- DAI: `.daimod` import refuses DAI Mod Manager's `Patch.daimod` with an import error and skips any other `patch="2"` (delta) resource with a warning. ModData is unchanged (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: `.daimod` settings scripts match DAI Mod Manager v0.59. `SetResourceEnabled(int)` takes the `<resource>` list position, and missing calls like `ChangeResourceId` and `AddColorElement` are added (`FrostyModSupport/FrostyLegacyScripting.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: `.daimod` enum dropdowns give scripts the list position again, save by name and still read old settings. Script-changed chunks get new ranges (`DaiCalcTextureRange`), only enabled entries' data is archived (`FrostyModSupport/FrostyLegacyScripting.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)
- DAI: `.daimod` setting labels are plain `TextBlock`s, so an underscore shows instead of becoming an access key. ModData is unchanged (`FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- A running game no longer just blocks the launch: `EndRunningGame` offers to end it, in the Editor too. New 'Terminate Stuck Game' option (`TerminateStuckGame`, Launch, on by default) (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Mod Manager restyle with live color themes (`FrostyThemeManager`): Dark, Light, Frosty, DarkFrosty, Original. New 'Theme' option (`Theme`, Interface, global, default Dark), Editor stays Dark. Restyle isn't marked line by line (`FrostyControls/FrostyThemeManager.cs`, `FrostyControls/Themes/Colors/*.xaml`, `FrostyControls/Themes/Generic.xaml`, `FrostyControls/FrostyControls.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml(.cs)`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/Themes/Controls/Notification.xaml`, `FrostyPlugin/Windows/*.xaml`, `FrostyPlugin/Controls/FrostyHighlightTextblock.cs`, `FrostyPlugin/Controls/Editors/FrostyReadOnlyEditor.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Controls/SplashHeader.xaml`, `FrostyModManager/Windows/*.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`)
- New option 'Use Alternate SymLink Method' (`AlternateSymlinkMethod`, Interface > Advanced). Windows 10 22H2 and later: if Steam fails to launch a game with a "missing executable" error, try turning this on. It makes Frosty use `CreateSymbolicLink` instead of `mklink`, which needs an administrator command prompt. Off = old behaviour. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Frosty ModData and the SDK are now always in the game folder, no more symbolic links to them. Game updates no longer break the links. On first run after the update, old ModData in the cache or a linked SDK gets deleted, and the ModManager offers to rebuild the SDK if needed. If the game was updated while Frosty was running, Frosty now offers to delete the old ModData and restart in the updated game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Frosty now requires .NET 6.0.13 or later. Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Diagnostic Logging now also logs the time taken by each handler and the total load time, in a `LoadTimings.txt` next to the log. Frame time logging is gone, as it didn't work for every game. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/ModDataDiagnostics.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostySdk/DiagnosticLog.cs`)
- The mod apply handler now also writes the rewrites log and total time to the Diagnostic Log. Marked `[DAI fix]` (`FrostyModSupport/FrostyModExecutor.cs`, `FrostySdk/DiagnosticLog.cs`)
- New options: `DisableLogPopup` (always off, prevents the log view from popping up when Frosty crashes) and `NoLogFlushOnExit` (on by default, prevents the last 200 ms of log writes from being held open). Marked `[DAI fix]` (`FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Zoomed in the editor resets to the saved zoom level (if any) instead of 100%. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- The editor's Asset List search box now only shows when searching. Right-click > Clear or the new Clear button remove the search term and update the list. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`)
- New option 'Show Hidden Files' in the editor's Asset List and Texture Viewer. Off = old behaviour (hides files starting with a dot, like `.DS_Store`). Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- New option 'Log Drop Frame Count' (`DropFrameCountLog`, Manager > Performance, off by default). When the game stutters, shows how many frames were dropped in the log. Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Massive performance improvement for texture streaming and DAI's area transition stutter (about 8-10 ms on a 4090). The old per-frame camera distance check is gone; `TextureAddress` now uses a cheaper check that works with streamed and loaded textures, and only for textures close enough to matter. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: camera position updates are now batched, so moving the camera fast in the editor or during play no longer overwhelms the texture streaming updates. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- DAI: `ValidateCachedAssets` adds any missing or duplicate assets to the log, and `OnBeginFrame` logs the frame time and updates the camera position for the next frame. Marked `[DAI fix]` (`FrostySdk/Managers/AssetManager.cs`)
- Editor performance and reliability fixes, especially for the Asset List and texture streaming. Marked `[DAI fix]` (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

## 1.7.5

Tag `2026.11.26.1`. Data numbers: DAI ModData raised to 4, so DAI ModData is rebuilt once. MEA and DAV unchanged.

- DAI: fixed rainbow or black noise on texture .daimods converted before 1.0.6.4-dai.1 (FBMODV3). `ReconcileTextureChunks` (next line) now removes the game's chunk they left in the bundle (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI: fixed overlapping texture mods. New `ReconcileTextureChunks` leaves each bundle only the chunk the winning DxTexture header names and drops other mods' chunks for that texture (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI: binary superbundles (DLC and multiplayer levels, `_o` overrides) now apply mod remove actions for ebx, res and chunks (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- DAI: modified ebx and res not marked inline no longer keep the game's `idata`, so the game loads the modded data. Mostly affects converted .daimods and old-format .fbmods (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- DAI: ModData version 4, so older ModData is rebuilt once with the fixes above (`FrostySdk/DataVersions.cs`)
- The Launch Platform plugin is in `Plugins` again, back to t3m1X's v1.0.1.0 from 1.0.6.3 (Steam fix, 'Keep Platform Launched'). `RunPreLaunchActions`/`RunPostLaunchActions` log plugin launch errors instead of crashing. Steam/Epic untested (`Plugins/LaunchPlatformPlugin/`, `FrostyPlugin/Managers/PluginManager.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)
- Detailed view for the apply window: finished steps with times, the current step and each running superbundle job, built by `ProgressDetails`. `FrostyTaskLogger` now implements `ILoadingListLogger` (`FrostyPlugin/Windows/FrostyTaskWindow.xaml(.cs)`, `FrostyPlugin/FrostyTaskLogger.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`)
- The Detailed apply window looks like the cache window: the splash banner is now a shared `SplashHeader` control, shown by new `FrostyTaskWindow.ShowWithHeader`. Simple keeps the old small window (`FrostyModManager/Controls/SplashHeader.xaml(.cs)`, `FrostyModManager/Windows/SplashWindow.xaml(.cs)`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyPlugin/Windows/FrostyTaskWindow.xaml(.cs)`, `FrostyModManager/FrostyModManager.csproj`)
- `README.md`, `PATCH_NOTES.md`, `QUICK_NOTES.md` and this file go into every build (Content links). `QUICK_NOTES.md` gets the missing 1.7.4 items, `README.md` drops its Discord badges and says to use Build Solution (`FrostyModManager/FrostyModManager.csproj`, `QUICK_NOTES.md`, `README.md`)
- New 'Progress View' option (Mod Manager Options, `ProgressView`, global, Detailed by default) for the cache and apply windows. Simple looks as in 1.7.4 and earlier (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`)
- The General Support and Veilguard Support Discord links (About window, Editor start page) are hidden until new `App.ShowDiscordLinks` is set to true. Rich presence is unchanged (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`)
- DAI: `.daimod` import warns about ebx and res a later patch changed (`DaiPatchCheck.FindChangedFiles`). Otherwise the mod gets the game's head as `gameVersion`, so no 'different game version' warning (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- New 'Diagnostic Logging' option (Mod Manager Options, Manager, `DiagnosticLogging`, off by default). `FrostySdk.DiagnosticLog` and `Frosty.Core.DiagnosticReport` log the system, game, mods, ModData build, launch and game crashes, also to `Logs\Diagnostics_<date>.txt` (`FrostySdk/DiagnosticLog.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostyPlugin/FrostyLogger.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Managers/PluginManager.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Windows/SplashWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`)

## 1.7.4

Tag `2026.11.25.1`. Data numbers: MEA ModData raised to 2, so MEA ModData is rebuilt once. DAI and DAV unchanged.

- Old-format mods (converted .daimods, FBMODV1-3): `ReadLegacyResourceData` reads and hashes a mod's resources on `WorkerPool` first. Mod order still decides the winner (`FrostyModSupport/FrostyModExecutor.cs`)
- `Utils.GenerateSha1` uses `SHA1CryptoServiceProvider` (one per thread) instead of `SHA1Managed`, same hash, several times faster (`FrostySdk/Utils.cs`)
- DAI and MEA: untouched delta bundles in a modded superbundle are copied byte for byte from the game's sb instead of read with `DbReader` and written again with `DbWriter` (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- DAI and MEA: superbundle jobs start with the largest .sb first. Results are still collected in the original order, so the cas files are written in the same order (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI: binary superbundles (e.g. the DLC levels) match base and patch assets with lookup tables instead of `FindIndex` scans, so big level bundles no longer take quadratic time (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- `GenerateModInfoList` and the apply mod list no longer load each mod's icon and screenshots: new `FrostyMod(path, loadImages)` overload, old constructor unchanged (`FrostyPlugin/Mod/FrostyMod.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- `ReportProgress` only updates the window when the bar moves by 0.1%, not for every modified asset in the handler step (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI and other games with binary superbundles: new `Utils.CompressFiles` compresses a modded delta bundle's changed and new assets on `WorkerPool`. Output is unchanged (`FrostySdk/Utils.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`)
- `WorkerPool.For` helpers run before queued jobs that haven't started, so a `For` inside a superbundle job no longer waits behind the queue on one thread (`FrostySdk/WorkerPool.cs`)
- The log shows each apply step's time and the 3 slowest superbundles with their unpack and compression times (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`)
- DAI: Options (`DaiPatchVersion`, 0 = real patch) and launch prompt (`DaiPatchVersionAsk`) set ModData's `package.mft` patch so DAI Mod Manager saves load. New saves then need Frosty or DAI Mod Manager (`FrostyPlugin/DaiPatchVersion.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- MEA: the BiowareLocalizationPlugin 1.1.1.2 write changes now apply to MEA too. `ResourceUtils.IsVeilguard` replaces `ResourceUtils.IsDai`, only DAV keeps CRLF text and its old write path (`Plugins/BiowareLocalizationPlugin/`)
- MEA: ModData version 2 for the localization change. DAI and DAV stay at 1 (`FrostySdk/DataVersions.cs`)

## 1.7.3

Tag `2026.11.24.3`. First release with per-game data numbers (MEA cache revision 1, ModData version 1 for every game), so nothing needs deleting by hand.

- New `DataVersions` (per-game cache revision and ModData version, `moddata_version.txt`): a mismatch rebuilds only that cache or pack. Raise a game's number when its cache or ModData output changes (`FrostySdk/DataVersions.cs`, `FrostySdk/FrostySdk.csproj`, `FrostySdk/Managers/AssetManager.cs`, `FrostyModSupport/FrostyModExecutor.cs`)
- MEA: cache revision 1 (header version 5) rebuilds pre-1.7.1 caches, DAI and DAV caches stay at 4. ModData version 1 for every game, so ModData is rebuilt once (`FrostySdk/DataVersions.cs`)
- DAI and MEA: when an old-format mod replaces an asset an earlier mod changed through a handler, `ProcessLegacyModResources` again skips only that asset, not the whole mod (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI and MEA: `LaunchGame` uses `steam://run` whenever `steam_appid.txt` is in the game folder, even with 'Use Steam protocol' off (not with DatapathFix enabled). Steam untested (`FrostyModSupport/FrostyModExecutor.cs`)
- `Config` redirects the DatapathFix plugin's `DatapathFixEnabled` and `DatapathFixFirstLaunch` keys to the loaded game's options, so each game has its own answer. Steam/Epic untested (`FrostyPlugin/Config.cs`)
- The DAVExtender check now requires DAV for both `d3d11.dll` and `DAVE.asi`, so other games with a `d3d11.dll` (ReShade) no longer get the Dex menu and tab (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- The friendly incompatible-mod message also catches the unwrapped `NullEntryException` that `WorkerPool.ForEach` rethrows, not only `AggregateException` (`FrostyModSupport/FrostyModExecutor.cs`)
- `HasDexResource` treats null like empty, so an old `.fbcollection` without a Dex field no longer counts as having one (`FrostyPlugin/Mod/FrostyModDetails.cs`)
- DAI: BiowareLocalizationPlugin 1.1.1.2 (KrrKs, upstream PR #348) merged, DAV support kept, new options `PrintVerificationTexts` and `ReuseOriginalResourceTextBits` (off). Its write changes are DAI-only (`ResourceUtils.IsDai`), ModData version not raised (`Plugins/BiowareLocalizationPlugin/`)
- DAV: for the EA app head (3377309), `ProfilesLibrary.SetGameHead` picks the new `DragonAgeTheVeilguardSDK_EA`, so EA app installs no longer regenerate the SDK. Steam installs are unchanged (`FrostySdk/ProfilesLibrary.cs`, `FrostySdk/Managers/FileSystemManager.cs`, `FrostySdk/FrostySdk.csproj`, `FrostySdk/Profiles/DragonAgeTheVeilguardSDK_EA.dll`)
- Shared SDK generator: 'Creating SDK' is much faster with dictionaries in `CreateSDK` and `ProcessClass` and a paged `MemoryReader`, same SDK source. The SDK window shows each step's time (`FrostyPlugin/Sdk/ClassesSdkCreator.cs`, `FrostyPlugin/IO/MemoryReader.cs`, `FrostyPlugin/Windows/SdkUpdateWindow.xaml.cs`)
- DAI: `InstallMods` also extracts `.daimod` entries from archives (zip, 7z, rar) and passes them to `DaiImportMod`, so an archive with only .daimods installs. No new dependency (`FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Compression/LZMA.cs`, `FrostyModManager/Compression/IDecompressor.cs`)
- DAI: a `DaiImportMod` exception is logged and listed in the install errors instead of closing the Mod Manager. Other games refuse .daimods with 'Mod was not designed for this game.' (`FrostyModManager/Windows/MainWindow.xaml.cs`)

## 1.7.2

Tag `2026.11.24.2`. DAI: delete ModData once.

- DAI: the 8 binary DLC `chunkgroups/chunksNN` superbundles only get added chunks that replace a game chunk. Brand-new chunks only go into `win32/chunks0` (`FrostyModSupport/Actions/StandardModExecutor.cs`)

## 1.7.1

Tag `2026.11.24.1`. DAI: delete ModData once. MEA: delete the MEA cache once. MEA changes are marked `[MEA fix]`.

- MEA counts as supported, like DAI and DAV, and no longer shows "not supported". Other games get an "untested with this version" Yes/No note instead of a refusal (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)
- MEA and other `StandardAssetLoader` games: toc chunks get their superbundle's index, so `chunks0.toc` is written again, fixing hangs on save loads and area transitions. Delete the MEA cache once (`FrostySdk/Managers/Loaders/StandardAssetLoader.cs`)
- MEA: old-format (FBMODV1) texture mods are split at the header's `firstMip` like `Utils.CompressTexture`, so saves load again and area transitions no longer hang (`FrostyModSupport/FrostyModExecutor.cs`)
- DAI: chunks go through the 1.0.6.4 `chunks` pseudo-bundle again, keeping the mod's `chunks` actions. Fixes sparkles and pixelated textures, and new chunks landing in no toc (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`)

## 1.7: DAI and Veilguard in one build

One Mod Manager for DAI and DAV (the old DAI build and J-Lyt's DAV build shared `%LocalAppData%\Frosty` and failed on each other's profiles).
Base: J-Lyt's branch `DragonAge` (https://github.com/J-Lyt/FrostyToolsuite, 68f741f "v1.0.7 - 2026.08.21.0"), with the DAI fixes (v1 to v8, described below under their 1.0.6.4 file names) ported onto it. Developed on `dav/experimental`.
Shows as 1.7 - 2026.11.21.1 (FileVersion 1.7.0.0). Changes on top of J-Lyt's branch:

- DAI: can be picked again in the profile pickers (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)
- DAI: 1.0.6.4 mod-apply fixes 1.0.7 lacked: `!cas` binary superbundle test (upstream dcd9e2a), patched toc chunk and missing base toc fixes, new bundles in the toc (#249), v2/v5/v8 (`Standard.cs` became `StandardModExecutor.cs`) (`FrostyModSupport/Actions/StandardModExecutor.cs`)
- v8 cache build: parallel `LegacyAssetLoader`, prepared binary bundle data, zlib level 1 cache data, `WorkerPool` (`FrostySdk/Managers/Loaders/LegacyAssetLoader.cs`, `FrostySdk/Managers/AssetManager.cs`, `FrostySdk/Utils.cs`, `FrostySdk/WorkerPool.cs`, `FrostySdk/Interfaces/ILogger.cs`, `FrostySdk/FrostySdk.csproj`)
- DAI and DAV: mod apply on the worker pool with thread-safe archive ref counts, and `.daimod` removal entries skipped (`FrostyModSupport/FrostyModExecutor.cs`)
- v1-v7 Mod Manager changes, splash loading list, CPU Threads / CPU Priority options, server GC, version suffix (`FrostyModManager/Windows/MainWindow.xaml(.cs)`, `ConfigWindow.xaml.cs`, `FrostyPack.cs`, `SplashWindow.xaml(.cs)`, `App.xaml.cs`, `App.config`, `Properties/AssemblyInfo.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- DAV: faster cache build, superbundles are read ahead on the worker pool (CPU Threads). The splash shows DAI's "Loading Data N/M" line and superbundle list (`dav/splash-ui`, still being tested) (`FrostySdk/Managers/Loaders/CasAssetLoader.cs`)
- All game SDKs in `FrostySdk/Profiles` are copied into the build again, as upstream 1.0.7 did, so DAI no longer asks to regenerate its SDK (which fails on 1.0.7) (`FrostySdk/FrostySdk.csproj`)
- A mod or collection that fails to load at startup is logged and skipped instead of closing the Mod Manager. No more collection message boxes from a worker thread (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- The solution lists four plugins (AnimationEditorPlugin, UnifyAssetsPlugin, DatapathFixPlugin, MeshVariationDbPlugin) as SDK-style, so Visual Studio 2022 loads them. DatapathFix(DEBUG) always builds `Debug - Veilguard`, so DatapathFixPlugin finds `DatapathFix(DEBUG).exe` (`FrostyEditor/FrostyEditor.sln`)
- Old-format `.fbmod` files (early Frosty Editor versions) load again instead of failing J-Lyt's DAV root-level check. Load errors log the full exception (`FrostyModManager/Windows/MainWindow.xaml.cs`)
- Version 1.7 (FileVersion 1.7.0.0) everywhere, Editor title included. Credits list the fork chain (Wavebend, CosmicDreamsofCode, J-Lyt, dduttonnc) and link this fork, the original Frosty and Frosty v2 (`FrostyModManager/Properties/AssemblyInfo.cs`, `FrostyEditor/Properties/AssemblyInfo.cs`, `FrostyEditor/App.xaml.cs`, `FrostyPlugin/App.cs`, `FrostyPlugin/CreditsFMM.txt`)
- Check for Updates compares the latest `dduttonnc/FrostyToolsuite` release tag (the build date) with `App.BuildVersion`, shows newer `ChangeLog.txt` entries and Yes opens the release page. Errors are only logged (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyPlugin/Windows/UpdateCheckerWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`, `FrostyEditor/ChangeLog.txt`)

Differences from the 1.0.6.4 DAI build (all fine in game so far):

- DAI: the cache uses 1.0.7's format (version 4), so the first launch rebuilds it. Old 1.0.6.4 caches are not reused
- DAI: 1.0.7 tracks toc chunks per superbundle. Converted `.daimod` chunks are modified in the tocs that hold them, and only new ones are added to every `chunks` superbundle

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
