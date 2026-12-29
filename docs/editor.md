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

Every way to bring a mod into the Editor goes through `MainWindow.ImportProjects`. If dropping a mod on the window is ever added, send the file there too.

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

## Veilguard skeletons

Every section of a Veilguard skinned mesh lists its whole skeleton as its bone list, so the length of the list tells the skeleton: 521 bones is `RGZ_skeleton` (human bodies, companion hair), 128 is `WRAP_skeleton` (`TechAnim/ToolsData/HeadData/JointWrap`, nearly all player hair cards, even though many are named `.rgz_mesh`). The FBX carries bone names and the mesh only numbers, so the picked skeleton decides both ways. Exporting and importing with the same wrong skeleton comes out right, because the wrong names turn back into the same numbers. Joining that FBX with a mesh from its real skeleton doesn't: one bone name then stands for two bones. Bone 19 is the head on RGZ and a cheek bone on WRAP, and RGZ numbers past 127 don't exist in a hair on WRAP. `DavSkeletonCheck` warns on export and import when the count doesn't fit the picked skeleton, and the import says so when points are weighted to bones past the end. A mesh the project added is not checked, since it has no game original.

## Guides

Help > Guides opens how-to texts that ship inside the program, so a creator can't miss them the way an external page is missed. `Guide.All` (`FrostyPlugin/Windows/GuideWindow.xaml.cs`) lists them with a title, a file, the games each one is for and the programs that list it (`Guide.Programs`: the Editor, the Mod Manager or both). Each program's Help > Guides (`GuideWindow.FillMenu`) shows them in sections with grey labels: the loaded game's guides, then All Games (a guide with no games), then the program's own (`AboutProgram`). A section with no guides is left out. A guide can also carry a test of the loaded game (`Guide.When`) for what a list of games can't say: the sound guide is only listed when the game has sounds the import takes. A guide with a `Url` instead of a file is someone else's online guide: the menu opens it in the browser, and `Tip` becomes the menu item's tooltip. The texts are resources under `FrostyPlugin/Guides`.

To add a guide, put a text file there, add it to `FrostyCore.csproj` as a `Resource` and add a line to `Guide.All`. The window reads a small markup: `# ` title, `## ` heading, `- ` bullet, `1. ` numbered step (a list starts at the number its first step has), `> ` note box, a blank line between blocks, and inside a line backticks for names, `**` for bold and `[text](https://...)` for a link (only https links open). A line `![tip](Folder/picture.png)` shows a picture from `FrostyPlugin/Guides`, at its own size or smaller to fit, and a click opens it full size. Add each picture to `FrostyCore.csproj` as a `Resource` too. `GuideWindow.Show` opens one window per guide and doesn't block the Editor, so it can stay open next to the work.

## Resources

Help > Resources lists web links for the loaded game: Discord servers, wikis, tutorials. The links belong to the game's modding communities, not to us, so they aren't in the code. Each community has a text file in the `CommunityLinks` folder next to the exe, and `CommunityLinks.FillMenu` (`FrostyPlugin/Windows/CommunityLinks.cs`) reads the ones for the loaded game when the main window opens. Without any, the menu stays hidden. Only the Mod Manager has the menu so far. The Editor can call the same `FillMenu`, and needs the `CommunityLinks` item from `FrostyModManager.csproj` in its own project file.

`CommunityLinks/_Example.txt` in the repo explains the format. Files that start with an underscore are skipped. A new file in that folder is copied to the build without a change to the project file.

The files come from outside, so only `https://` pages with a normal host name are accepted (no user name, port or IP address). Look-alike letters in a host name are shown as `xn--`. A click shows the full address and asks before the browser opens. Lines that don't fit are skipped with a warning in the log.

## MeshVariationDatabase

For DAI, MEA and other games that use `MeshVariationDatabase` ebx, the Editor builds an index of every variation the first time it needs one and keeps it in `Caches\<cache name>_mvdb.cache` (`FrostyPlugin/Viewport/MeshVariationDb.cs`). The mesh viewer uses it to find each mesh's materials and textures. The newer games (DAV, Dead Space, NFS Unbound, recent FIFA and Madden) skip it.
