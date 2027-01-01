# Game data in short

Just enough Frostbite to follow the rest of these notes. Names are the ones the code uses.

## Folders

A game has its base data in `Data`, and a patch on top of it. Where the patch lives depends on the game (`FrostyModExecutor.GetPatchPath`):

| Game | Patch folder | DLC |
|---|---|---|
| DAI (also BF4, NFS Rivals, NFS 2015, GW2) | `Update\Patch\Data` | folders in `Update` with a `package.mft` |
| FIFA 17 | `Update\Patch\Data` | none |
| MEA and most games of that era | `Patch` | folders in `Update` with a `package.mft` |
| DAV, Dead Space, NFS Unbound, BFV | none, everything is in `Data` | |

`FileSystemManager` keeps a list of source folders (from the game's profile, below) and resolves a name by trying them in order, patch first. `native_patch/` and `native_data/` in front of a name limit the search to the patch or to everything else.

For profiles with an `Update` source (DAI and MEA among them), `FileSystemManager.AddSource` searches every folder under `Update`, at any depth, and adds `<folder>\data\` as a source for each one that has a `package.mft`. Paths with `\patch` in them are skipped. So a stray folder left in `Update` by another tool is read as if it were DLC. Don't leave anything there.

## layout.toc

`layout.toc` in the patch (or base) folder lists the superbundles and holds `head`, the game's build number. Frosty uses `head` as the game version: it's stored in the cache and in each .fbmod, and a change in it means the game was patched.

## Superbundles, bundles, catalogs

- A **superbundle** is a `.toc` and `.sb` pair. The toc lists its bundles, and for chunk superbundles, its chunks.
- If the toc has `cas` set, its bundles point at data in cas files by sha1. If not, it's a **binary superbundle**: bundles and data sit inside the `.sb` itself. DAI uses both kinds. Its Trespasser level superbundles, for example, are binary.
- A **bundle** is a group of assets loaded together: lists of ebx, res and chunks. Code refers to bundles by `Fnv1.HashString(name.ToLower())`.
- A **catalog** is a folder with `cas.cat` and `cas_01.cas`, `cas_02.cas`... The cat maps each sha1 to a cas file, offset and size (`CatReader`). DAV and Dead Space store their data another way (`CasAssetLoader`), **not written up yet**.
- On games with an `Update\Patch` style patch, a patched bundle can be a **delta** of the base one (`delta` in the toc): it lists only what changed, and the reader merges it with the base copy.

## Assets

- **ebx**: typed objects (the game's classes), found by name and guid. Reading them needs the game's SDK (below).
- **res**: binary resources with a `resType` (texture, mesh set, shader block depot...), a `resRid` and a few bytes of `resMeta`.
- **chunks**: raw data found by guid, mostly texture mips and mesh vertex/index data. A chunk entry also carries:
  - `h32`: a name hash. For textures it's the texture's name hash, which is how a chunk is tied to its texture.
  - `logicalOffset` / `logicalSize`: the uncompressed range of the full data this chunk entry stands for.
  - `rangeStart` / `rangeEnd`: a range in the compressed data. As far as we understand, this is the part a bundle carries itself (the small mips), while the rest is streamed from the cas file. **Our reading of the code, not confirmed against the engine.**
  - `firstMip`: for textures, the first mip in the bundled part.

A DAI cas bundle also has a `totalSize`: the compressed size of all its ebx and res, plus each chunk's range, or the whole chunk when it has no range. True for all 4,400 of the game's bundles we checked. What the game uses it for is **unverified**.

Data in cas files and mods is compressed in blocks, each with an 8 byte header (`CasReader`, `Utils.CompressFile`).

## Game profiles

Each game has a profile, stored obfuscated in `FrostySdk/Profiles.bin` and read by `ProfilesLibrary`. The ones we work on most:

| | DAI | MEA | DAV | Dead Space |
|---|---|---|---|---|
| Profile key (and exe name) | `DragonAgeInquisition` | `MassEffectAndromeda` | `Dragon Age The Veilguard` | `Dead Space` |
| Data version (`ProfileVersion`) | 20141118 | 20170321 | 20241031 | 20230127 |
| Cache name | `dragonage` | `masseffect` | `DragonAgeTheVeilguard` | `deadspace` |
| Deobfuscator | `DADeobfuscator` | `MEADeobfuscator` | `NullDeobfuscator` (none) | `NullDeobfuscator` (none) |
| Asset loader | `LegacyAssetLoader` | `StandardAssetLoader` | `CasAssetLoader` | `CasAssetLoader` |
| Sources | `Update\Patch\Data`, `Update` (DLC), `Data` | `Patch`, `Update`, `Data` | `Data` | `Patch`, `Data` |
| Ebx version | 2 | 2 | 6 (RIFF) | 6 (RIFF) |
| Needs a key | no | no | yes | yes |
| SDK | `DragonAgeSDK` | `MassEffectSDK` | `DragonAgeTheVeilguardSDK` (`_EA` for the EA app build) | `DeadSpaceSDK` |

These come from decoding Profiles.bin with the same steps as `ProfilesLibrary.Initialize`. Plugins can add profiles too (`RegisterProfile`).

`ProfileVersion` has a `Madden21` value, but Profiles.bin has no Madden 21 profile. Games EA has delisted on PC, which we can't test, are listed under [Delisted games](../README.md#delisted-games) in the README.

## SDKs

The game's classes come from `Profiles\<SDK>.dll` next to the exe. When the SDK's version doesn't match `head`, the splash window offers to update it (`SdkUpdateWindow`), which reads the classes from the running game (`ClassesSdkCreator`) into `TmpProfiles\`. `TypeLibrary.Initialize` moves it into `Profiles\` on the next start. It finds the type list by scanning the game's memory for a code pattern: newer games match the first one, older games like DAI and SWBF2 one of the original Frosty's patterns after it. NFS Unbound tries them in the old order. Skip (only when an SDK exists) keeps the old one. Cancel, or closing the window, stops the update: each step checks the cancel token, and the window waits for the running step to return so it doesn't keep reading the game data while loading carries on. Creating SDK can't be cancelled.

DAV's EA app and Steam builds differ in a few types, so each has its own SDK. `ProfilesLibrary.SetGameHead` picks the EA one when `head` is in `GameVersions.DragonAgeTheVeilguardEA`.

## Keys

Profiles that need a key (DAV, Dead Space and other newer games) read it from `<cache name>.key` in Frosty's folder, and ask for it the first time. Never ship a key file in a release.
