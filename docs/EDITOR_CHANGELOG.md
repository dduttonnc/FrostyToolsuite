# Frosty Editor: detailed changes

The detail behind [EDITOR_PATCH_NOTES.md](../EDITOR_PATCH_NOTES.md): what changed in the code and which files. Same three sections, newest first:

1. [Frosty by dduttonnc](#1-frosty-by-dduttonnc): v1.7.9, v1.7.8, v1.7.7.1, v1.7.6, v1.7.5, v1.7.1 and v1.7
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

Mod Manager changes, and changes the two programs share, are in [CHANGELOG.md](CHANGELOG.md).

# 1. Frosty by dduttonnc

Code changes are marked with a `[DAI fix]` comment (`[MEA fix]`, `[DS fix]`, `[SWBF2 fix]` and `[MEC fix]` for those games' own changes).

## Not released yet

The Editor was not released in this version.

### UI
- Editor icon: new `AppIcon.ico` with a pencil badge, used by the exe and the Editor's windows. Title bar logo: moon and flake clipped by `AppLogoClip`, plus `AppLogoBadge` and `AppLogoBadgeAccent` paths, empty in FrostyControls and filled by the Editor's Generic.xaml. Key prompt and Load Profile drop their Icon, so each program shows its own exe icon (`FrostyEditor/AppIcon.ico`, `FrostyEditor/Themes/Generic.xaml`, `FrostyControls/Themes/Generic.xaml`, `FrostyEditor/Windows/MainWindow.xaml`, `FrostyEditor/Windows/SplashWindow.xaml`, `FrostyEditor/Windows/PrelaunchWindow2.xaml`, `FrostyPlugin/Windows/KeyPromptWindow.xaml`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml`)

### QoL
- Data Explorer search: Types button + popup (`PART_TypePickerButton`, `PART_TypePickerPopup`, `PART_TypeSearchTextBox` with `KeepWatermarkOnFocus`, `PART_TypeList`, `PART_TypeClearButton`) lists the types counted in `CreateAssetPathMapping`. Ticked types sit in `m_pickedTypes`, shown as removable tags in `PART_TypeChips` (scrolls past two rows), and are applied as a type set ANDed with the filter when the popup closes or a tag is removed; they're not written into the filter text. `PART_KeywordTextBox`: every word must be in the name, ANDed with the filter. `BuildFilterData` rewritten: AND/OR/NOT and command names in any case, no connector means AND, plain words are contains terms, dangling connectors ignored, regex compiled once (a bad one matches as plain text), `id:` uses `Guid.TryParse` (a bad id used to throw). Left-to-right evaluation unchanged. The filter box wraps up to about 3 lines with a scroll bar (`FrostyWatermarkTextBox` template binds `VerticalScrollBarVisibility`, default still Hidden). `FrostyWatermarkTextBox` hides its hint whenever it has text, also text set from code. `PART_FilterHelpButton` + `PART_FilterHelpPopup` list the filter words (`FrostyControls/FrostyWatermarkTextBox.cs`, `FrostyControls/Themes/Generic.xaml`, `FrostyPlugin/Controls/FrostyDataExplorer.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- Data Explorer: `ExpandMatches` (config `DataExplorerExpandMatches`, default on, toolbar box "Open folders to matches"). When the filter, keywords or ticked types change, `UpdateMatchExpansion` closes the folders the last search opened (not the path to the selected folder) and opens the new result breadth first, never past 300 visible rows: the tree isn't virtualized, and 3000 rows froze the Editor for about 20 s. `ExpandLimitHit` shows a note when folders stayed closed. Expand all (1000 rows) and Collapse all toolbar buttons; wait cursor while a search runs (`FrostyPlugin/Controls/FrostyDataExplorer.cs`, `FrostyPlugin/Themes/Generic.xaml`)

### DAI
- .daimod import, DAI meshes: `ReuseGameMeshChunks` puts each LOD of a replaced MeshSet back on the game's chunk id (res patched at LOD offset + 88, chunk record renamed, its bundle list cut to bundles the mod adds the mesh to), only when every LOD on a new chunk can move. The mod's new chunk ids never reached the DLC bundles holding the mesh (`FrostyPlugin/ModImport.cs`)
- Import Project, DAI hair: `ModImport` finds modified MeshSet res with "hair" in the name whose mod changes LOD0 only (every other LOD still the game's), with LOD chunks the mod ships whole and no other mesh of the mod uses. Those rows get a "Show on All Mesh Quality" box (unticked by default). Ticked, `DaiHairLods.CopyLod0` gives every LOD the sections, bones and buffer sizes of LOD0 (each LOD keeps its own chunk id) and LOD0's chunk data is copied into the other LOD chunks after the merge, inside the import's rollback; a hair mesh it can't fix stays as the mod ships it with a warning. Marked experimental (`FrostySdk/DaiHairLods.cs` (new), `FrostyPlugin/ModImport.cs`, `FrostyPlugin/ProjectImport.cs`, `FrostyEditor/Windows/ImportProjectWindow.xaml`, `FrostyEditor/Windows/ImportProjectWindow.xaml.cs`)

### Bug fixes
- Update check: in the Editor, `UpdateCheckerUtils.CheckVersion` reads the release list and takes the newest release (not a prerelease) whose title contains "Editor", so Mod Manager-only releases are skipped. Yes opens that release (`UpdateUrl`, its `html_url`) instead of releases/latest. The Mod Manager check is unchanged (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyEditor/App.xaml.cs`)
- Mod export: `FrostyModWriter` only calls a custom handler's `SaveToMod` when the edit is a `ModifiedResource`. A whole ebx or res edit of a handler type (early project, imported mod) is written as a normal resource and logged, instead of the handler throwing a NullReferenceException (`FrostyPlugin/IO/FrostyModWriter.cs`)
- `.daimod` is named for DAI only: `ModImport.ReadFbmod` has a non-DAI wording for an old-format mod, and the Import Project tooltip drops the file types (`FrostyPlugin/ModImport.cs`, `FrostyEditor/Windows/MainWindow.xaml`)
- Sound import: `ImportSound` splices the new data over the variation's own byte range (its offset up to the next segment any variation of the same chunk uses) and moves only that chunk's later segments. It no longer resets the offset to 0 or counts other chunks' segments. `FrostySoundWaveEditor` ends a segment at the next used segment of the same chunk, so segments left unused by an import no longer cut the new data short. `Pcm16b`/`XAS` stop at the end of the buffer (the reader doesn't throw at the end, so a cut buffer looped until the list passed 2 GB), the PCM writer only writes whole sample frames, the 0xFFFFFF sample cap logs a warning, and an import into a track whose segments another variation also uses is refused with a log error (`Plugins/SoundEditorPlugin/FrostySoundDataEditor.cs`, `Plugins/SoundEditorPlugin/FrostySoundWaveEditor.cs`)

## 1.7.9

Tag `2026.12.10.1`. The Editor was not released in this version.

### New
- Import Project: `ProjectImport.Open` reads the chosen project with `ProjectFile` (no data yet), groups each ebx with the res, chunks and legacy files it links, and marks each group New, Edited, edited in both, or can't import (an added asset whose id another asset uses). `ImportProjectWindow` lists the groups as a folder tree (single-folder chains shown as one row) with tick boxes; a folder box ticks everything under it that matches the filter and shows a partly ticked state; edited-in-both rows start unticked. `Apply` reads and parses every chosen edit first, then merges them (data replaced, bundles and links added to), keeping a snapshot of each entry it touches so a failure puts everything back and drops the assets and bundles it added. Plugin custom actions with items are loaded last by the plugins, empty ones are skipped. Older binary projects (9 to 11) warn and leave legacy file edits out; DbObject projects are refused. Several projects (multi-select, or Import Folder: every .fbproject in a folder, subfolders too when Options > Editor > Import Folder Includes Subfolders is on (config ImportFolderSubfolders, off by default), `FrostyOpenFolderDialog`) open in one window with a top node each; projects that can't be imported are listed there with the reason. `ProjectImport.FindShared` marks rows of two imported projects that write the same ebx, res, chunk, legacy file or added id: only one of them can be ticked, the later project starts ticked (neither when your project edits it too). `ProjectImport.Apply` reads all chosen projects first and merges them in list order with one rollback for all. Projects from early Editors (DbObject, formats 2 to 8) are turned into a `ProjectFile` index by `ReadEarlyProject`, following `FrostyProject.LegacyLoad` (compressed ebx before 7, one link in 2, chunk hashes before 8); their data is read again from the file at Import, which is never written. Ones that add superbundles are still refused. Tabs of changed assets are closed first; optional backup via `Save(path, false)` or a file copy, into the Autosave folder for a project that was never saved (`FrostyPlugin/ProjectImport.cs` (new), `FrostyPlugin/Controls/FrostyFileDialogs.cs`, `FrostyEditor/Windows/ImportProjectWindow.xaml` (new), `FrostyEditor/Windows/MainWindow.xaml`, `FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyPlugin/FrostyProject.cs`)
- Mod import: `ProjectImport.Open` also reads .fbmod (new format only; DbObject mods are refused) and .daimod (DAI only) into a `ProjectFile` index (`FrostyPlugin/ModImport.cs` (new)). Fbmod bundle hashes are matched to the game's bundles and the mod's new bundles; handler res are kept if their plugin can read them, handler ebx and chunks, FsFile resources and missing bundles are listed in `LeftOut`. Daimods with code are refused; chunk removals that a texture swap makes are turned back into an edit of the game chunk, other removals and patch=2 deltas go to `LeftOut`. Res are linked to their ebx by name and chunks by h32. Data is read again from the file at Apply. Open with a mod calls `NewProject` and fills `ModSettings` from the mod (`FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/ImportProjectWindow.xaml.cs`, `FrostyPlugin/ProjectImport.cs`)
- Project save: `ProjectFileWriter` writes any layout of the `ProjectFormat` table and `FrostyProject.Save` goes through it. `SaveFormat.Current` picks project 14 as 1.0.6.x wrote it and mod version 5 for DAI and MEA, the newest for every other game or when `AlwaysSaveNewestFormat` (Options > Editor) is on. What the layout can't hold (mod page link, superbundles a chunk was added to, plugin custom actions) goes in a block after the custom actions, where other Editors stop reading. `ProjectFile.ReadExtra` reads it back (`FrostyPlugin/IO/ProjectFileWriter.cs` (new), `FrostyPlugin/IO/SaveFormat.cs` (new), `FrostyPlugin/IO/ProjectFile.cs`, `FrostyPlugin/IO/ProjectFormat.cs`, `FrostyPlugin/FrostyProject.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/FrostyCore.csproj`)
- Mod export: `FrostyModWriter` follows `SaveFormat`. Version 5 mods are written as 1.0.6.3 wrote them: no Dex name or Dex resource, no superbundle list on chunks, res and chunk flags set its way, no plugin custom assets. Save and export log the format used (`FrostyPlugin/IO/FrostyModWriter.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)

### UI
- Rename to Universal Frosty Editor: window titles, message box captions, About, crash box, log, Discord status, splash and assembly title. Exe name unchanged. New `AppIcon.ico` (`FrostyEditor/AppIcon.ico`, `FrostyPlugin/AppIcon.ico`, `FrostyEditor/Windows/SplashWindow.xaml`, `FrostyPlugin/App.cs` and the files with captions)
- Title bar logo: the theme-colored moon (`AppLogoMoon`, `AppLogoFlake`) in the `FrostyWindow` template, and `ShowAppLogo` on the Editor's Load Profile window (`FrostyControls/Themes/Generic.xaml`, `FrostyControls/FrostyDockableWindow.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml`)
- Mesh import window: other games get `FrostyMeshImportSettingsOtherGames` (Skeleton, Single Depth Section, Kill Depth Sections, general wording). `FrostyMeshImportSettings` with Keep Sections Whole and the 63-bone wording is shown for DAI only. The importer still reads one settings object.
- Options: global `OptionsFoldedOnce` folds every group except Launch on the first open (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`)

### QoL
- Number boxes: text that is not a plain number is solved with `DataTable.Compute` (`TrySolve`, `ParseNumber`). Whole number types drop the fraction. Int and uint boxes keep hex and name hashing. The numpad * key no longer reaches the tree while a box has focus (`FrostyPlugin/Controls/Editors/FrostyNumberEditor.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`)
- Rotations: new `RotationStyle`. Default reads X, Y, Z angles with `SharpDXUtils.ExtractEulerAngles` and builds the quaternion from RotX * RotY * RotZ. `RotationsAsYawPitchRoll` (Options > Editor) keeps yaw, pitch, roll labels and order. Both divide the matrix rows by the scale first and round trip; the old code read pitch and roll wrong for compound rotations, so any edit of the transform rewrote the rotation (`FrostyPlugin/Controls/Editors/FrostyLinearTransformEditor.cs`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Mod export: `FrostyModWriter.WriteProject` and `FrostyProject.WriteToMod` take a `CancellationToken` and an `editorLaunch` flag; the old signatures stay for plugins. `MainWindow.ExportMod` writes to `<name>.part` and moves it over the mod when done. The Export Mod task window has a Cancel button (`FrostyPlugin/IO/FrostyModWriter.cs`, `FrostyPlugin/FrostyProject.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyEditor/Commands/ExportModMenuItemCommand.cs`)
- Duplication plugin: `SubWorldDataExtension` and `PathfindingExtension` from 1.0.6.3. The pathfinding copy points at the new chunk; upstream wrote the old chunk id back (`Plugins/DuplicationPlugin/DuplicateContextMenuItem.cs`)
- Localized string viewer: export and usage list go through `StreamWriter` (UTF-8). The save window's second file type writes UTF-16 with no marker as before. `OpenCsv` tells the two apart by the zero bytes of the first two characters. Import skips short lines, turns doubled quotes back into one, and skips strings equal to the game's (also after the export's line break flattening), so they are not marked edited. The log counts modified, added and unchanged apart (`Plugins/LocalizedStringPlugin/FrostyLocalizedStringViewer.cs`)
- Project from the command line: `ProjectFile.PeekProfile` reads the profile name from the file head and the launch window starts that game, before the remembered profile. `CreateFileAssociation` and `CheckFileAssociation` replace the inline registry code; the icon is `Resources\Icons\fbproject.ico`, the exe icon when the file is missing (`FrostyPlugin/IO/ProjectFile.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyEditor/FrostyEditor.csproj`, `FrostyEditor/Resources/Icons/fbproject.ico` (new))
- Launch window: Shift held at start (`GetAsyncKeyState`) skips the remembered profile. `UseDefaultProfile2` is in editor_config.json, which every Frosty Editor reads and writes (`FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml`)

### Performance
- `AssetManager.Initialize`: the found list of the patch results step is a `HashSet<Guid>`. As a `List<Guid>` every ebx was looked up in it one by one, which took over 20 minutes on Veilguard (`FrostySdk/Managers/AssetManager.cs`)

### General
- Project load: new `ProjectFile` reads the whole .fbproject into an index (every field, asset data left in the file) before the Editor changes anything. `ProjectFormat` is the table of layouts: 9 to 13, 14 as 1.0.6.x or 1.0.7 wrote it, 15, 16, 17 with or without the mod page link, 18, 19. Layouts that share a version are tried in turn with value checks (flags, mip range, ebx magic, custom action list) and the first that fits the whole file wins. `IsOldChunkLayout` is gone. `FrostyProject.InternalLoad` applies the index. No real sample yet for 17 without the link, 14 as 1.0.7 wrote it, or 9 to 11 (`FrostyPlugin/IO/ProjectFile.cs` (new), `FrostyPlugin/IO/ProjectFormat.cs` (new), `FrostyPlugin/FrostyProject.cs`, `FrostyPlugin/FrostyCore.csproj`)
- `EbxReader.CreateProjectReader` picks the reader from the stored data (RIFF, shared type descriptors, embedded type tables) for every game above ebx version 2, whatever the project version (`FrostySdk/IO/EbxReader.cs`)
- Project load errors: a file that can't be read, a newer format or another game's project sets `LoadError` before the asset manager is reset (`FrostyProject.EditsReverted` says which). The Editor shows the reason in a box. A custom action type no handler reads stops the custom action list with a log warning. Edited ebx and res the game has no entry for are named in one log warning (`FrostyPlugin/FrostyProject.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)
- Frosty 1.0.6.3 Editor work the 1.0.7 line never took was put back. Already in this Editor and left alone: single LOD export, edge smoothing from normals, section:lod names, the Battlefield 1 and NFS Rivals mesh fixes, texture and sound duplication. Not taken: bundle creation for games with binary superbundles and for Battlefront II (changes how mods are built), composite mesh import (no file to test with yet)

### DAI
- DAI mesh import: after the sections are built, `SplitDaiSectionsByBones` moves the triangles that touch the bones over 63 into the lod's empty section with the same name, material, vertex layout and categories. Vertices both parts use are copied, each part gets its own bone list. Visible sections unless 'Keep Sections Whole' (`KeepSectionsWhole`, config `MeshSetImportKeepSectionsWhole`) is ticked, depth sections unless 'Single Depth Section' is. The 63-bone warning moved there and only shows for a section still over (`Plugins/MeshSetPlugin/Fbx/FBXImporter.cs`, `Plugins/MeshSetPlugin/FrostyMeshSetEditor.cs`)
- DAI import window labels: SingleDepthSection shows as 'Don't Fix Stretched Shadows', KeepSectionsWhole as 'Don't Fix Exploding Outfits'. Property names and config keys are unchanged. With either ticked, a Yes/No question explains the risk; 'Don't ask again' is stored per game as a bit mask in `MeshSetImportFixesOffAccepted` and asks again when a box is ticked that wasn't ticked then. Veilguard gets `FrostyMeshImportSettingsVeilguard` with the same label for SingleDepthSection and the same question; its import code is unchanged.
- `FBXImporter.FoldSectionBones`: with no spare section (or a failed split) the section keeps its 63 most used bones. Each dropped bone's weight goes to the heaviest kept bone of the same vertex, else to the kept bone it is most often paired with. Same result byte for byte as the Mod Manager's `DaiShadowRepair.Fold` on the test mod. `DaiFolded` feeds the box that names the moved bones. The mesh editor then asks Yes/No; No runs the import again with `DaiKeepBoneWeights` set, which skips the fold.
- `FBXImporter.DaiUnfixed` collects the sections the import tried to split and couldn't. The mesh editor shows them in a box after the import with what to change in Blender. `LeastUsedBones` sums the weights per bone slot in the section's vertex buffer and names the lowest ones, as many as the section is over 63 (10 at most), in the box and in the log warning.
- DAI textures: the texture import modifies the game chunk named in the original res header (`AssetManager.GetOriginalAsset`) instead of adding a chunk, moves an added chunk from an older Editor back to it, and stores the chunk whole (LogicalOffset 0, RangeStart 0, FirstMip 0). Mod import renames a mod's new texture chunk to the game id and patches the res header. `FrostyModWriter` writes split DAI chunks whole. `DaiTextureChunks.MoveToGameChunks` does the same for older projects after `FrostyProject.Load` and `ProjectImport.Apply`: res header patched to the game id, the added chunk's data moved onto the game chunk and stored whole, the added chunk dropped; skipped when another asset uses either chunk (`FrostyPlugin/DaiTextureChunks.cs` (new), `Plugins/TexturePlugin/FrostyTextureEditor.cs`, `FrostyPlugin/IO/FrostyModWriter.cs`, `FrostySdk/Managers/AssetManager.cs`)
- Mesh export and import: `DaiSkeletonPicker.Pick` sets the skeleton from the race code in the mesh's file name, skipping `c_` creatures. Option `PickDaiSkeleton` (config `MeshSetPickDaiSkeleton`, per game, on by default) (`Plugins/MeshSetPlugin/FrostyMeshSetEditor.cs`, `Plugins/MeshSetPlugin/MeshAssetDefinition.cs`, `Plugins/MeshSetPlugin/MeshOptions.cs`)

### DAV
- `StringsManager.LoadStringList` also reads `Resources\Strings\DragonAgeTheVeilguard.txt.gz` when Veilguard is loaded (J-Lyt's Editor `Strings.txt`, unchanged, gzipped), then `strings.txt` next to the exe on top. It only feeds the display names of hashed fields (`SourceField`, `TargetField`, event and interface names); the ids that are saved are not touched. Other games load only `strings.txt` as before (`FrostySdk/StringsManager.cs`, `FrostyEditor/FrostyEditor.csproj`, `FrostyEditor/Resources/Strings/DragonAgeTheVeilguard.txt.gz` (new))

### Star Wars Battlefront (2015)
- `UnlockDataCollectionTypeOverride.Load` (Example Plugin) stops after `UnlockGuids` when the type has no `ArcadeUnlockGuids` (SWBF 2015) (`Plugins/TestPlugin/TypeOverrides/UnlockDataCollectionTypeOverride.cs`)

### Bug fixes
- Animation plugin: `AssetBankTypeLibrary.Initialize` creates `AssetBankProfiles` before it moves a new SDK there from `AssetBankTmpProfiles`. The folder was never made, so the load after the one that wrote the SDK threw DirectoryNotFoundException (`Plugins/AnimationEditorPlugin/AssetBankTypeLibrary.cs`)
- `EbxBaseWriter.CreateProjectWriter` no longer picks `EbxWriterV2` for ebx version 4 games. They keep their type tables in each file and mods already use `EbxWriter` for them, so the shared-types writer found no class and every project save threw. Now `EbxWriterRiff` for version 6 and `EbxWriter` for the rest, as 1.0.6.3 (`FrostySdk/IO/EbxWriter.cs`)
- `FrostyCStringEditor` shows the string display again on a target update when it has no keyboard focus. `FsLocalizationStringDatabase` no longer upper cases a string ID before hashing it (`FrostyPlugin/Controls/Editors/FrostyCStringEditor.cs`, `Plugins/FsLocalizationPlugin/FsLocalizationStringDatabase.cs`)
- Bundles: `AssetManager.Reset` drops bundles with `Added` set, new `AssetManager.RevertBundle`. `App.WhitelistedBundles` is cleared on project load and new project. On an Editor launch with a whitelist, `FrostyModWriter` skips edited ebx that are in none of the listed bundles. Config `AddedBundlesFbmod` (default true) can keep added bundles out of the mod, as in 1.0.6.3 (`FrostySdk/Managers/AssetManager.cs`, `FrostyPlugin/FrostyProject.cs`, `FrostyPlugin/IO/FrostyModWriter.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)
- `FrostySoundWaveEditor` reads a segment up to the next segment's `SamplesOffset` instead of to the end of the chunk (`Plugins/SoundEditorPlugin/FrostySoundWaveEditor.cs`)
- `FrostyViewport` keeps the keys it saw go down and sends a key up for each when it loses keyboard focus. The S of Ctrl+S was let go under the save window, so the mesh camera kept S (move back) held until the tab was reopened (`FrostyPlugin/Controls/FrostyViewport.cs`)
- Bundle Editor: the ClothAsset, ClothWrappingAsset, ClothColliderSetAsset, DefaultGeometryModifier and DynamicMorphHeadData handlers get their res through `LinkedRes.Get`, which tries each field name and skips the res when the game's type has none or it isn't found. ClothAsset's res field is `HavokClothResource` in DAI, SWBF 2015, MEC, BF1, BF4, BFV, PvZ2 and NFS 2016, `ClothAssetResource` in MEA and newer games. MEA has neither res field on the other two (`Plugins/BundleEditorPlugin/BundleEditor.cs`)
- Duplicate: `ClothExtension` reads the res field by reflection, `ClothAssetResource` or `HavokClothResource`, and keeps the original res type for the Havok one. No res, no res copy (`Plugins/DuplicationPlugin/DuplicateContextMenuItem.cs`)
- Duplicate: `PathfindingExtension` copies the chunk of `Blob`, or of every entry in `Blobs` where the game has a list (DAI, MEC, BF4, BF Hardline, BF1, BFV, PvZ GW1 and GW2, NFS 2014 and 2016, FIFA 17, SWBF 2015) (`Plugins/DuplicationPlugin/DuplicateContextMenuItem.cs`)
- VersionData text export skips the `databranchid` line when the game's VersionData has no `DataBranchId` (`Plugins/VersionDataPlugin/VersionDataAssetDefinition.cs`)
- MeshVariationDb Find & Replace stops with a message in shader mode when the game's `MeshVariationDatabaseMaterial` has no `SurfaceShaderId` (DAI, MEA, MEC, SWBF 2015, BF4, BF1, BFV and other older games) (`Plugins/MeshVariationDbPlugin/FrostyMeshVariationDbEditor.cs`, submodule)
- MeshVariationDb Find & Replace picks its message wording (shaders or namehashes) from the mode up front, so a namehash search with no match no longer says shaders (`Plugins/MeshVariationDbPlugin/FrostyMeshVariationDbEditor.cs`, submodule)

## 1.7.8

Tag `2026.12.02.1`. The Editor was not released in this version.

### UI
- Editor and plugin XAML use `DynamicResource` for the theme colors, and the old fixed greys use theme keys, so a theme switch shows at once (`FrostyEditor/Windows/*.xaml`, `Plugins/*/Themes/Generic.xaml`, `Plugins/*/Windows/*.xaml`)
- New `FrostyIconTint`: on themes with a dark `IconBrush`, small white icons in `Image` elements are redrawn in that color (`FrostyControls/FrostyIconTint.cs` (new), `FrostyControls/FrostyThemeManager.cs`, `FrostyControls/FrostyControls.csproj`)
- Plain text in the Lua editor and Type Explorer uses `FontColor` (`Plugins/LuaPlugin/CodeEditor/LuaFormatter.cs`, `Plugins/LuaPlugin/CodeEditor/CodeEditor.cs`, `Plugins/TypeExplorerPlugin/FrostyTypeExplorer.cs`)
- List column headers: the resize grip is 9 px wide across the column edge (was 4 px inside it) and draws a `SecondaryFontBrush` line that brightens on hover. New shared option `ColumnDividers` (Options > Interface, default on) sets `ColumnDividerOpacity` (`FrostyControls/Themes/Generic.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/SharedConfig.cs`, `FrostyModManager/App.xaml`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml`, `FrostyEditor/App.xaml.cs`)
- New themes `DragonAge1` to `DragonAge4` (FrostyControls/Themes/Colors). Every theme file has new keys for the art, empty in the other themes: `EventDecoGeometry` to `EventDeco5Geometry` with a brush each and `EventDecoOpacity` (five spots in the title bar, FrostyWindow template), `PaneDecoLeftGeometry` and `PaneDecoRightGeometry` with a brush each, `PaneDecoOpacity`, `PaneTintLeftBrush` and `PaneTintRightBrush` (art and a tint in the Mod Manager's two panes). New shared option `DragonAgeDayTheme` (default `DragonAge4`, or Off): from December 1 to 4 (`FrostyThemeManager.IsDragonAgeDayEvent`) `BaseOptionsData.ApplyTheme` applies it without changing the saved `Theme`. For testing, the launch argument `-dragonageday` acts as December 4 and `-dragonageday1` to `-dragonageday3` as those days.
- `FrostyWindow` hooks its own window messages (`ResizeWndProc`). While the left or top edge is dragged it answers `WM_NCCALCSIZE` after a `DwmFlush` with a client area one pixel taller than the window, which stops the old frame from being shown at the new position. Shared option `SmoothResize` ('Smooth Window Resize', Options > Interface, default on) turns that off. `WM_NCHITTEST` returns the top edge and top right corner over the caption buttons while the window is not maximized.

### QoL
- Options: `FrostyPropertyGrid.FoldButtons` shows Expand All and Collapse All buttons beside the filter (`PART_ExpandAllButton`, `PART_CollapseAllButton`, `SetAllCategoriesExpanded`). Only the Options window sets it, other property grids are unchanged.
- Mesh import window: `FrostyImportExportBox.ShowDescriptions` shows the property grid's description area when a setting has a `Description`; `FrostyMeshImportSettings` has them (`FrostyPlugin/Controls/FrostyImportExportBox.cs`, `Plugins/MeshSetPlugin/FrostyMeshSetEditor.cs`)
- Options window: folded groups are remembered in `OptionsFoldedGroups` as "page/group" entries (`FrostyPropertyGrid.GetCollapsedCategories` and `SetCollapsedCategories`, `OptionsWindow`). The grid's filter only matched the property name (`WorkerThreads`), never the display name ('CPU Threads'). With the new `FrostyPropertyGrid.FilterDisplayText`, set by the Options window, it also matches display names, descriptions and group names. Other property grids filter as before.

### General
- New `SharedConfig`: the settings both programs use are read and written through `shared_config.json` in `%LocalAppData%\Frosty`. The first run starts it from `manager_config.json`, each program keeps a copy in its own file, and a file watcher picks up the other program's saves while running (`FrostyPlugin/SharedConfig.cs` (new), `FrostyPlugin/Config.cs`, `FrostyPlugin/FrostyCore.csproj`)
- The shared options moved from `ModManagerOptionsData` to `BaseOptionsData`. `EditorOptionsData` has a `categoryLayout` and the new 'Share Settings With Mod Manager' (`ShareSettings`, Editor only, default on). The Options window shows the game pages in the Editor and reloads when the other program saves (`FrostyPlugin/Windows/OptionsWindow.xaml.cs`)
- Editor startup applies CPU Threads, CPU Priority, log cleanup, Diagnostic Logging and the theme. Its launch passes `CommandLineArgs` and starts the diagnostics game watcher (`FrostyEditor/App.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/SplashWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)
- The start page and the update window show `EditorChangeLog.txt` (`UpdateCheckerUtils.EditorChangeLogUrl`). `ChangeLog.txt` is the Mod Manager's now. The build copies `EDITOR_PATCH_NOTES.md` and `EDITOR_QUICK_NOTES.md` next to the exe (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyPlugin/Windows/UpdateCheckerWindow.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml`, `FrostyEditor/FrostyEditor.csproj`)

### DAI
- DAI mesh import: the depth sections are built from the section nodes themselves as in 1.0.6.x (no `MergeMeshes`, which lost the UVs of an FBX the Editor exported and stopped the import), and are split over the lod's unnamed depth sections when they have more than 63 bones (`SplitDepthGroupsByBones`), and `ProcessSection` logs a warning for a section over 63 bones (`Plugins/MeshSetPlugin/Fbx/FBXImporter.cs`)
- Mod export, DAI only: `FrostyModWriter.ChunkResource` adds a changed chunk to the "chunks" bundle again (flag 0x02 and the bundle hash, as 1.0.6.x wrote it) when `AddToChunkBundle` is set. The 1.0.7 writer dropped it, so the Mod Manager only modified the chunk in place and replaced textures were black in game (`FrostyPlugin/IO/FrostyModWriter.cs`)

### Bug fixes
- Project load: 1.0.6.x and the 1.0.7 line both wrote format 14 with different chunk records (1.0.6.x: firstMip and h32 before the modified flag, no superbundle list). `IsOldChunkLayout` test-reads the chunk list of a format 14 file and the loader follows the layout that fits (`FrostyPlugin/FrostyProject.cs`). Other format versions are read as before
- Project load: `FrostyProject.ProjectReader` throws at the end of the file (`NativeReader` returns stale bytes there, so a bad string never ended). A failed read sets `FrostyProject.LoadError`, resets the asset manager and the Editor continues with a blank project (`FrostyEditor/Windows/MainWindow.xaml.cs`). A custom action list that ends early still keeps the assets
- `SharedConfig.StampOwn` saves a short hash of each shared value in the program's own config (`SharedSettingsCheck`). At startup a value that no longer matches was changed by an older Frosty, so it goes into `shared_config.json` instead of being put back (`FrostyPlugin/SharedConfig.cs`, `FrostyPlugin/Config.cs`)

## 1.7.7.1

Tag `2026.11.30.1`. The Editor was not released in this version.

### UI
- The Options window is resizable and saves its size per program (`OptionsWindowWidth`, `OptionsWindowHeight`). Its page description is resizable too (`FrostyPropertyGrid.DescriptionResizable`). Marked `[DAI fix]` (`FrostyPlugin/Windows/OptionsWindow.xaml`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Themes/Generic.xaml`)
- Discord links are back in the About window and Editor start page (`App.ShowDiscordLinks`): this version (https://discord.gg/Fwxf3sxRu5) and the original Frosty Toolsuite (https://discord.gg/sB8ZUAT). The Veilguard Support link is removed (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`, `README.md`, `QUICK_NOTES.md`)

### Performance
- DAI, MEA, SWBF2 and other games using `EbxWriter`: lookups replace list searches. Same output, much faster handler step (SWBF2 about 1.4 s instead of 64 s). Marked `[SWBF2 fix]` (`FrostySdk/IO/EbxWriter.cs`, `FrostySdk/IO/EbxReader.cs`)
- `WorkerPool.DefaultThreads` is now `Environment.ProcessorCount` (was two fewer), also for the Editor. A saved `WorkerThreads` is kept. Marked `[DAI fix]` (`FrostySdk/WorkerPool.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`)

### General
- Plugins built for 1.0.6.x are adapted at load. `LegacyPluginAdapter` (Mono.Cecil 0.11.5) rewrites their stale references in memory, with the old load as fallback. Marked `[SWBF2 fix]` (`FrostyPlugin/Managers/LegacyPluginAdapter.cs` (new), `FrostyPlugin/Managers/PluginManager.cs`, `FrostyPlugin/DiagnosticReport.cs`, `FrostyPlugin/FrostyCore.csproj`, `FrostyModManager/FrostyModManager.csproj`, `FrostyEditor/FrostyEditor.csproj`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`)

### SWBF2
- `DifficultyWeaponTableDataPlugin` is back, restored from 1.0.6.4, added to the solution and copied into both Plugins folders. The 1.0.6.3 DLL doesn't load (`Plugins/DifficultyWeaponTableDataPlugin/*`, `FrostyEditor/FrostyEditor.sln`)
- No "Untested Profile" message in the Mod Manager (`SelectConfiguration`). The Editor's list is unchanged, editing is untested. Marked `[SWBF2 fix]` (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`)
- Editor: 1.0.6.3 projects open again. Project versions under 19 with type tables (`HasEmbeddedTypeDescriptors`) use `EbxReader` instead of `EbxReaderV2`, version 19 projects unchanged (`FrostySdk/IO/EbxReader.cs`)

### Bug fixes
- Editor, DAI and MEA: projects keep their edits again. `CreateProjectReader` uses `new EbxReader(inStream)` as in 1.0.6.3 (the passthru constructor skipped the header), for other EbxVersion 2 games too (`FrostySdk/IO/EbxReader.cs`)
- Editor and plugin handlers: `EbxWriter` (EbxVersion 2 and 4) uses the 1.0.6.3 array loop again, fixing array alignment and padding. Output matches 1.0.6.3 apart from import order (`FrostySdk/IO/EbxWriter.cs`)

## 1.7.6

Tag `2026.11.27.1`. The Editor was not released in this version.

### UI
- Mod Manager Options regrouped into Launch, Mods & ModData, Logging, Interface, Performance and Updates (new `IPropertyGridLayout`). 'Print Log' is now 'ModData Build Log' (Editor too), config keys unchanged (`FrostyPlugin/Controls/FrostyPropertyGrid.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostySdk/DiagnosticLog.cs`)
- Mod Manager restyle with live color themes (`FrostyThemeManager`): Dark, Light, Frosty, DarkFrosty, Original. New 'Theme' option (`Theme`, Interface, global, default Dark), Editor stays Dark. Restyle isn't marked line by line (`FrostyControls/FrostyThemeManager.cs`, `FrostyControls/Themes/Colors/*.xaml`, `FrostyControls/Themes/Generic.xaml`, `FrostyControls/FrostyControls.csproj`, `FrostyPlugin/Windows/OptionsWindow.xaml(.cs)`, `FrostyPlugin/Themes/Generic.xaml`, `FrostyPlugin/Themes/Controls/Notification.xaml`, `FrostyPlugin/Windows/*.xaml`, `FrostyPlugin/Controls/FrostyHighlightTextblock.cs`, `FrostyPlugin/Controls/Editors/FrostyReadOnlyEditor.cs`, `FrostyModManager/App.xaml.cs`, `FrostyModManager/Themes/Generic.xaml`, `FrostyModManager/Controls/SplashHeader.xaml`, `FrostyModManager/Windows/*.xaml`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyModManager/Windows/ConfigWindow.xaml.cs`)

### QoL
- A running game no longer just blocks the launch: `EndRunningGame` offers to end it, in the Editor too. New 'Terminate Stuck Game' option (`TerminateStuckGame`, Launch, on by default) (`FrostyModSupport/FrostyModExecutor.cs`, `FrostyPlugin/Windows/OptionsWindow.xaml.cs`, `FrostyPlugin/DiagnosticReport.cs`)

## 1.7.5

Tag `2026.11.26.1`. The Editor was not released in this version.

### UI
- Detailed view for the apply window: finished steps with times, the current step and each running superbundle job, built by `ProgressDetails`. `FrostyTaskLogger` now implements `ILoadingListLogger` (`FrostyPlugin/Windows/FrostyTaskWindow.xaml(.cs)`, `FrostyPlugin/FrostyTaskLogger.cs`, `FrostyModSupport/FrostyModExecutor.cs`, `FrostyModSupport/Actions/StandardModExecutor.cs`, `FrostyModSupport/Actions/CasModExecutor.cs`)

### General
- The General Support and Veilguard Support Discord links (About window, Editor start page) are hidden until new `App.ShowDiscordLinks` is set to true. Rich presence is unchanged (`FrostyPlugin/App.cs`, `FrostyPlugin/Windows/AboutWindow.xaml(.cs)`, `FrostyEditor/Windows/MainWindow.xaml(.cs)`)

### Bug fixes
- The Launch Platform plugin is in `Plugins` again, back to t3m1X's v1.0.1.0 from 1.0.6.3 (Steam fix, 'Keep Platform Launched'). `RunPreLaunchActions`/`RunPostLaunchActions` log plugin launch errors instead of crashing. Steam/Epic untested (`Plugins/LaunchPlatformPlugin/`, `FrostyPlugin/Managers/PluginManager.cs`, `FrostyModManager/Windows/MainWindow.xaml.cs`, `FrostyEditor/Windows/MainWindow.xaml.cs`)

## 1.7.1

Tag `2026.11.24.1`. The Editor was not released in this version.

### MEA
- MEA counts as supported, like DAI and DAV, and no longer shows "not supported". Other games get an "untested with this version" Yes/No note instead of a refusal (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)

## 1.7

Tag `2026.11.21.1`. Base: J-Lyt's branch `DragonAge` (https://github.com/J-Lyt/FrostyToolsuite, 68f741f "v1.0.7 - 2026.08.21.0"). The Editor was not released in this version.

### General
- The solution lists four plugins (AnimationEditorPlugin, UnifyAssetsPlugin, DatapathFixPlugin, MeshVariationDbPlugin) as SDK-style, so Visual Studio 2022 loads them. DatapathFix(DEBUG) always builds `Debug - Veilguard`, so DatapathFixPlugin finds `DatapathFix(DEBUG).exe` (`FrostyEditor/FrostyEditor.sln`)
- Version 1.7 (FileVersion 1.7.0.0) everywhere, Editor title included. Credits list the fork chain (Wavebend, CosmicDreamsofCode, J-Lyt, dduttonnc) and link this fork, the original Frosty and Frosty v2 (`FrostyModManager/Properties/AssemblyInfo.cs`, `FrostyEditor/Properties/AssemblyInfo.cs`, `FrostyEditor/App.xaml.cs`, `FrostyPlugin/App.cs`, `FrostyPlugin/CreditsFMM.txt`)
- Check for Updates compares the latest `dduttonnc/FrostyToolsuite` release tag (the build date) with `App.BuildVersion`, shows newer `ChangeLog.txt` entries and Yes opens the release page. Errors are only logged (`FrostyPlugin/Utils/UpdateCheckerUtils.cs`, `FrostyPlugin/Windows/UpdateCheckerWindow.xaml.cs`, `FrostyModManager/App.xaml.cs`, `FrostyEditor/App.xaml.cs`, `FrostyEditor/ChangeLog.txt`)

### DAI
- Can be picked again in the profile pickers (`FrostyModManager/Windows/PrelaunchWindow2.xaml.cs`, `FrostyEditor/Windows/PrelaunchWindow2.xaml.cs`, `FrostyPlugin/Windows/FrostyProfileSelectWindow.xaml.cs`)

# 2. J-Lyt's Frosty

Frosty for Dragon Age: The Veilguard, built on the original Frosty's unreleased 1.0.7. Its notes are in section 2 of [EDITOR_PATCH_NOTES.md](../EDITOR_PATCH_NOTES.md), and the code is at https://github.com/J-Lyt/FrostyToolsuite (branch `DragonAge`). Frosty by dduttonnc 1.7 starts from its build "v1.0.7 - 2026.08.21.0" (commit 68f741f).

# 3. Original Frosty Toolsuite

The original Frosty Toolsuite by GalaxyMan2015 and the Frosty team. Its notes are in section 3 of [EDITOR_PATCH_NOTES.md](../EDITOR_PATCH_NOTES.md), and the code is at https://github.com/CadeEvs/FrostyToolsuite. Frosty by dduttonnc 1.0.6.4-dai.1 starts from its branch `1.0.6.4`.
