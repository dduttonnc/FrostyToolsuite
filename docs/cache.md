# The cache

Reading a game's tocs and bundles takes a while, so Frosty does it once and keeps the result in a cache. Both programs use the same files.

## Files

In `Caches\` in Frosty's folder, named after the profile's cache name (see [game-data.md](game-data.md)). Strictly, the main files go in the working folder and the mvdb cache in the exe's folder, which are the same unless Frosty was started from somewhere else.

- `<name>.cache`: every superbundle, bundle, ebx, res and chunk the game has, with sha1s, sizes and where each one is.
- `<name>.cache.tmp`: the .cache while it is being written. It gets its real name once it's complete.
- `<name>_sbdata.cas`: data from patched binary superbundles, already merged with the base copy (`BinarySbDataHelper.WriteToCache`). DAI has one. If the .cache is kept without it, building ModData breaks, so `CacheTools` always deletes the .cache first.
- `<name>_mvdb.cache`: the Editor's MeshVariationDatabase index, for games that use one (DAI and MEA among them). See [editor.md](editor.md).
- `<name>_typeinfo.cache` (`TypeLibrary`) and `<name>_rootinstances.cache` (RootInstanceEntriesPlugin).

The Mod Manager's Advanced menu has Delete Cache for This Game... (`CacheTools.DeleteGameCache`), which removes all of these for the loaded game.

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
4. Then it depends on `additionalStartup`. The Mod Manager and the mod executor pass false and the .cache is written straight away. The Editor passes true: it indexes the ebx first (reads each one's guid and type, `DoEbxIndexing`) and writes the .cache after that.

Game files are read through `GameFileStream`, which waits and tries again when the drive stops answering. If it stays that way, `DriveNotAnsweringException` ends the load before a cache is saved. Loaders skip a superbundle whose toc doesn't exist, so use `GameDrive.Exists` for game files there. `File.Exists` also says no when the drive doesn't answer.

`LoadTimings` collects per-step times for the log. Veilguard has its own faster bundle reader (`CasAssetLoader.Veilguard.cs`) and reads its much bigger cache in blocks (`CacheReadStream`).

## The cache and applying mods

The mod executor needs the same asset lists. In the Mod Manager it reuses the already loaded `App.AssetManager` when it belongs to the same game folder and `head`. The Editor always loads its own.
