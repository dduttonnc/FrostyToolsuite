# Frosty Editor: detailed changes

The detail behind [EDITOR_PATCH_NOTES.md](../EDITOR_PATCH_NOTES.md): what changed in the code and which files. Same three sections, newest first:

1. [Frosty by dduttonnc](#1-frosty-by-dduttonnc): v1.7.8, v1.7.7.1, v1.7.6, v1.7.5, v1.7.1 and v1.7
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

Mod Manager changes, and changes the two programs share, are in [CHANGELOG.md](CHANGELOG.md).

# 1. Frosty by dduttonnc

Code changes are marked with a `[DAI fix]` comment (`[MEA fix]`, `[DS fix]`, `[SWBF2 fix]` and `[MEC fix]` for those games' own changes).

## Not released yet

- DAI mesh import: after the sections are built, `SplitDaiSectionsByBones` moves the triangles that touch the bones over 63 into the lod's empty section with the same name, material, vertex layout and categories. Vertices both parts use are copied, each part gets its own bone list. Visible sections unless 'Keep Sections Whole' (`KeepSectionsWhole`, config `MeshSetImportKeepSectionsWhole`) is ticked, depth sections unless 'Single Depth Section' is. The 63-bone warning moved there and only shows for a section still over (`Plugins/MeshSetPlugin/Fbx/FBXImporter.cs`, `Plugins/MeshSetPlugin/FrostyMeshSetEditor.cs`)
- Mesh import window: other games get `FrostyMeshImportSettingsOtherGames` (Skeleton, Single Depth Section, Kill Depth Sections, general wording). `FrostyMeshImportSettings` with Keep Sections Whole and the 63-bone wording is shown for DAI only. The importer still reads one settings object.
- DAI import window labels: SingleDepthSection shows as 'Don't Fix Stretched Shadows', KeepSectionsWhole as 'Don't Fix Exploding Outfits'. Property names and config keys are unchanged. With either ticked, a Yes/No question explains the risk; 'Don't ask again' is stored per game as a bit mask in `MeshSetImportFixesOffAccepted` and asks again when a box is ticked that wasn't ticked then. Veilguard gets `FrostyMeshImportSettingsVeilguard` with the same label for SingleDepthSection and the same question; its import code is unchanged.
- `FBXImporter.FoldSectionBones`: with no spare section (or a failed split) the section keeps its 63 most used bones. Each dropped bone's weight goes to the heaviest kept bone of the same vertex, else to the kept bone it is most often paired with. Same result byte for byte as the Mod Manager's `DaiShadowRepair.Fold` on the test mod. `DaiFolded` feeds the box that names the moved bones. The mesh editor then asks Yes/No; No runs the import again with `DaiKeepBoneWeights` set, which skips the fold.
- `FBXImporter.DaiUnfixed` collects the sections the import tried to split and couldn't. The mesh editor shows them in a box after the import with what to change in Blender. `LeastUsedBones` sums the weights per bone slot in the section's vertex buffer and names the lowest ones, as many as the section is over 63 (10 at most), in the box and in the log warning.
- Project load: new `ProjectFile` reads the whole .fbproject into an index (every field, asset data left in the file) before the Editor changes anything. `ProjectFormat` is the table of layouts: 9 to 13, 14 as 1.0.6.x or 1.0.7 wrote it, 15, 16, 17 with or without the mod page link, 18, 19. Layouts that share a version are tried in turn with value checks (flags, mip range, ebx magic, custom action list) and the first that fits the whole file wins. `IsOldChunkLayout` is gone. `FrostyProject.InternalLoad` applies the index. No real sample yet for 17 without the link, 14 as 1.0.7 wrote it, or 9 to 11 (`FrostyPlugin/IO/ProjectFile.cs` (new), `FrostyPlugin/IO/ProjectFormat.cs` (new), `FrostyPlugin/FrostyProject.cs`, `FrostyPlugin/FrostyCore.csproj`)
- `EbxReader.CreateProjectReader` picks the reader from the stored data (RIFF, shared type descriptors, embedded type tables) for every game above ebx version 2, whatever the project version (`FrostySdk/IO/EbxReader.cs`)
- Project load errors: a file that can't be read, a newer format or another game's project sets `LoadError` before the asset manager is reset (`FrostyProject.EditsReverted` says which). The Editor shows the reason in a box. A custom action type no handler reads stops the custom action list with a log warning. Edited ebx and res the game has no entry for are named in one log warning (`FrostyPlugin/FrostyProject.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)

## 1.7.8

Tag `2026.12.02.1`. The Editor was not released in this version.

- Options: `FrostyPropertyGrid.FoldButtons` shows Expand All and Collapse All buttons beside the filter (`PART_ExpandAllButton`, `PART_CollapseAllButton`, `SetAllCategoriesExpanded`). Only the Options window sets it, other property grids are unchanged.
- New `SharedConfig`: the settings both programs use are read and written through `shared_config.json` in `%LocalAppData%\Frosty`. The first run starts it from `manager_config.json`, each program keeps a copy in its own file, and a file watcher picks up the other program's saves while running (`FrostyPlugin/SharedConfig.cs` (new), `FrostyPlugin/Config.cs`, `FrostyPlugin/FrostyCore.csproj`)
- The shared options moved from `ModManagerOptionsData` to `BaseOptionsData`. `EditorOptionsData` has a `categoryLayout` and the new 'Share Settings With Mod Manager' (`ShareSettings`, Editor only, default on). The Options window shows the game pages in the Editor and reloads when the other program saves (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Editor startup applies CPU Threads, CPU Priority, log cleanup, Diagnostic Logging and the theme. Its launch passes `CommandLineArgs` and starts the diagnostics game watcher (`FrostyEditor/App.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/SplashWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Editor and plugin XAML use `DynamicResource` for the theme colors, and the old fixed greys use theme keys, so a theme switch shows at once (`FrostyEditor/Windows/*.xaml`, `Plugins/*/Themes/Generic.xaml`, `Plugins/*/Windows/*.xaml`)
- New `FrostyIconTint`: on themes with a dark `IconBrush`, small white icons in `Image` elements are redrawn in that color (`FrostyControls/FrostyIconTint.cs` (new), `FrostyControls/FrostyThemeManager.cs`, `FrostyControls/FrostyControls.csproj`)
- Plain text in the Lua editor and Type Explorer uses `FontColor` (`Plugins/LuaPlugin/CodeEditor/LuaFormatter.cs`, `Plugins/LuaPlugin/CodeEditor/CodeEditor.cs`, `Plugins/TypeExplorerPlugin/FrostyTypeExplorer.cs`)
- DAI mesh import: the depth sections are built from the section nodes themselves as in 1.0.6.x (no `MergeMeshes`, which lost the UVs of an FBX the Editor exported and stopped the import), and are split over the lod's unnamed depth sections when they have more than 63 bones (`SplitDepthGroupsByBones`), and `ProcessSection` logs a warning for a section over 63 bones (`Plugins/MeshSetPlugin/Fbx/FBXImporter.cs`)
- Mesh import window: `FrostyImportExportBox.ShowDescriptions` shows the property grid's description area when a setting has a `Description`; `FrostyMeshImportSettings` has them (`FrostyPlugin/Controls/FrostyImportExportBox.cs`, `Plugins/MeshSetPlugin/FrostyMeshSetEditor.cs`)
- Project load: 1.0.6.x and the 1.0.7 line both wrote format 14 with different chunk records (1.0.6.x: firstMip and h32 before the modified flag, no superbundle list). `IsOldChunkLayout` test-reads the chunk list of a format 14 file and the loader follows the layout that fits (`FrostyPlugin/FrostyProject.cs`). Other format versions are read as before
- Project load: `FrostyProject.ProjectReader` throws at the end of the file (`NativeReader` returns stale bytes there, so a bad string never ended). A failed read sets `FrostyProject.LoadError`, resets the asset manager and the Editor continues with a blank project (`FrostyEditor/Windows/MainWindow.xaml.cs`). A custom action list that ends early still keeps the assets
- Mod export, DAI only: `FrostyModWriter.ChunkResource` adds a changed chunk to the "chunks" bundle again (flag 0x02 and the bundle hash, as 1.0.6.x wrote it) when `AddToChunkBundle` is set. The 1.0.7 writer dropped it, so the Mod Manager only modified the chunk in place and replaced textures were black in game (`FrostyPlugin/IO/FrostyModWriter.cs`)
- The start page and the update window show `EditorChangeLog.txt` (`UpdateCheckerUtils.EditorChangeLogUrl`). `ChangeLog.txt` is the Mod Manager's now. The build copies `EDITOR_PATCH_NOTES.md` and `EDITOR_QUICK_NOTES.md` next to the exe (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyPlugin/Windows/UpdateCheckerWindow.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml`, `FrostyEditor/FrostyEditor.csproj`)
- List column headers: the resize grip is 9 px wide across the column edge (was 4 px inside it) and draws a `SecondaryFontBrush` line that brightens on hover. New shared option `ColumnDividers` (Options > Interface, default on) sets `ColumnDividerOpacity` (`FrostyControls/Themes/Generic.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/SharedConfig.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml`, `FrostyEditor/App.xaml.cs`)
- New themes `DragonAge1` to `DragonAge4` (FrostyControls/Themes/Colors). Every theme file has new keys for the art, empty in the other themes: `EventDecoGeometry` to `EventDeco5Geometry` with a brush each and `EventDecoOpacity` (five spots in the title bar, FrostyWindow template), `PaneDecoLeftGeometry` and `PaneDecoRightGeometry` with a brush each, `PaneDecoOpacity`, `PaneTintLeftBrush` and `PaneTintRightBrush` (art and a tint in the Mod Manager's two panes). New shared option `DragonAgeDayTheme` (default `DragonAge4`, or Off): from December 1 to 4 (`FrostyThemeManager.IsDragonAgeDayEvent`) `BaseOptionsData.ApplyTheme` applies it without changing the saved `Theme`. For testing, the launch argument `-dragonageday` acts as December 4 and `-dragonageday1` to `-dragonageday3` as those days.
- Options window: folded groups are remembered in `OptionsFoldedGroups` as "page/group" entries (`FrostyPropertyGrid.GetCollapsedCategories` and `SetCollapsedCategories`, `OptionsWindow`). The grid's filter only matched the property name (`WorkerThreads`), never the display name ('CPU Threads'). With the new `FrostyPropertyGrid.FilterDisplayText`, set by the Options window, it also matches display names, descriptions and group names. Other property grids filter as before.
- `FrostyWindow` hooks its own window messages (`ResizeWndProc`). While the left or top edge is dragged it answers `WM_NCCALCSIZE` after a `DwmFlush` with a client area one pixel taller than the window, which stops the old frame from being shown at the new position. Shared option `SmoothResize` ('Smooth Window Resize', Options > Interface, default on) turns that off. `WM_NCHITTEST` returns the top edge and top right corner over the caption buttons while the window is not maximized.
- `SharedConfig.StampOwn` saves a short hash of each shared value in the program's own config (`SharedSettingsCheck`). At startup a value that no longer matches was changed by an older Frosty, so it goes into `shared_config.json` instead of being put back (`FrostyPlugin/SharedConfig.cs`, `FrostyPlugin/Config.cs`)

## 1.7.7.1

Tag `2026.11.30.1`. The Editor was not released in this version.

- The Options window is resizable and saves its size per program (`OptionsWindowWidth`, `OptionsWindowHeight`). Its page description is resizable too (`FrostyPropertyGrid.DescriptionResizable`). Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- Discord links are back in the About window and Editor start page (`App.ShowDiscordLinks`): this version (https://discord.gg/Fwxf3sxRu5) and the original Frosty Toolsuite (https://discord.gg/sB8ZUAT). The Veilguard Support link is removed (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`, `README.md`, `QUICK_NOTES.md`)
- SWBF2: `DifficultyWeaponTableDataPlugin` is back, restored from 1.0.6.4, added to the solution and copied into both Plugins folders. The 1.0.6.3 DLL doesn't load (`Plugins/DifficultyWeaponTableDataPlugin/*`, `FrostyEditor/FrostyEditor.sln`)
- Plugins built for 1.0.6.x are adapted at load. `LegacyPluginAdapter` (Mono.Cecil 0.11.5) rewrites their stale references in memory, with the old load as fallback. Marked `[SWBF2 fix]` (`FrostyPlugin/Managers/LegacyPluginAdapter.cs` (new), `FrostyPlugin/Managers/PluginManager.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostyPlugin/FrostyCore.csproj`, `FrostyModManager/FrostyModManager.csproj`, `FrostyEditor/FrostyEditor.csproj`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`)
- DAI, MEA, SWBF2 and other games using `EbxWriter`: lookups replace list searches. Same output, much faster handler step (SWBF2 about 1.4 s instead of 64 s). Marked `[SWBF2 fix]` (`FrostySdk/IO/EbxWriter.cs`, `FrostySdk/IO/EbxReader.cs`)
- SWBF2: no "Untested Profile" message in the Mod Manager (`SelectConfiguration`). The Editor's list is unchanged, editing is untested. Marked `[SWBF2 fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Editor, DAI and MEA: projects keep their edits again. `CreateProjectReader` uses `new EbxReader(inStream)` as in 1.0.6.3 (the passthru constructor skipped the header), for other EbxVersion 2 games too (`FrostySdk/IO/EbxReader.cs`)
- Editor, SWBF2: 1.0.6.3 projects open again. Project versions under 19 with type tables (`HasEmbeddedTypeDescriptors`) use `EbxReader` instead of `EbxReaderV2`, version 19 projects unchanged (`FrostySdk/IO/EbxReader.cs`)
- Editor and plugin handlers: `EbxWriter` (EbxVersion 2 and 4) uses the 1.0.6.3 array loop again, fixing array alignment and padding. Output matches 1.0.6.3 apart from import order (`FrostySdk/IO/EbxWriter.cs`)
- `WorkerPool.DefaultThreads` is now `Environment.ProcessorCount` (was two fewer), also for the Editor. A saved `WorkerThreads` is kept. Marked `[DAI fix]` (`FrostySdk/WorkerPool.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

## 1.7.6

Tag `2026.11.27.1`. The Editor was not released in this version.

- Mod Manager Options regrouped into Launch, Mods & ModData, Logging, Interface, Performance and Updates (new `IPropertyGridLayout`). 'Print Log' is now 'ModData Build Log' (Editor too), config keys unchanged (`FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- A running game no longer just blocks the launch: `EndRunningGame` offers to end it, in the Editor too. New 'Terminate Stuck Game' option (`TerminateStuckGame`, Launch, on by default) (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- Mod Manager restyle with live color themes (`FrostyThemeManager`): Dark, Light, Frosty, DarkFrosty, Original. New 'Theme' option (`Theme`, Interface, global, default Dark), Editor stays Dark. Restyle isn't marked line by line (`FrostyControls/FrostyThemeManager.cs`, `FrostyControls/Themes/Colors/*.xaml`, `FrostyControls/Themes/Generic.xaml`, `FrostyControls/FrostyControls.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml(.cs)`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/Themes/Controls/Notification.xaml`, `FrostyPlugin/Windows/*.xaml`, `FrostyPlugin/Controls/FrostyHighlightTextblock.cs`, `FrostyPlugin/Controls/Editors/FrostyReadOnlyEditor.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Controls/SplashHeader.xaml`, `FrostyModManager/Windows/*.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`)

## 1.7.5

Tag `2026.11.26.1`. The Editor was not released in this version.

- The Launch Platform plugin is in `Plugins` again, back to t3m1X's v1.0.1.0 from 1.0.6.3 (Steam fix, 'Keep Platform Launched'). `RunPreLaunchActions`/`RunPostLaunchActions` log plugin launch errors instead of crashing. Steam/Epic untested (`Plugins/LaunchPlatformPlugin/`, `FrostyPlugin/Managers/PluginManager.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)
- Detailed view for the apply window: finished steps with times, the current step and each running superbundle job, built by `ProgressDetails`. `FrostyTaskLogger` now implements `ILoadingListLogger` (`FrostyPlugin/Windows/FrostyTaskWindow.xaml(.cs)`, `FrostyPlugin/FrostyTaskLogger.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`)
- The General Support and Veilguard Support Discord links (About window, Editor start page) are hidden until new `App.ShowDiscordLinks` is set to true. Rich presence is unchanged (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`)

## 1.7.1

Tag `2026.11.24.1`. The Editor was not released in this version.

- MEA counts as supported, like DAI and DAV, and no longer shows "not supported". Other games get an "untested with this version" Yes/No note instead of a refusal (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)

## 1.7

Tag `2026.11.21.1`. Base: J-Lyt's branch `DragonAge` (https://github.com/J-Lyt/FrostyToolsuite, 68f741f "v1.0.7 - 2026.08.21.0"). The Editor was not released in this version.

- DAI: can be picked again in the profile pickers (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)
- The solution lists four plugins (AnimationEditorPlugin, UnifyAssetsPlugin, DatapathFixPlugin, MeshVariationDbPlugin) as SDK-style, so Visual Studio 2022 loads them. DatapathFix(DEBUG) always builds `Debug - Veilguard`, so DatapathFixPlugin finds `DatapathFix(DEBUG).exe` (`FrostyEditor/FrostyEditor.sln`)
- Version 1.7 (FileVersion 1.7.0.0) everywhere, Editor title included. Credits list the fork chain (Wavebend, CosmicDreamsofCode, J-Lyt, dduttonnc) and link this fork, the original Frosty and Frosty v2 (`FrostyModManager/Properties/AssemblyInfo.cs`, `FrostyEditor/Properties/AssemblyInfo.cs`, `FrostyEditor/App.xaml.cs`, `FrostyPlugin/App.cs`, `FrostyPlugin/CreditsFMM.txt`)
- Check for Updates compares the latest `dduttonnc/FrostyToolsuite` release tag (the build date) with `App.BuildVersion`, shows newer `ChangeLog.txt` entries and Yes opens the release page. Errors are only logged (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyPlugin/Windows/UpdateCheckerWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`, `FrostyEditor/ChangeLog.txt`)

# 2. J-Lyt's Frosty

Frosty for Dragon Age: The Veilguard, built on the original Frosty's unreleased 1.0.7. Its notes are in section 2 of [EDITOR_PATCH_NOTES.md](../EDITOR_PATCH_NOTES.md), and the code is at https://github.com/J-Lyt/FrostyToolsuite (branch `DragonAge`). Frosty by dduttonnc 1.7 starts from its build "v1.0.7 - 2026.08.21.0" (commit 68f741f).

# 3. Original Frosty Toolsuite

The original Frosty Toolsuite by GalaxyMan2015 and the Frosty team. Its notes are in section 3 of [EDITOR_PATCH_NOTES.md](../EDITOR_PATCH_NOTES.md), and the code is at https://github.com/CadeEvs/FrostyToolsuite. Frosty by dduttonnc 1.0.6.4-dai.1 starts from its branch `1.0.6.4`.
