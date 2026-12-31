# The cache

Reading a game's tocs and bundles takes a while, so Frosty does it once and keeps the result in a cache. Both programs use the same files.

## Files

In `Caches\` in Frosty's folder, named after the profile's cache name (see [game-data.md](game-data.md)). Strictly, the main files go in the working folder and the mvdb cache in the exe's folder, which are the same unless Frosty was started from somewhere else.

- `<name>.cache`: every superbundle, bundle, ebx, res and chunk the game has, with sha1s, sizes and where each one is. It is the same for both programs.
- `<name>_ebxindex.cache` (`EbxIndex`): what only the Editor needs about each ebx, which is its type, guid, name as the game writes it and links. It has the same ebx in the same order as the .cache and is read along with it, and is made again when the ebx or `head` don't match. The names and sha1s at its end are only for the list of what a game update changed. Games that only store a type's guid have the guid in here, and the name comes from the SDK at each start.
- `<name>_sbdata.cas`: data from patched binary superbundles, already merged with the base copy (`BinarySbDataHelper.WriteToCache`). DAI has one. If the .cache is kept without it, building ModData breaks, so `CacheTools` always deletes the .cache first.
- `<name>_mvdb.cache`: the Editor's MeshVariationDatabase index, for games that use one (DAI and MEA among them). See [editor.md](editor.md).
- `<name>_typeinfo.cache` (`TypeLibrary`) and `<name>_rootinstances.cache` (RootInstanceEntriesPlugin).

The Mod Manager's Advanced menu has Delete Cache for This Game... (`CacheTools.DeleteGameCache`), which removes all of these for the loaded game.

## Shared Cache Folder

With the option Shared Cache Folder (`SharedCacheFolder`, off by default) every Frosty that has the option uses one folder. `CacheFolder.NameFor` gives the path. Each game gets a folder in it named after its cache name and a hash of the game's path and the cache version, so a second install of a game or a Frosty with another cache version doesn't replace the files. The folders of older cache versions stay until Delete Cache for All Games. The typeinfo file has the SDK's id in its name there. The option counts from the next start, and if the folder can't be used, Frosty's own `Caches\` is used and the log says so.

Files are written next to the old one first and then swapped (`CacheFolder.Write`). `<name>.lock` is held while a cache is read or built, so a second Frosty waits for the first one.

## Header and when it rebuilds

`AssetManager.ReadFromCache` reads:

| Field | Value |
|---|---|
| magic | `0x02005954534F5246` |
| version | `CacheVersion` (4) + `DataVersions.CacheRevision` for the game |
| profile | `Fnv1.HashString(profile key)` |
| head | the game's `head` from layout.toc |

then the superbundle, bundle, ebx, res and chunk lists.

The cache is rebuilt when the file is missing, or the magic, version or profile don't match. When only `head` changed, the game was patched: the old ebx list is kept so the Editor can tell what the patch changed (`AssetManagerImportResult`), and the cache is rebuilt.

A cache with no bundles in it is rebuilt too. Nothing else is checked. A change to the install that doesn't change `head` (a repair, files copied in, a DLC added) leaves the old cache in place, so delete the cache by hand after any change to the game's files.

To make every player's cache for one game rebuild once, raise that game's `CacheRevision` in `FrostySdk/DataVersions.cs`. Only do it in a release that changes what the cache holds for that game.

## Building it

`AssetManager.Initialize`:

1. Creates the profile's loader (`ProfilesLibrary.AssetLoader`, one of the classes in `FrostySdk/Managers/Loaders`).
2. `LoadAssets` calls the loader's `Load`. The Standard, Cas and Manifest loaders run through `LoadPipeline`: tocs are read ahead and bundles are parsed in batches on `WorkerPool`, then handed back in the original order. DAI's `LegacyAssetLoader` has its own read-ahead that works the same way. The order matters, since it decides which copy of an asset is kept. The Fifa, Anthem, PvZ and Edge loaders read one at a time.
3. Writes `_sbdata.cas`.
4. Writes the .cache.
5. The Editor (`additionalStartup`) then uses the index file, or makes it (`DoEbxIndexing`). The ebx are read on `WorkerPool` in the order they are on the drive, many with one read, and only their headers are looked at (`EbxHeader`). Patched ebx and anything unusual go through `EbxReader` one at a time. The results are put together in list order, since that decides which of two ebx with the same guid is kept. A .cache from an older Editor has the guids in it already and is used as it is.

`LoadTimings` collects per-step times for the log. The Editor adds a line for the whole start, with the type info and the strings too (`LoadDetailsPanel`). Veilguard has its own faster bundle reader (`CasAssetLoader.Veilguard.cs`). Every game's cache is read in blocks (`CacheReadStream`).

## The cache and applying mods

The mod executor needs the same asset lists. In the Mod Manager it reuses the already loaded `App.AssetManager` when it belongs to the same game folder and `head`. The Editor always loads its own.
