# The Editor

Notes on the parts of the Editor this fork changed most: project files, which format gets saved for which game, exporting mods, and plugins.

## Project files (.fbproject)

Two kinds:

- **Binary**, magic `0x00005954534F5246`, then a u32 version. Read by `FrostyPlugin/IO/ProjectFile.cs`, written by `ProjectFileWriter.cs`, both driven from `FrostyProject.cs`.
- **Legacy**, a `DbObject` with `version`, `gameProfile`, `modSettings` and so on (`FrostyProject.LegacyLoad`). Only very old projects.

### Versions and layouts

Binary versions 9 to 19 are read. Other Editors reused version numbers for different layouts, so one version can have more than one layout (`ProjectFormat.cs`):

| Version | Written by | Differences |
|---|---|---|
| 9 to 13 | older Editors | user data from 12, bundle lists from 13 |
| 14 | Frosty 1.0.6 | chunk first mip and h32 before the modified flag |
| 14, 15 | Frosty 1.0.7 | chunks list their superbundles |
| 16 | Frosty 1.0.7 | both of the above |
| 17 | the Veilguard Editor | adds the mod page link |
| 17 | the Dead Space and NFS Unbound Editor | no link |
| 18 | the Veilguard Editor | adds Dex data |
| 19 | this Editor (and the Veilguard Editor) | everything above |

`ProjectFile.Read` tries every layout for the file's version, first with strict sanity checks and then without, and keeps the first one that reads to the end. It builds an index of the whole file (the data stays on disk) before anything in the Editor changes, so a file that can't be read fails cleanly with the reason and the section it failed in.

