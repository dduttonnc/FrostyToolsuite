# Developer notes

How the code and the game data fit together, for anyone working on this fork. These are notes, not a manual. When a note and the code disagree, the code wins, and the note should be fixed.

Anything we haven't proven in the code or in game is marked **unverified**.

- [building.md](building.md): building the solution, configurations, where things end up
- [game-data.md](game-data.md): Frostbite data in short (superbundles, bundles, ebx/res/chunks), game profiles, SDKs
- [cache.md](cache.md): the cache file, when it rebuilds, the cache build
- [mod-formats.md](mod-formats.md): .fbmod (new and legacy), .fbcollection, .daimod
- [mod-apply.md](mod-apply.md): what happens on Launch or Build ModData, the ModData folder, when it rebuilds
- [dai.md](dai.md): Dragon Age: Inquisition specifics (chunks, how the game stores and streams textures, DLC bundles, binary superbundles, the 63 bone limit, .daimod conversion)
- [dav-and-mea.md](dav-and-mea.md): how Veilguard and Andromeda differ from DAI
- [dav-cloth.md](dav-cloth.md): Veilguard cloth meshes (the wrapping res, the simulation res, how a vertex follows the cloth)
- [editor.md](editor.md): projects, save formats, exporting mods, plugins

The change history is in [CHANGELOG.md](CHANGELOG.md) (Mod Manager) and [EDITOR_CHANGELOG.md](EDITOR_CHANGELOG.md) (Editor).

## Map of the solution

The solution is `FrostyEditor/FrostyEditor.sln`.

| Project | Folder | What it is |
|---|---|---|
| FrostySdk | `FrostySdk` | Reading game data: file system, asset/resource managers, loaders, ebx readers and writers, profiles, the cache |
| FrostyCore | `FrostyPlugin` | Shared by both programs: config, options window, mod and project reading/writing, plugin manager, viewport |
| FrostyControls | `FrostyControls` | Shared WPF controls and the themes |
| FrostyModSupport | `FrostyModSupport` | Applying mods: `FrostyModExecutor` and the per-game actions in `Actions/` |
| FrostyModManager | `FrostyModManager` | The Mod Manager |
| FrostyEditor | `FrostyEditor` | The Editor |
| FrostyHash | `FrostyHash` | C++/CLI hashing helpers |
| FrostyShaders | `Shaders` | Viewport shader sources (see building.md) |
| FrostyCmd, FrostyStringGeneration | | Command line tools |
| Plugins | `Plugins/*` | Editor and Mod Manager plugins, mostly one project per folder (`Plugins/Fifa` holds six) |
| | `tools` | Scripts for working on the fork, not part of the build |

`Plugins/DatapathFixPlugin` and `Plugins/MeshVariationDbPlugin` are git submodules (J-Lyt's repos), so clone with `--recurse-submodules`.

## Conventions

- Our code changes carry a short marker comment: `[DAI fix]`, and `[DAV fix]`, `[MEA fix]`, `[DS fix]`, `[SWBF2 fix]`, `[MEC fix]`, `[NFSU fix]`, `[SWBF fix]`, `[GW2 fix]` for those games, `[Editor fix]` in the Editor. `[DAI fix]` is also used for general fixes that started as DAI work. Grep for them to find what this fork changed.
- Keep a fix to its game where you can: check `ProfilesLibrary.IsLoaded(ProfileVersion.X)` (or the `IsDai` helper in the executor).
- If a release changes what Frosty writes for a game, raise that game's number in `FrostySdk/DataVersions.cs`. See [cache.md](cache.md) and [mod-apply.md](mod-apply.md). Before each release, `tools\Check-DataVersions.ps1` lists the changes since the last release that may need it and the games whose numbers weren't raised.
- Every change gets a line in the notes files. Mod Manager: `QUICK_NOTES.md`, `PATCH_NOTES.md`, `FrostyEditor/ChangeLog.txt`, `docs/CHANGELOG.md`. Editor: `EDITOR_QUICK_NOTES.md`, `EDITOR_PATCH_NOTES.md`, `FrostyEditor/EditorChangeLog.txt`, `docs/EDITOR_CHANGELOG.md`.
- The update window downloads `FrostyEditor/ChangeLog.txt` (or `EditorChangeLog.txt` in the Editor) from main and shows everything above the line holding `" - " + BuildVersion` (`UpdateCheckerWindow`). Keep their `vX - <build date>` headers exactly in that form. Both files start with a UTF-8 BOM, keep it. A version that isn't released yet stays out of both until its release, since players would see it in the update window. Its lines go in the other notes files.
- Versions: alpha builds are `1.7.9-A1`, `-A2`..., betas `-B1`..., and the full release drops the suffix. Only `AssemblyInformationalVersion` (both `Properties/AssemblyInfo.cs`) gets the suffix, the file version stays four numbers. `BuildVersion` in `FrostyPlugin/App.cs` is the release tag (build date, e.g. `2026.12.08.1`) and is what the update check compares. The Editor only counts releases with "Editor" in their GitHub title, so a release that ships the Editor needs it there. Alpha and beta builds get their own notes sections, merged into one at the full release.
