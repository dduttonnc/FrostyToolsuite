# Dragon Age: Inquisition

What's different about DAI, and the DAI specific code. For the general flow see [mod-apply.md](mod-apply.md).

## Data

- Profile `DragonAgeInquisition`, `LegacyAssetLoader`, `DADeobfuscator`, ebx version 2 (classic `EbxReader`/`EbxWriter`). See [game-data.md](game-data.md).
- Patch in `Update\Patch\Data`, DLC in the other `Update\<name>` folders. Each DLC folder is linked into ModData on its own, the Patch folder is rebuilt there.
- Patched bundles are often `delta` bundles: the patch lists changes against the base bundle, and a toc can point some bundles at base data and others at delta data.
- Superbundles come in both kinds. Many are cas based, but some are binary (bundles and data inside the .sb), the Trespasser levels for example. In binary bundles the chunk meta list isn't always in the same order as the chunk list (seen in the Trespasser bundles), so code that drops a chunk has to find its meta by `h32`, not by position (`m_removedChunkHashes` in the executor).
- Patched binary superbundle data is merged once at cache build and kept in `Caches\dragonage_sbdata.cas`. A cache without it breaks mod building.

Data numbers in `DataVersions.cs` today: cache revision 0, ModData version 9.

## Chunks and the chunk superbundles

DAI keeps chunks in their own superbundles: `win32/chunks0` and others with `chunks` in the name. Mods reach them through the special bundle name `chunks` (the "chunks bundle"), which for other games is ignored.

At apply time `SuperBundleAction.GetChunkBundle` decides what each one gets:

| Superbundle | Gets |
|---|---|
| `win32/chunks0` | every changed chunk and every added chunk |
| other `chunks` superbundles | changed chunks, and added chunks that replace a chunk the game already has |
| any other superbundle with a chunk list | changed chunks only |

Which chunks count as changed or added comes from the mod: game chunks a mod replaces are modified, and new chunks come from the mod's own `chunks` actions (or its superbundle adds). Legacy mods follow the 1.0.6.4 rules on top of their own actions: FBMODV1 marks every chunk modified, FBMODV3 marks a chunk that has a `firstMip` added, FBMODV2 relies on its own `chunks` actions.

So a brand-new chunk id only goes into chunks0's chunk list. That matters for textures, below.

## Textures

DAI texture res headers follow the version 11 layout in `Texture.Read` (no custom pool id). The executor reads offsets 28 and 108 itself:

