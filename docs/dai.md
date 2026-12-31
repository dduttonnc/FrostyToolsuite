# Dragon Age: Inquisition

What's different about DAI, and the DAI specific code. For the general flow see [mod-apply.md](mod-apply.md).

## Data

- Profile `DragonAgeInquisition`, `LegacyAssetLoader`, `DADeobfuscator`, ebx version 2 (classic `EbxReader`/`EbxWriter`). See [game-data.md](game-data.md).
- Patch in `Update\Patch\Data`, DLC in the other `Update\<name>` folders. Each DLC folder is linked into ModData on its own, the Patch folder is rebuilt there.
- Patched bundles are often `delta` bundles: the patch lists changes against the base bundle, and a toc can point some bundles at base data and others at delta data.
- Superbundles come in both kinds. Many are cas based, but some are binary (bundles and data inside the .sb), the Trespasser levels for example. See [Binary superbundles](#binary-superbundles).
- Patched binary superbundle data is merged once at cache build and kept in `Caches\dragonage_sbdata.cas`. A cache without it breaks mod building.

Data numbers in `DataVersions.cs` today: cache revision 0, ModData version 14.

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

In the game's own data, chunks the base game uses are listed in `win32/chunks0`, and chunks that only a DLC area uses are in that DLC's chunk group (`win32/chunkgroups/chunks15` for the Winter Palace).

Why replaced chunks also go to the other chunks superbundles: for a chunk the base game lists in its own `Data` chunks0, an entry in the patch's chunks0 alone left the old data showing in the streamed mips (sparkles in game). Copies in the chunk groups fixed it. The rule the engine follows here is **unverified**.

## Textures

DAI texture res headers follow the version 11 layout in `Texture.Read` (no custom pool id). The executor reads offsets 28 and 108 itself:

| Offset | Field |
|---|---|
| 0, 4 | compressed offsets of mip 1 and mip 2 in the chunk |
| 12 | pixel format |
| 18, 20 | width, height |
| 26 | mip count |
| 27 | first mip |
| 28 | chunk id (16 bytes, .NET `Guid` byte order) |
| 44 | mip sizes (15 x u32) |
| 104 | chunk size |
| 108 | name hash (the chunk's `h32`) |

A texture's chunk is compressed in two parts (`Utils.CompressTexture`): the mips before `firstMip`, then the rest. `rangeStart`/`rangeEnd` mark the second part in the compressed data, and `logicalOffset`/`logicalSize` the mips from `firstMip` on. The second part is kept at least 0x10000 bytes, so for small textures it can start a mip or more before `firstMip`, and then the two ranges don't line up.

### How the game stores a texture

- A texture is a res (the header above) plus one chunk with every mip, biggest first. The header's chunk id ties them together, and the chunk meta's `h32` is the texture's name hash.
- In the game's own bundles the chunk is split at the header's `firstMip`: the chunk meta has the same `firstMip`, `logicalOffset` is the size of the mips before it and `logicalSize` the rest. The bundle carries only that tail (the small mips). A cas bundle points at the tail's range in a cas file, a binary bundle holds the tail's compressed blocks inline in the .sb. The big mips are read by chunk id from the chunk superbundles (our reading, **unverified** against the engine).
- The same header and chunk sit in many bundles: base game level and item bundles, and DLC level bundles such as `win32/da3_dlc_blue/layouts/dlcblue_winterpalace`. An outfit texture can be in 5 to 10 more bundles than a .daimod for it lists. Each bundle has its own copy of the chunk meta.
- Some bundles hold a texture's header without its chunk. The executor leaves those header-only.

### What we've tested in game

How a replaced texture behaves depends on its chunk id and on how the chunk is laid out:

| Chunk id | Layout | Result |
|---|---|---|
| new | split like the game's | speckles up close (seen on one test PC), broken on Low and Very Low |
| new | whole (`logicalOffset` 0, meta `firstMip` 0) | fine for most textures, but some are black or rainbow on Low or Very Low |
| the game's own | whole | clean on Very Low, Low, Medium and Ultra, in the base game and DLC areas |

- With a new chunk id, these didn't help: the game's split layout, header `firstMip` 0, the game's own pixel format, `casPatchType` 1 on the bundle entry. Only going back to the game's chunk id did.
- The size of the garbage blocks follows the header's `firstMip`, which suggests the first bundled mip is what comes out wrong. Why a new id only breaks at lower quality is **unverified**.
- The header's `firstMip` and the chunk meta's `firstMip` don't have to match. A whole chunk (meta `firstMip` 0) under a header that says 3 or 4 is clean at every quality.
- Every bundle that holds a texture has to get the new header and chunk. A bundle left with the vanilla pair shows the vanilla texture in that area. When a mod changed a texture's pixel format and size (DXT1 to BC3 at twice the size) in the base game only, the Winter Palace crashed on load with a DirectX `CreateTexture2D` `E_INVALIDARG` error, and updating every copy fixed it. That the format mismatch is what crashed is **unverified**.

### What the executor does for DAI textures

- **One chunk per texture per bundle.** When mods change the same texture, or an old .daimod conversion added a new chunk without removing the old one, a bundle could end up with two chunks for one texture. `ReconcileTextureChunks` keeps the chunk the winning header points at and drops the rest, and keeps chunks0 in step.
- **Converted .daimods keep their textures whole.** For a mod whose description starts with `(Converted from .daimod)`, every split texture chunk is put back whole: range 0 to the chunk size, logical offset 0, firstMip 0. The split versions showed speckles up close and broken textures on Low.
- **Converted .daimods reuse the game's chunk id.** A .daimod gives each changed texture a brand-new chunk id. In game that showed garbage on Low and Very Low texture quality (see above). `DaiReuseGameChunkIds` patches the header back to the game's chunk id when the mod both removes the game's chunk and adds its own, renames the mod's chunk to match, drops the removal and turns the per-bundle add into a modify. Old mods that went through the normal (non-converted) path are left alone. A bundle the mod lists that doesn't hold the texture in the game gets none of it: a modify can't put the data there, and a header with no data crashes the game (DirectX `CreateTexture2D`, E_INVALIDARG).

## Legacy mods and DLC bundles

A legacy .fbmod or converted .daimod lists the bundles it changes itself, and .daimods never list DLC bundles. So the DLC copy of an outfit or texture stayed vanilla next to the modded base game copy. That froze the Black Emporium and kept retextures out of Trespasser. DAI Mod Manager has the same gap, which is why separate Trespasser and Black Emporium fix mods exist.

For DAI, `ProcessLegacyModResources` now adds a Modify for every other game bundle that holds an asset the mod modifies, taken from the cache. Native (v4+) .fbmods always worked this way.

A .daimod also gives a changed mesh brand-new chunk ids: it removes the game's mesh chunks from the bundles it lists and adds its own there. The Modify above only carries the mesh itself, so an unlisted bundle got a mesh pointing at chunks it doesn't hold, which froze the Black Emporium with converted hair mods. `DaiCarryMeshChunks` repeats the chunk swap in every unlisted bundle that holds the mesh. A DAI mesh has up to six LODs (offsets at 32 in the res) and each LOD's chunk id is at 88 in the LOD. The game keeps only the smaller LODs' chunks in bundles, and the largest ones are in chunks0 alone. A mesh chunk's meta `h32` is the hash of the mesh name.

## Binary superbundles

- Bundle headers are big-endian (`BaseBinarySbReader`). Chunk ids in them are stored in RFC 4122 order, while a texture header stores its chunk id in .NET `Guid` order, so the same id has different bytes in the two places (`NativeReader.ReadGuid` with `Endian.Big`).
- The chunk meta list isn't always in the same order as the chunk list (seen in the Trespasser bundles). Code that drops a chunk has to find its meta by `h32`, not by position (`m_removedChunkHashes` in the executor).
- The game's patched binary bundles are deltas of the base .sb, so they can't be read without it. The header is rebuilt first (`LegacyBinarySbReader.PatchStream`), from big-endian u32 ops where the top byte is `0x00` copy N bytes from the base, `0x40` skip N base bytes, `0x80` copy N bytes from the patch. Then the data (`CasReader.ReadPatched`), where the top 4 bits are `0` copy N base blocks, `1` and `2` merge a base block with patch bytes, `3` read N blocks from the patch, `4` skip N base blocks.
- Bundles the Mod Manager writes into ModData have a full header, and their data only uses ops `0`, `3` and `4`.
- Res are stored by `resType`, unsigned, in every binary bundle checked so far (DAI and Garden Warfare 2). Res a mod adds are placed between them by type (`PlaceInsertedRes`), and the game's own never change places, because the delta reads the base data in that order. Cas bundles have no such order.
- When a mod modifies a chunk in a binary bundle, the bundle keeps the chunk's old meta (`firstMip`) and sha1. Not seen causing trouble so far.

## The 63 bone limit

A mesh section in DAI breaks in game when it uses more than 63 bones: shadows stretch out, or parts shoot out into long spikes. 63 is the most we've seen working in game, not a number from the engine.

Two places deal with it:

- **Mod Manager** (`DaiShadowRepair`, run after handlers): a visible or shadow section over the limit is split into the LOD's empty spare section with the same name, material, vertex layout and categories. It cuts where the triangles stop sharing vertices, or else moves the triangles that touch the dropped bones to the spare, which draws from the same vertices with shared bones on the same slots. With no spare, the least used bones are merged into the heaviest bone the same vertex already has. New bone lists go in before the res pointer table, chunk sizes don't change. Option 'Fix Stretched Mod Outfits' (`DaiShadowRepair`, per game, default on). It's part of the ModData marker, so switching it rebuilds ModData.
- **Editor** mesh import (MeshSetPlugin, `FBXImporter.DaiMaxSectionBones`): splits parts over 63 bones at import, and as a last resort asks before moving the weights of the least used bones. The import boxes 'Don't Fix Stretched Shadows' and 'Don't Fix Exploding Outfits' turn this off.

## Hair that needs Mesh Quality Ultra

Most hair mods only replace LOD0. Below Mesh Quality Ultra, and on characters further from the camera, the game draws a lower LOD, which is still the game's hair. Tested in game with Big Bun (mh_qf_121): a copy with LOD0's geometry in all six LODs shows the bun from Low to Ultra.

- `DaiHairLods.OnlyLod0Changed` (FrostySdk): a mesh counts when LOD0 differs from the game's and every other LOD has the game's section count and section triangles, vertices, material and stride. Buffer sizes and bones are not compared: mods made in the Editor import the game's lower LODs again, which pads the index buffer and rebuilds the bone lists (Big Bun LOD1: index buffer 9,408 bytes against the game's 9,396, 4 bones against 5). Only skinned meshes with 'hair' in the name, no inline data.
- `DaiHairLods.CopyLod0`: each other LOD gets copies of LOD0's sections, section bone lists, categories and bone arrays, appended before the res pointer table, and LOD0's index format and buffer sizes. Its own chunk id, names, name hash and flags stay (LODs 3 to 5 have `IsBaseLod`). The old LOD data stays in the res, unused. The header's total section count (u16 at 110) is updated. Each LOD chunk then needs LOD0's chunk data.
- **Mod Manager** (`FixDaiHairLods`, after `DaiShadowRepair`): only whole chunks the mod supplies are rewritten, and a mesh is skipped when another mesh uses one of its chunks (another modified mesh, or a game chunk whose `h32` is another mesh's). A launch from the Editor only logs it, so modders see the hair as it will ship. Option 'Fix Hair Mods That Need Ultra' (`DaiHairLodFix`, per game, default off), part of the ModData marker. With it off, a box asks while ModData is built (`NoWarnHairLods` turns it off).

## Bundle lists of areas

Every area has a `LevelDescriptionAsset` ebx whose name ends in `/description_win32`: 55 for the single player areas (DLC included), 36 for multiplayer, menus and the world map. It has two lists, `Bundles` (`LevelBundleLoad`, with `TryKeepBetweenLevels`) and `SuperBundles`. A mesh the area's bundles don't have isn't drawn, so character and outfit swaps add the bundle that has it, plus its superbundle. Without it the character is only a head, for example. Tested in game with Cullen's outfit in Trespasser and with several outfits at the Winter Palace.

An ebx is replaced as a whole, so of two mods that change the same area only the last one's lists were used. `CombineDaiBundleLists` in `FrostyModExecutor` fixes that after all mods are loaded:

- `NoteCombinedFile` keeps each mod's copy while mods load, for the new format and for legacy mods.
- The file that won the load order stays the base, with its own order, removals and other fields. The entries other mods have and the game's file doesn't are added at the end, the mod closest to the winner first. Names are compared without case. Empty names and names already in the list are skipped, and a misspelled one is copied like any other.
- When nothing is missing, the winning file is used byte for byte. A copy that is damaged (its sha1 doesn't match, or it can't be read) is left out with a warning in the log. A damaged winner is used as it is, without combining.
- What a mod further down removes is ignored, as before.

The 11 different bundle edits we compared (from 34 mods) only add names at the end. The most bundles seen working in one area is 48, in the Winter Palace ballroom. Where the game's limit is, is **unverified**. Option 'Combine Bundle Edits' (`DaiCombineBundleEdits`, on by default). It only combines the bundle edits that applied mods bring, so mods still need the bundle edit files they come with. It doesn't find or add bundles that no mod asks for.

## New hairs in the character creator

A hair on the creator's Hair slider is an entry in several files. A mod that adds one carries each of them whole:

| File | What a new hair adds |
| --- | --- |
| `systems/charactercreation/charactercreationlogicprefab` | a spot (`RuntimeStyleChooser`) whose `_Hair` preset holds the hair's number |
| `da3/actors/morphtargets/<race><sex>targets` | the mesh in `HairMeshAssets`, a list that repeats for every head |
| `da3/actors/party/.../gen_partymember_...` (inquisitor and chargen_npc files of that race and sex) | the hair's bundle in `HairMeshBundles` of every head, at the same number |
| `meshvariationdb_win32` of the creator bundles | the mesh's entry, sorted by the bytes of its guid |

Tested in game with 100 new hairs for human men (numbers 16 to 115, spots 29 to 128). A save remembers the spot on the slider: with another hair in that spot, the save shows that hair, whatever its number is. When the spot is gone, the save still loads and shows one of the game's hairs.

No limit is known. Every hair takes a `BlueprintBundleReference` per head in the player file: 465 in the game's files for human men (11 heads), 231 or less for the others, 496 for human men with the hair patch of Enhanced Character Creation. Human men with 100 new hairs (1565 references, 116 hairs per head, 128 spots) work in game, so `MaxNewHairs` stops at 100 for every race and sex. Only human men are tested, and not 100 hairs together with that patch (1596 references).

A new hair whose mesh has the wrong size in its `resMeta` makes every save and new game load forever, picked or not. The first three numbers of `resMeta` have to add up to the size of the res. Our Editor got that wrong before December 30, 2026 when a project had two or more duplicates of the same mesh.

`CombineDaiHairMods` in `FrostyModExecutor` runs after all mods are loaded and puts the entries of every applied mod together (`DaiHairLists`):

- `NoteCombinedFile` keeps each mod's copy while mods load, for the new format and for legacy mods.
- Per file, the last mod that changes more than its new hairs stays the base (a reordered slider, a changed specialization), otherwise the game's file does. The new hairs of all mods are added to that, and so are spots a mod adds at the end of the slider. What two mods change in the same file apart from that still follows the load order. A new hair that its mod put on one of the game's own spots gets a spot of its own, with a warning, when another mod changes that spot too.
- Hairs are told apart by their bundle name and mesh. When two mods use the same names for different hairs, only the files of the one that wins the load order are in the game, so the other hair is left out with a warning.
- Numbers are given out on every build, the mod that wins the load order first. When a race has more than `MaxNewHairs`, the rest is left out with a warning. Hairs that already have a remembered spot go first.
- Every new hair keeps its spot. The spots are stored per game in the config (`DaiHairSpots`), after ModData is built and only by the Mod Manager. Text that can't be read is kept as `DaiHairSpotsUnreadable`. When a mod is turned off, its spot shows the game's unused hair H (number 3) as long as there are new hairs after it. A hair with the same bundle name but another mesh takes over that spot, since it is most likely a new version of the mod. Once the slider has 100 more spots than the game's or the base mod's, a new hair takes a free one, or else the lowest one whose hair isn't applied, with a warning. All packs share the spots.
- A mod that makes the slider longer or shorter gets its own set of spots, like Enhanced Character Creation, which has 17 for human men instead of 28. The new hairs that have to move sit right after that mod's spots, with a warning, and are back in their old ones once it is gone.
- A mod can come in parts: a slider without its own hair list goes by the list of a mod without a slider, or else by the mod right below it. A hair list without player files goes by the player files of a mod without a hair list, the one whose bundle has the hair's mesh in its MeshVariationDb. A bundle without its own MeshVariationDb is taken from the nearest mod.
- The game's slider for qunari women has a spot with number 5, which is one past the end of its list. It is set to -1 (no hair) when qunari women get new hairs, otherwise it would show the first of them. **Unverified** in game.
- A hair list or player file that is damaged or doesn't fit stops the combining for that race only. A damaged slider or model list stops all of it. Both give a warning, and the last mod's files are used as before.

Option 'Combine Hair Mods' (`DaiCombineHairMods`, on by default). Mods that replace one of the game's hairs aren't touched by this.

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
- A chunk's `firstMip` comes from the `firstMip` key in its meta, read as a little-endian int. When the texture header disagrees, the range is recalculated from the header. In every .daimod we've looked at, texture chunks say `firstMip` 0, `logicalOffset` 0 and cover the whole chunk, even when the header's `firstMip` is higher.
- A .daimod replaces a texture by removing the game's chunk and adding its own under a new id.
- Each chunk also gets an add action for the `chunks` bundle.
- It warns when a game patch changed a file the mod replaces (the .daimod's `originalSha1` against the cache).
- The mod gets the game's `head`, so it doesn't show the "different game version" warning, only when every ebx and res it modifies has an `originalSha1` that matches the game's copy, at least one was checked, and it doesn't add an ebx or res the game already has. Otherwise its game version stays 0. Chunks are not compared.

**Scripted .daimods**: the script is C#, compiled at install with `CSharpCodeProvider` and run in the configuration window (`ConfigWindow`). Its choices can turn resources off or point them at other data. The original .daimod and the chosen settings are kept in `DAI originals\` inside the game's mods folder (`Mods\DragonAgeInquisition` unless a custom mods folder is set), so Reconfigure... can convert it again with new settings.

DAI Mod Manager's own Patch.daimod (title 'Official Patch', author 'Bioware') is its copy of the game patch, not a mod. Installing it is refused, and a converted copy already in a pack is moved to `Mods\DragonAgeInquisition\Blocked` at startup (`DaiOfficialPatch`).

## Save patch version

DAI writes the patch version from `Update\Patch\package.mft` into saves, and won't load a save with a higher one. Saves made with DAI Mod Manager's merged patch carry a higher number. The 'patch version' setting (Options and the Load Profile window) lets the player report a higher number: `DaiPatchVersion.WriteModDataManifest` copies package.mft into ModData with that `Version` on every launch, so changing it needs no rebuild.

## MeshVariationDatabase

DAI's material and texture choices for a mesh live in `MeshVariationDatabase` ebx assets in the bundles (MEA works the same way, the newer games don't use them). The Editor indexes them for the mesh viewer (`FrostyPlugin/Viewport/MeshVariationDb.cs`) and caches that in `Caches\dragonage_mvdb.cache`. From reading the data, a mesh added to a bundle would need matching entries there for its textures to show. **Not tested in game yet.**
