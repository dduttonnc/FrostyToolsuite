# Mod formats

## .fbmod (binary, versions 1 to 7)

Written by the Editor's Export Mod (`FrostyModWriter.WriteProject`), read by `FrostyModReader`. Little endian.

| Offset | Type | Field |
|---|---|---|
| 0 | u64 | magic `0x01005954534F5246` |
| 8 | u32 | version (7 now, see below) |
| 12 | i64 | offset of the data table |
| 20 | i32 | number of data table entries |
| 24 | byte + chars | profile key, length first |
| | i32 | game `head` it was made on |
| | strings | title, author, category, version, description, null terminated. Then link (v5+) and Dex resource name (v7+) |
| | i32 | resource count, then the resources |
| table | 16 bytes each | i64 offset and i64 size, offsets counted from the end of the table |

The reader refuses a mod whose profile key isn't the loaded game's, or whose version is newer than `FrostyMod.Version`.

The first resources are always Embedded ones: the icon, four screenshots, and (v7+) `DexResource`. Then come added bundles, ebx, res, chunks and what plugins add.

A last Embedded resource named `NoEditorImport`, with data index -1, means the creator doesn't want the mod imported into an editor. This Editor refuses to import or open it. Nothing else about the mod changes, and Mod Managers can ignore it. Other tools are welcome to respect it too: look for the name, not the position.

Each resource starts with a type byte (`ModResourceType`: Embedded, Ebx, Res, Chunk, Bundle, FsFile) and then `BaseModResource`:

- i32 data index, -1 when the resource carries no data
- name (before v4, only when there is data)
- if there is data: sha1, i64 size, flags byte, i32 handler hash, user data string (v3+)
- the hashes of bundles to add the asset to. Before v4 there were two lists, only when there is data, and the first (the bundles it already sat in) is skipped.

Flags: `0x01` inline, `0x02` toc chunk, `0x04` written by the Editor for unchanged manifest chunks (unused when applying, as far as we can see), `0x08` added (a new asset, not a change to one the game has).

Extra fields: res has `resType`, `resRid` and `resMeta`. Chunks have `rangeStart`, `rangeEnd`, `logicalOffset`, `logicalSize`, `h32`, `firstMip`, and (v6+) the superbundles to add the chunk to. Bundles have their name and superbundle.

Since v4 a mod only lists the bundles an asset is **added** to. The bundles it's already in come from the game's cache at apply time, so a modded asset reaches every bundle that holds it.

A resource with a handler hash isn't plain data: a plugin's custom handler (`RegisterCustomHandler`) merges it with the other mods' changes at apply time, for example the localized string tables in BiowareLocalizationPlugin.

Version history, from the comment in `FrostyMod.cs`:

| Version | Change |
|---|---|
| FBMOD, FBMODV1, FBMODV2 | the older DbObject formats (below) |
| 1 | start of the binary format |
| 2 | merging of res files like ShaderBlockDepot |
| 3 | user data |
| 4 | only added-to bundles are stored |
| 5 | mod page link |
| 6 | superbundle ids for toc chunks |
| 7 | Dex (DAV Extender) resources |

The Editor saves version 5 for DAI and MEA and 7 for the rest, unless 'Always Save In The Newest Format' is on. See [editor.md](editor.md).

## Legacy .fbmod (FBMOD, FBMODV1 to FBMODV3)

A `DbObject` (Frostbite's own binary key/value format, `DbReader`) with `magic`, `gameProfile`, `gameVersion`, the details, a `resources` list and an `actions` list. Data sits in `<mod name>_01.archive` (and `_02`...), found by each resource's `archiveIndex`, `archiveOffset` and `compressedSize`. A resource without `archiveIndex` points into a game file instead (`file`, `offset`).

Each action is `resourceId`, `type` (`add`, `modify` or `remove`) and `bundle` (a bundle name). Unlike the binary format, a legacy mod lists every bundle itself, so on its own it only reaches the bundles its author knew about. For DAI the executor fills in the rest, see [dai.md](dai.md).

A bundle named `chunks` is a special case. For DAI it stands for the chunk superbundles, other games ignore it.

The executor reads these in `ProcessLegacyModResources`. It parses the version from the magic with `int.Parse(magic.Replace("FBMODV", ""))`, so a mod with the plain `FBMOD` magic would fail there. Converted .daimods are written in this format (FBMODV3), see [dai.md](dai.md).

The Editor imports them through `ProjectImport.ReadOldFbmod` (`FrostyPlugin/OldModImport.cs`).

## .fbcollection

A collection of mods that sit next to it: magic `0x46434F4C`, version 1, then offsets of a JSON manifest (title, author, version, `mods`, `modVersions`...), an icon and screenshots (`FrostyModCollection`). A mod is only included when its version matches the one in the manifest (the build logs a warning for the others), and a missing mod file is an error.

## .daimod

DAI Mod Manager's format. Frosty doesn't apply it directly: the Mod Manager converts it to a legacy .fbmod when it's installed. Layout and conversion are in [dai.md](dai.md).