| Offset | Field |
|---|---|
| 0, 4 | compressed offsets of mip 1 and mip 2 in the chunk |
| 12 | pixel format |
| 18, 20 | width, height |
| 26 | mip count |
| 27 | first mip |
| 28 | chunk id (16 bytes) |
| 44 | mip sizes (15 x u32) |
| 104 | chunk size |
| 108 | name hash (the chunk's `h32`) |

A texture's chunk is compressed in two parts (`Utils.CompressTexture`): the mips before `firstMip`, then the rest. `rangeStart`/`rangeEnd` mark the second part in the compressed data, and `logicalOffset`/`logicalSize` the mips from `firstMip` on. The second part is kept at least 0x10000 bytes, so for small textures it can start a mip or more before `firstMip`, and then the two ranges don't line up.

Things the executor does for DAI textures:

- **One chunk per texture per bundle.** When mods change the same texture, or an old .daimod conversion added a new chunk without removing the old one, a bundle could end up with two chunks for one texture. `ReconcileTextureChunks` keeps the chunk the winning header points at and drops the rest, and keeps chunks0 in step.
- **Converted .daimods keep their textures whole.** For a mod whose description starts with `(Converted from .daimod)`, every split texture chunk is put back whole: range 0 to the chunk size, logical offset 0, firstMip 0. The split versions showed speckles up close and broken textures on Low.
- **Converted .daimods reuse the game's chunk id.** A .daimod gives each changed texture a brand-new chunk id. In game that showed garbage on Low and Very Low texture quality (tested 2026-12). `DaiReuseGameChunkIds` patches the header back to the game's chunk id when the mod both removes the game's chunk and adds its own, renames the mod's chunk to match, drops the removal and turns the per-bundle add into a modify. Old mods that went through the normal (non-converted) path are left alone.

## Legacy mods and DLC bundles

A legacy .fbmod or converted .daimod lists the bundles it changes itself, and .daimods never list DLC bundles. So the DLC copy of an outfit or texture stayed vanilla next to the modded base game copy. That froze the Black Emporium and kept retextures out of Trespasser.

For DAI, `ProcessLegacyModResources` now adds a Modify for every other game bundle that holds an asset the mod modifies, taken from the cache. Native (v4+) .fbmods always worked this way.

## The 63 bone limit

A mesh section in DAI breaks in game when it uses more than 63 bones: shadows stretch out, or parts shoot out into long spikes. 63 is the most we've seen working in game, not a number from the engine.

Two places deal with it:

- **Mod Manager** (`DaiShadowRepair`, run after handlers): a visible or shadow section over the limit is split into the LOD's empty spare section with the same name, material, vertex layout and categories. It cuts where the triangles stop sharing vertices, or else moves the triangles that touch the dropped bones to the spare, which draws from the same vertices with shared bones on the same slots. With no spare, the least used bones are merged into the heaviest bone the same vertex already has. New bone lists go in before the res pointer table, chunk sizes don't change. Option 'Fix Stretched Mod Outfits' (`DaiShadowRepair`, per game, default on). It's part of the ModData marker, so switching it rebuilds ModData.
- **Editor** mesh import (MeshSetPlugin, `FBXImporter.DaiMaxSectionBones`): splits parts over 63 bones at import, and as a last resort asks before moving the weights of the least used bones. The import boxes 'Don't Fix Stretched Shadows' and 'Don't Fix Exploding Outfits' turn this off.

## .daimod

DAI Mod Manager's format. The Mod Manager converts it on install (`MainWindow.DaiConvertMod`) into a legacy FBMODV3 .fbmod plus a `_01.archive`.

File layout, as the converter reads it:

| Field | |
|---|---|
| magic | 8 chars, `DAIMODV2` |
| i32 | unknown |
| name, XML, script | null terminated strings |
| i32 count | then each resource as an i32 length and its bytes |

The XML has `daimod/details` (name, author, version, description), `daimod/resources` (one element per resource with `type`, `action`, `name`, `resourceId` and the res or chunk fields) and `daimod/bundles` (which resource ids go into which bundle).

What the converter does:

- Title, author and version from the XML, category `DAI Mods`, and the description gets the `(Converted from .daimod)` prefix the executor looks for.
- Add or modify per bundle is decided from the game's cache (is the asset already in that bundle?), not from the .daimod's own flag, which is only used when the bundle isn't found.
- Removals become remove actions. Entries marked `patch="2"` (stored as a patch delta) are skipped with a warning.
- A chunk's `firstMip` comes from the `firstMip` key in its meta, read as a little-endian int. When the texture header disagrees, the range is recalculated from the header.
- Each chunk also gets an add action for the `chunks` bundle.
- It warns when a game patch changed a file the mod replaces (the .daimod's `originalSha1` against the cache).
- If everything matched the game, the mod gets the game's `head` so it doesn't show the "different game version" warning.

**Scripted .daimods**: the script is C#, compiled at install with `CSharpCodeProvider` and run in the configuration window (`ConfigWindow`). Its choices can turn resources off or point them at other data. The original .daimod and the chosen settings are kept in `DAI originals\` inside the game's mods folder (`Mods\DragonAgeInquisition` unless a custom mods folder is set), so Reconfigure... can convert it again with new settings.

DAI Mod Manager's own Patch.daimod (title 'Official Patch', author 'Bioware') is its copy of the game patch, not a mod. Installing it is refused, and a converted copy already in a pack is moved to `Mods\DragonAgeInquisition\Blocked` at startup (`DaiOfficialPatch`).

## Save patch version

DAI writes the patch version from `Update\Patch\package.mft` into saves, and won't load a save with a higher one. Saves made with DAI Mod Manager's merged patch carry a higher number. The 'patch version' setting (Options and the Load Profile window) lets the player report a higher number: `DaiPatchVersion.WriteModDataManifest` copies package.mft into ModData with that `Version` on every launch, so changing it needs no rebuild.

## MeshVariationDatabase

DAI's material and texture choices for a mesh live in `MeshVariationDatabase` ebx assets in the bundles (MEA works the same way, the newer games don't use them). The Editor indexes them for the mesh viewer (`FrostyPlugin/Viewport/MeshVariationDb.cs`) and caches that in `Caches\dragonage_mvdb.cache`. From reading the data, a mesh added to a bundle would need matching entries there for its textures to show. **Not tested in game yet.**
