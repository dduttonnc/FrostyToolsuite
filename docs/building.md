# Building

## What you need

- Visual Studio 2026 (2022 also builds the core projects, see below)
- The **.NET desktop development** workload. Everything targets .NET Framework 4.8.
- The **Desktop development with C++** workload with **MSVC v143 build tools** and **C++/CLI support for v143**, for FrostyHash

Clone with submodules, since two plugins live in other repos:

```
git clone https://github.com/dduttonnc/FrostyToolsuite.git --recurse-submodules
```

## Configurations

Open `FrostyEditor/FrostyEditor.sln`. The platform is always x64.

| Configuration | Output folder | Defines |
|---|---|---|
| Developer - Debug | `bin\Developer\Debug\` | `DEBUG`, `FROSTY_DEVELOPER` |
| Release - Final | `bin\Release\Final\` | none extra |
| Release - Alpha / Beta | `bin\Release\Alpha\` / `Beta\` | `FROSTY_ALPHA` / `FROSTY_BETA` |

The solution also has a plain `Release` configuration.

Releases are built from Release - Final. `FROSTY_DEVELOPER` turns on a few extra checks and always writes the ModData build log (`PrintLog`).

The output folder is inside each program's project folder, so the Mod Manager lands in `FrostyModManager\bin\Release\Final\` and the Editor in `FrostyEditor\bin\Release\Final\`.

## Plugins

Each plugin's post-build step copies its dll to `FrostyEditor\bin\<config>\Plugins\` (the Fifa plugins to `Plugins\Fifa\`, BlankPlugin nowhere). A few also copy to the Mod Manager's `bin\<config>\Plugins\`: LaunchPlatformPlugin, BiowareLocalizationPlugin, FsLocalizationPlugin, MeshSetPlugin and DifficultyWeaponTableDataPlugin. Any other plugin the Mod Manager needs has to be copied there by hand when you test. DatapathFixPlugin lives in a submodule and isn't covered here.

The plugin projects are SDK-style. On a PC with only a newer .NET SDK installed, Visual Studio 2022 can show them as unloaded with no error. Building them in Visual Studio 2026 fixes that.

## Tips

- Use **Rebuild Solution**. A plain Build has skipped changed projects before, FrostySdk in particular.
- FrostyShaders runs `Shaders\Compile.bat` only in Developer - Debug, and nothing else depends on it. The batch file uses the `fxc.exe` committed in `Shaders`, then runs FrostyCmd with a hard-coded game path from the original authors' PC, so it fails on other PCs. That's harmless: FrostyCore embeds the committed `FrostyPlugin\Shaders.bin`, and the batch file never updates it. Rebuilding that file isn't documented yet.
- FrostyCore asks Git for the commit at every build and adds it to the version in the logs, About and the crash report (`FrostyPlugin/GitVersion.targets`). Edits that aren't committed add "+ local changes", so commit before you build a release. Without Git, or from a source zip, it builds too and says "commit unknown".
- Don't retarget FrostyHash if Visual Studio offers to. It needs v143.
- After changing anything that affects what Frosty writes for a game, raise its number in `FrostySdk/DataVersions.cs` so players' caches or ModData rebuild once (see [cache.md](cache.md), [mod-apply.md](mod-apply.md)).

## Testing a change that shouldn't change output

For speedups and refactors, build the cache and ModData before and after, and compare them byte for byte (`fc.exe /b` on Windows). The cache should match exactly. ModData can differ from run to run because parts of the apply write in parallel, so a ModData difference on its own doesn't prove anything broke. A change that does alter output needs an in-game test.