Body order: profile key, created and modified times, game `head`, mod details and images, added bundles / ebx / res / chunks, edited ebx, edited res, edited chunks, then the custom data list (plugins' own data).

After the custom data there can be an **extra block** (magic `0x02005954534F5246`, version 1) for what the chosen layout can't hold: the mod page link, chunk superbundles, and the plugins' custom data when saving in the 1.0.6 layout. Other Editors stop reading before it.

A project with **locked assets** ends with one more block (magic `0x03005954534F5246`, version 1). They come from an imported mod and this Editor can't read them, so the block holds their data as the mod had it (`KeptAssetData`), with name, links, bundles, plugin id and the reason. The last 16 bytes of the file are the block's offset and the magic again, and `ProjectFile.ReadKept` finds it from there. Locked assets are in no other list of the file, so other Editors open the project without them.

### Which format is saved

`SaveFormat.Current` picks per game:

| Game | Project | Mod (.fbmod) | Opens in |
|---|---|---|---|
| DAI, MEA | version 14 (1.0.6 layout) | version 5 | Frosty 1.0.6 and this Editor |
| every other game | version 19 | version 7 | this Editor and the Veilguard Editor |

'Always Save In The Newest Format' (`AlwaysSaveNewestFormat`, Options > Editor, default off) always saves the newest. In the 1.0.6 format, plugin edits that Frosty 1.0.6 can't read (initfs files, for example) are left out of exported mods with a warning in the log. After saving, the log says which format was used and which Editor opens it.

## Exporting a mod

`FrostyModWriter.WriteProject` writes the .fbmod (format in [mod-formats.md](mod-formats.md)):

1. Header and mod details, icon, screenshots and Dex data.
2. Added bundles (unless the config key `AddedBundlesFbmod` is false).
3. Changed ebx. Edits that only touch transient fields (like ids) are skipped. A changed (not added) asset whose type has a custom handler, for example a localized string table, saves through the handler, so the Mod Manager can merge it with other mods.
4. Changed res, then chunks (chunks are only written when changed directly, not through their ebx or res).
5. Plugin custom data.
6. The no-import mark, if the creator asked for it.
7. The data table.

The mark is on when the creator ticked "Don't let this Editor import this mod" in the Export Mod window (`ModSettings.NoEditorImport`). The box starts from `ExportModsNoImport` (Options > Mod Settings, default off) at every export and isn't saved in the project. A choice that differs from the setting is remembered when the export is cancelled, until the mod is exported. Import Project, Import Folder and File > Open refuse a marked mod for everyone, its creator included, and the import window lists it greyed out with a red status. Never add a way around that.

Every way to bring a mod into the Editor goes through `MainWindow.ImportProjects`. Files dropped on the window go there too.

When a plugin has put bundles on the whitelist (`App.WhitelistedBundles`), a launch from the Editor leaves out ebx that isn't in any of them, and the executor drops bundle changes outside them.

## Plugins

`PluginManager` loads every dll under `Plugins\` (sub folders too). A plugin registers what it adds with assembly attributes from `FrostyPlugin/Attributes`, for example:

- `RegisterAssetDefinition`: an editor and icon for an asset type
- `RegisterCustomHandler`: a handler that saves an ebx or res type to mods and merges several mods' changes at apply time
- `RegisterMenuExtension`, `RegisterToolbarExtension`, `RegisterTabExtension`, `RegisterDataExplorerContextMenu`: UI
- `RegisterOptionsExtension`, `RegisterStartupAction`, `RegisterExecutionAction`, `RegisterProfile`, `RegisterThirdPartyDll`

`PluginValidForProfile` and `PluginNotValidForProfile` limit a plugin to certain games. The Mod Manager loads plugins too, for their handlers and launch actions.

When the Editor gets a built-in version of what an outside plugin does, add that plugin to the list in `FrostyEditor/ReplacedPlugins.cs`, by its assembly or file name, with a line on what to use instead. The Editor then doesn't load it, leaves the file alone and tells the user. The Mod Manager has no such list.

Messages every user gets, at start or before the first import, are in `FrostyEditor/Notices.cs`. Add a new start message to the same box instead of opening another one.

`BlankPlugin` is an empty plugin project to start a new one from.

## The Unreal layout

Themes > UI Layout or Options > Layout and Theme > Layout, stored as `EditorLayout`. Original is the default. Both layouts run the same controls, so a fix in a viewer or a tool counts for both.

- `MainWindow.EnterUnreal` takes the controls out of the usual window with `ControlMover` and puts them into `UnrealLayout` and its panels. `LeaveUnreal` calls `ControlMover.Restore`, which puts every control and every changed value back in the reverse order. Anything the layout changes on a control of the usual window has to go through `mover.Set`, `Take` or `MoveTo`, or it stays changed in the Original layout.
- The code is in `FrostyEditor/Windows/MainWindow.Unreal.cs`, the looks in `FrostyEditor/Themes/Unreal*.xaml` and `FrostyPlugin/Themes/ViewStyles.xaml`.

### Panels

A panel is a `DockPiece`: an id, a title, an icon, a content. It never knows where it sits. `DockManager` has all of them and a tree of `DockSplit` and `DockTabs` for the main window and for each `DockWindow`. To add a panel, make a `DockPiece` in `MainWindow.AddPanels` and set `Neighbor` to the panel it belongs beside. Saved arrangements that don't know it yet put it there. `Fits` hides a panel while it has nothing to show.

The tab of a plugin (`TabExtension`) becomes a panel on its own (`FillPanels`), with the id `plugin:` and its title.

`LayoutStore` has the built-in arrangements and `%LocalAppData%\Frosty\editor_layouts.json`: `saved` holds the ones with a name, `last` how the panels were left with each set of monitors. Places on the screen are in pixels (`DockScreen`), since monitors can differ in scale. A saved layout comes back exactly, with its windows and the place of the Editor's own one. A built-in one only moves the panels, so floating ones stay out. `LayoutStore.Spread` gives the windows their places when everything goes out: the Content Browser, the asset tabs and Details on the Editor's monitor, the helpers on the others. `DockManager.PullApart` keeps the last places for each set of monitors that the Scenery Editor was on (`otherwise`), so they are there again once it closes. With monitors that have no places yet, a start takes over the newest arrangement (`newest`) and spreads its panels. `EditorStartLayout` names the saved one to start with.

`DockSnap` has the rules for snapping, for a drag by the tab and by the title bar alike. A window counts as a neighbor when it is a visible `DockWindow` or stands in the taskbar, such as the Editor and the Scenery Editor. `DockSnap.Land` says where the dragged one ends up and which others move for it (`DockLanding`).

`DockTiles` has the numbers for making room. It takes the windows of a monitor as tiles, leaves out loose ones that lie over others, finds how far the new place reaches, uses free space first and then makes all tiles in that stretch smaller by the same share, down to their smallest size. The Editor and the Scenery Editor never move for a panel. While one of them fills the monitor, nothing is inserted there. `DockBorders` moves the windows that share a border with the one that is resized.

While a panel is dragged by its title bar it has no maximize button (`DockScreen.DragWithoutSnap`), or Windows would snap it to half of the monitor at the same edges.

### Viewers

When an asset is open, `EditorPanels` takes the properties (`PART_AssetPropertyGrid`) and the tabs Properties, Variations, Mesh and Scene from beside its viewer and shows them as panels. It works for any `FrostyAssetEditor` whose template has a `Grid` with the viewer and the properties in two columns, so older plugins need no change. A side tab with another name stays where it is. The panels stand under a `FrostyAssetPanel`, so use `FrostyAssetEditor.Of` to find the asset's editor from a control.

A viewer reads its data in `LoadData`, with `LoadRes<T>` for a res. That runs before the tab opens, and when it throws, the asset opens with only its values and a message.

A viewer or tool can have a second look for this layout:

- `EditorLook.IsUnreal` is inherited and true everywhere in the Unreal layout. A trigger on `core:EditorLook.IsUnreal` in the style picks the other template, see `Plugins/TypeExplorerPlugin/Themes/Generic.xaml`.
- `ViewStyles.xaml` has the bars, lists, headers and buttons. Merge it in the plugin's `Generic.xaml`, since `StaticResource` doesn't find it otherwise.
- `ViewPane` is a list with a filter, sorted columns and a count.
- `ViewKeyHelp` is a box over a view with its keys and mouse controls.
- A tab behind another one is in no tree, so it would lose an inherited value at every tab change. `MainWindow` sets `IsUnreal` on the content of each opened tab, and a control that is taken out of the window needs the same.
- An editor with a `FrostyViewport` calls its `Shutdown` in `Closed`, or its textures stay in memory until the Editor closes.
- `EditorLinks.OpenInNewTab` and `ViewList.OnMiddleClick` give a list of assets the same middle click as the Content Browser.
- A value set in code on a part of a template wins over the template's triggers.
- Lists scroll by row or have `VirtualizingPanel.ScrollUnit` set to Pixel. Without it, a list with columns makes all its rows at once.

### My Changes

`ChangesPanel` has a row for each `ProjectChange`: every changed asset, and every changed file that belongs to none of them (`ProjectChange.FindOthers`), such as InitFS files and chunks. All changed texts are one row, since the same text can be in over eighty files. `MainWindow.RefreshChanges` looks through the whole game on another thread, every few seconds and after a revert, and fills the panel only while it's visible.

A viewer with Compare overrides `FrostyAssetEditor.StartCompare`, and its `AssetDefinition` says in `CanCompare` whether the row gets the button. A tool that shows files overrides `FrostyBaseEditor.ShowFile` to pick the one whose row was opened, and `Reload` to show them again after a revert.

Revert always goes through `MainWindow.RevertAssets`, which asks first in the Unreal layout.

### Find Anything

Menu entries, panels, options and tools show up on their own, with nothing to add for a new one. A view with modes of its own can list them in `FrostyAssetEditor.GetViewModes`.

### Undo and Redo

`ProjectHistory` works for both layouts and needs nothing from an editor or a plugin that changes assets the usual way. `ModifyEbx`, `ModifyRes`, `ModifyChunk`, `RevertAsset`, `LinkAsset` and setting `IsDirty` all report the file (`AssetEntry.Touch`). A step closes at the next click or key, or after a quarter of a second, and not while a window is open that has to be answered first, so an import with its questions is one step. The files are then compared with their last known state, and nothing is stored when they are the same.

- `ProjectHistory.Name("Import into {0}")` gives the step a name, `{0}` is the asset. Without it the step is called Change, Add, Remove or Revert and the asset.
- The values of an asset are changed in place, so their state is taken when a tab opens or something reads the project's copy (`AssetManager.EditedRead`). An undo writes the values back into the same objects.
- After an undo, a tab of `FrostyAssetEditor` shows its values again. An editor from a plugin opens again, unless it overrides `ShowRestored`. A tab that isn't in front opens again when you pick it.
- Tools get `FrostyBaseEditor.Reload` after an undo of anything but values. One that shows values of an asset, like the Localized String Editor, overrides `ShowsValues` to get it then too.
- A tool that saves with every letter typed doesn't fill the list: letters that go into the same files without a pause of 2 seconds become one step.
- `using (ProjectHistory.Skip())` is for changes with an undo of their own, such as the Scenery Editor's. The steps that touch the same files are gone after it.
- It keeps up to 200 steps and 512 MB. New Project and opening one start it from zero, saving doesn't.

### Drop to import

A file dropped on an asset runs the asset's usual import, and `FrostyOpenFileDialog.Give` hands it the file in place of the dialog. Imports from `AssetDefinition.GetSupportedImportTypes` work on their own. Where two of them have the same ending, like the two kinds of `.bin`, the first one is taken. An import that sits in the editor needs its file endings in `AssetDefinition.EditorImports`. An editor without an Import button in the toolbar, or one with several places for a file, overrides `FrostyAssetEditor.ImportDropped`.

### Small windows

`WindowLook.Dress` changes a `FrostyDockableWindow` as it opens: title bar, icon, and the main button on the left. A new window needs nothing for it. In the Original layout only Options gets it. Its icon can be added to `WindowLook.icons`.

### First start

`SetupWindow` opens after the first game has loaded, until `FirstSetupDone` is set. Each choice is an ordinary option as well and works right away. Help > First Start Setup opens it again.

## Guided tours

`MainWindow.GetTours` (`MainWindow.Tours.cs`) builds the tours each time, so the stops fit the game and the layout. A `TourStop` has a title, a text and `Find`, which returns the controls it is about. `Open` gets the place ready, such as showing a panel that is closed or opening an example model, and `Leave` puts it back. `IsTried` ticks off the "Try it" line. A stop whose controls don't show up within `Seconds` is left out.

To add a stop, give the control an `x:Name` or a `PART_` name and find it with that. `TourGuide` looks again several times a second, so the bright part follows a panel that moves. `TourShade` is the dark layer over each window, and the mouse goes through it.

## Load Profile

`LoadProfileWindow` shows both new layouts, and one list of games moves between them (`LoadProfileWindow.Layouts.cs`). Categories, sorting and dragging are in `LoadProfileWindow.Categories.cs` and store the same settings as the Mod Manager. `PrelaunchWindow2` is the Original layout, so a fix for how a game gets loaded has to go into both.

## What's New on the Home page

`WhatsNewPanel` shows `FrostyEditor/WhatsNew.txt`, a short list by hand. A line with `- title: text` is a point, any other line starts a group. "Scenery Editor" gets the build number by itself. Change the file when a new Editor or Scenery Editor build brings something people should see. The full list is `EditorChangeLog.txt`, behind All Changes.

## Settings shared with the Mod Manager

The settings both programs use (launch, logging, theme, CPU threads and a few per-game ones, listed in `SharedConfig`) live in `%LocalAppData%\Frosty\shared_config.json`. Each program also keeps its own config file, and a file watcher picks up the other program's saves. The Editor's 'Share Settings With Mod Manager' (`ShareSettings`, default on) turns this off for the Editor.

## Imports with DAI rules

- Mesh import has DAI-only handling for the 63 bone limit, see [dai.md](dai.md).
- Texture import compresses the chunk in two parts at the header's first mip (`Utils.CompressTexture`), see [dai.md](dai.md).

## Batch export

Data Explorer right-click: Export Folder... on a folder (Export Whole Game... on the root), Export Selected... and Export With Textures... in the list; Tools > Batch Export... opens the folder window with nothing ticked. On for DAI and Veilguard (`BatchExporter.IsAvailable`), each further game needs its own skeleton rule and a look at how it names voice languages first. Veilguard has no EBX export yet (`HasEbx`). Its skeletons come from the length of a mesh's bone lists and its name (`DavSkeletonPicker`), and the textures of a mesh from the mesh's own materials and the shader presets they are on. The swarm meshes are misread by the exporter, so they are skipped. Kinds: meshes, textures, sounds (`SoundWaveAsset`, in Veilguard `NewWaveAsset` and `LocalizedWaveAsset`) and EBX (every asset).

`BatchExportWindow` collects the assets and settings, `BatchExporter` runs them on STA converter threads (CPU Threads option, or one with Slow storage) and calls each type's `AssetDefinition.BatchExport`, which must not open windows and should hand finished files to `BatchExportSettings.Write` so one thread does the writing. Up to four meshes are prepared at once, and only one is inside the FBX library. A plugin can add batch export for its own type by overriding `BatchExport` and `MeasureForBatchExport`. The log goes in the export folder, so a run can be checked afterwards.

Sounds: `SoundWaveAssetDefinition.BatchExport` writes one WAV per track through `SoundWaveDecoder`, which the sound editor uses too. `NewWaveAssetDefinition` does the same for Veilguard through `NewWaveDecoder`, with the track table from the sound's `NewWaveResource`. `ealayer3.dll` crashes when two threads use it, so `EALayer3.Decode` takes a lock. DAI voice lines carry their language in the asset name (`LanguageFormat_English`), and `BatchExporter.LanguageOf` reads it there. Veilguard's end in `.vo.en`, `.vo.fr` or `.vo.de`, some with `_stereo` after it. An asset whose sound data isn't in the game files (a language pack that isn't installed) is skipped, not failed.

## Veilguard cloth meshes

A Veilguard cloth mesh (cape, skirt, hair with physics) has a `ClothObjectBlueprint` whose `ClothEntityData` names three assets: the mesh, a `ClothWrappingAsset` and a `ClothAsset` (the simulation). The wrapping res (`EAClothEntityData`) ties every mesh vertex to points of the simulation: a 24 byte header with the LOD count, then per LOD a 52 byte header (vertex count at +4, entry size at +12, weight size at +24), the weights of every vertex, the simulation point numbers of every vertex, and after the last LOD a block that doesn't depend on the vertices. The full layout of this res and of the simulation res is in [dav-cloth.md](dav-cloth.md). Entries are in vertex buffer order over all sections, and each LOD's count must equal the mesh LOD's vertex total or the cloth explodes in game.

Mesh import rebuilds that res (`ClothWrappingImport`, `ClothWrapping.cs` in `Plugins/MeshSetPlugin`). It copies from the game's own mesh and wrapping, so a second import starts clean. A new vertex that has the UV of exactly one old vertex takes that vertex's entry, however far it moved. Other vertices take the entry of the old vertex nearest to where they would be on the old mesh, judged by how their nearest kept neighbour moved. `RegionIds` and `BlendWeights` come from the same old vertex, because the FBX carries them as 8 bit colours (a repainted blend is kept). The simulation res is not touched unless Reshape Cloth Simulation is ticked, see below.

A duplicated mesh has no game original. Its own current mesh and wrapping are used while they fit each other. When they don't, which happens when the mesh was imported while its blueprint still named the game's wrapping (that import skips the wrapping, because another mesh uses it), the import copies from a game mesh whose blueprint names the same `ClothAsset`. That works because a wrapping's point numbers are triangle slots of that simulation. If the Cloth asset is a copy too, an unchanged copy of a game wrapping still tells which game mesh it was made for. A copied wrapping asset that still points at the game's res is left alone, since writing it would change the game mesh's cloth.

A vertex whose blend is painted to 0 leaves the cloth and follows the bones, which is how to keep a part hidden inside the body still. In Blender that is the `BlendWeights` colour attribute, red channel. A section whose FBX meshes lack those colours gets the game's blend back instead. The log warns when cloth vertices end up more than 10 cm from the vertex whose entry they got, since the cloth then pulls them from far away. Entries of the 64 byte kind don't take a repainted blend yet.

Reshape Cloth Simulation, a tick box in the Veilguard import settings that is off by default, moves the simulation along with the mesh (`ClothSimulation.cs`). Without it an import leaves the simulation as it is, so the game's simulation pulls a reshaped cape or skirt back toward the game's shape. The import compares LOD 0 with the game's own mesh, and every cloth vertex it can follow from the game's mesh says how far the cloth moved at its place. A mesh that still has the game's vertices in their order is followed vertex for vertex, apart from vertices that moved nothing like their neighbour. Vertices joined before or after them, and the ones the import splits at seams, don't get in the way: `ClothWrappingTransfer.Order` looks for runs of at least 32 vertices with the game's UVs in the game's order. A vertex only counts when every other run it fits lies inside its longest one, so pieces that look alike and share their UVs (studs, leaves) are left to the UV matching when one of them is gone. It is dropped as well when another old vertex on its UV fits the move of the nearest vertex with a UV of its own much better, or when it is out of step with its neighbour on either mesh. Of two copies the first one is taken as the game's, or the one still on the old place, and it gives up when the second one is nearer but moved as well. When less than 90% of the game's mesh is found that way, the vertices found again by their UVs are used, minus any that came from one place of the game's mesh but went to different places. When so much was joined that the UVs say little (of the new vertices that don't share their UV on the game's mesh, under a quarter are found there), the runs are used if they hold at least half of the game's mesh. With the box ticked the wrapping of every LOD goes by the runs too, so it fits the simulation. At least half of the cloth vertices have to be followed, counted on the new mesh or on the game's, whichever has fewer, and geometry modelled anew doesn't move the simulation. Each simulation point takes the move of the six nearest of those vertices, nearer ones counting for more. The first point group, which is pinned to the body, stays where it is. Where that would turn a triangle over, squash it flat or stretch a link more than three times, `Ease` moves the points there halfway to the average move of their neighbours, round after round, until nothing is wrong. It gives up after 50 rounds, when a point would end up more than 5 cm and a third of the farthest move away from where the mesh went, or at once when more than 10% of the triangles or links are wrong. Then the numbers that depend on the shape are rewritten for the moved points: positions, normals, link and tether lengths, path lengths and triangle matrices (see [dav-cloth.md](dav-cloth.md#what-depends-on-the-cloths-shape)). Every import starts from the game's simulation and the game's mesh, so imports don't add up and an import of the game's shape gives the game's file back. A mesh that keeps LOD data inside its res can't be compared once it was imported, and the log then asks to revert it first.

The simulation is left alone, and the log says why, when the mesh is a duplicate, when another blueprint runs a different mesh on the same Cloth asset (duplicate the Cloth asset and point the blueprint at the copy), when the simulation has no pinned points (the log calls that a layout it can't reshape yet), when a rigid piece rides on a triangle that would move, when a triangle would still turn over or lose nearly all of its area, or a link still get more than three times longer or shorter, after evening out, when too few cloth vertices can be followed, or when the Cloth asset or its res isn't the game's simulation for this mesh or a copy of it. A reshaped game simulation is linked to the mesh res, so reverting the mesh reverts it too. Later imports link it again, ticked or not, and say so in the log. A copy of the simulation that the project added is rewritten in place.

## Veilguard strand hair

A `StrandHairAsset` has two res files (`StrandHairAssetResource`, `StrandHairSetResource`), each a table of `{count, offset}` arrays. A strand is either fixed to the head or simulated:

- Fixed strands store every point as half floats, relative to `FirstRenderPoint`.
- Simulated strands store, per point, the distance to a blend of three guide strands, for up to three levels of detail with their own guides. In curly hair some points are kept as radius, height and angle around the line between their neighbours.
- Next to the guide points are their piece lengths and the turn from each piece to the next. Thicker rod guides (`RodSimPointCount`) keep whole frames instead.
- Braids, dreads and ponytails (types with a flag in table 25 of the hair resource) have all their strands on one rod guide, and the stored distance is in the frame of the rod's point, so it turns with it. The low half of the flag is the point of the rod where loose hair joins it.
- Loose hair and thinner rods can hang on a rod (table 24: a point, and how far it moves on per guide). Their first two points are the rod's own, and their frames carry on from its frame. In a few beards and ponytails it's the last two points instead: hair that starts on the head and ends on the rod. The import moves shared points together.
- Three 16x16x16 grids over the fixed strands (`SkinOnlyGridCenter`, `SkinOnlyGridSize`) hold how much hair is in each cell.

The import (`StrandHair.Rebuild`) starts from the game's own hair every time, so importing an older file takes the later changes back. Only a file without any fixed strands, or without any simulated ones, leaves that kind the way it is in the project. Hair that a project or mod added has no game version to start from, so an import into it is refused. The same goes for an asset that another hair was imported into (.bin), as in the mods that put a hair into a beard's files: it uses the other hair's res files, and the message names that hair. Guides go where the strands that follow them went on average, and the distances are worked out again for every level. Counts and blocks stay as they are, so a deleted strand can't be taken out, and the game draws every strand in the list. A deleted strand is therefore laid exactly on one that is still there, with the same guides and distances, so it moves along with it (`StrandHair.Remove.cs`). When a whole strand group is gone, its guides go onto hair that is left too. A braid goes into another braid if there is one, point for point when both have as many. One that is held to the head at both ends comes last, and one with the same settings (`SimParams`) first, since it swings the same way. That hair needs room for all the points, 2 mm each, or the strand would shrink to almost nothing again. Shrinking deleted strands into the head doesn't work: they sparkle, and flash when the character moves fast.

The import also sets a few values of the asset: `SkinOnlyGridCenter`, `SkinOnlyGridSize` and `DisplacementGridLength` for the room the hair takes, `MaxSegmentLength` for each strand group, and `DefaultIterationCount` for hair that got longer. A longer braid jumps around unless it is calculated in more steps, so the game's number is multiplied by the square of the length, up to 30. Loose hair gets more steps the same way, counted from 0.4 m. These five start from the game's values at every import, so set your own after it. Duplicates and such copies that use the same strands get the same values, but a revert of the original doesn't reach them.

The game's longest loose hair (0.89 m) is heavier than its short hair, has more friction and catches less air. Loose hair that an import makes longer than its own length and 0.4 m goes towards the same values (`HairMassMultiplier`, `InternalFrictionFactor`, `Damping`, `LiftForceCoefficient`, `ShapeDragForceCoefficient`, `WindFactor`), and has them at 0.9 m. The numbers are at the top of `StrandHairMovement.cs`. An import moves all six equally far, so a value that doesn't fit the others was changed by hand, and it stays. When all six are back at the game's values, the next import moves them again. Settings that a braid shares are left alone, and a deleted group goes as far as the one it lies on.

The game draws a fixed strand or guide from the place on the head that the `StrandHairBindAsset` gives it, not from its first point, so a deleted strand also needs the place of the one it lies on (`StrandHairBind.cs`). Its resource has 25 tables with 4 bytes per entry:

- 0 to 5: the triangle of the head mesh that each guide starts on, one table per level of detail. 6 to 11: the place in it, as two half floats. After the guides come the other ends of guides that are held at both (tables 19 and 20 of the hair resource). An end on a rod has no place here.
- 12 to 17 and 18 to 23: the same for each fixed strand, in the order of the strand list.
- 24: baked shading, for each point of every strand.

Two hairs in the game have two bind assets, one per head, and both get the change.

Every strand has a number in the file (`primvars:strand`, from 1). It survives editing in Blender, and that's how the import tells which strands are gone. A strand drawn in Blender gets 0 and is left out. A file without numbers is matched by the nearest roots.

The file has one object per kind, `static` and `simulated`. 66 of the game's 184 hairs only have fixed strands and 16 only simulated ones, so one object is normal there.

Blender also exports what is only hidden in its viewport, so a file can hold more than the changed hair. `primvars:hair` is a number made from the name of the game's hair that the strands belong to, the same for every strand, and the import leaves out strands with another one. Files from before it existed don't have it, and their strands stay in. A file made from another hair is only taken when its strands start in the same places. A copy of the hair can be in the file too, and it would bring deleted strands back. An object that isn't in its place is left out when more than half of its strands are also in one that is. Any other two objects that share more than half of the smaller one's strands stop the import, since either could be the changed one.

## Veilguard skeletons

Every section of a Veilguard skinned mesh lists its whole skeleton as its bone list, so the length of the list tells the skeleton: 521 bones is `RGZ_skeleton` (human bodies, companion hair), 128 is `WRAP_skeleton` (`TechAnim/ToolsData/HeadData/JointWrap`, nearly all player hair cards, even though many are named `.rgz_mesh`). The FBX carries bone names and the mesh only numbers, so the picked skeleton decides both ways. Exporting and importing with the same wrong skeleton comes out right, because the wrong names turn back into the same numbers. Joining that FBX with a mesh from its real skeleton doesn't: one bone name then stands for two bones. Bone 19 is the head on RGZ and a cheek bone on WRAP, and RGZ numbers past 127 don't exist in a hair on WRAP. `DavSkeletonCheck` warns on export and import when the count doesn't fit the picked skeleton, and the import says so when points are weighted to bones past the end. A mesh the project added is not checked, since it has no game original.

## Guides

Help > Guides opens how-to texts that ship inside the program, so a creator can't miss them the way an external page is missed. `Guide.All` (`FrostyPlugin/Windows/GuideWindow.xaml.cs`) lists them with a title, a file, the games each one is for and the programs that list it (`Guide.Programs`: the Editor, the Mod Manager or both). Each program's Help > Guides (`GuideWindow.FillMenu`) shows them in sections with grey labels: the loaded game's guides, then All Games (a guide with no games), then the program's own (`AboutProgram`). A section with no guides is left out. A guide can also carry a test of the loaded game (`Guide.When`) for what a list of games can't say: the sound guide is only listed when the game has sounds the import takes. A guide with a `Url` instead of a file is someone else's online guide: the menu opens it in the browser, and `Tip` becomes the menu item's tooltip. The texts are resources under `FrostyPlugin/Guides`.

To add a guide, put a text file there, add it to `FrostyCore.csproj` as a `Resource` and add a line to `Guide.All`. The window reads a small markup: `# ` title, `## ` heading, `- ` bullet, `1. ` numbered step (a list starts at the number its first step has), `> ` note box, a blank line between blocks, and inside a line backticks for names, `**` for bold and `[text](https://...)` for a link (only https links open). A line `![tip](Folder/picture.png)` shows a picture from `FrostyPlugin/Guides`, at its own size or smaller to fit, and a click opens it full size. Add each picture to `FrostyCore.csproj` as a `Resource` too. `GuideWindow.Show` opens one window per guide and doesn't block the Editor, so it can stay open next to the work.

## Resources

Help > Resources lists web links for the loaded game: Discord servers, wikis, tutorials. The links belong to the game's modding communities, not to us, so they aren't in the code. Each community has a text file in the `CommunityLinks` folder next to the exe, and `CommunityLinks.FillMenu` (`FrostyPlugin/Windows/CommunityLinks.cs`) reads the ones for the loaded game when the main window opens. Without any, the menu stays hidden. Only the Mod Manager has the menu so far. The Editor can call the same `FillMenu`, and needs the `CommunityLinks` item from `FrostyModManager.csproj` in its own project file.

`CommunityLinks/_Example.txt` in the repo explains the format. Files that start with an underscore are skipped. A new file in that folder is copied to the build without a change to the project file.

The files come from outside, so only `https://` pages with a normal host name are accepted (no user name, port or IP address). Look-alike letters in a host name are shown as `xn--`. A click shows the full address and asks before the browser opens. Lines that don't fit are skipped with a warning in the log.

## Reading the game's version

`AssetManager.ReadOriginals()` gives an `IDisposable`. While it is held, the thread reads every asset as the game has it, whatever the project changed: `GetEbx`, `GetEbxAs`, `GetResAs`, `GetChunk` and `GetRes`, and also `MeshVariationDb.GetVariations` and the materials of a mesh. Compare uses it to build a second model or texture from the same code. An added asset has no other version, so it is read as it is. The mark counts per thread, so work that is handed to another thread, such as the render thread, has to hold it there. An asset that takes over texture parameters from `MeshVariationDb` shares them with it, so call `MeshVariationDb.KeepOriginal` first. It keeps the copy that Compare shows.

## MeshVariationDatabase

For DAI, MEA and other games that use `MeshVariationDatabase` ebx, the Editor builds an index of every variation the first time it needs one and keeps it in `Caches\<cache name>_mvdb.cache` (`FrostyPlugin/Viewport/MeshVariationDb.cs`). The mesh viewer uses it to find each mesh's materials and textures. The newer games (DAV, Dead Space, NFS Unbound, recent FIFA and Madden) skip it. For Dead Space the 3D view reads only the databases in the model's own bundles, to know its textures (`FrostyPlugin/Viewport/DeadSpaceMaterials.cs`). Duplicating, saving and batch exports don't see those textures.
