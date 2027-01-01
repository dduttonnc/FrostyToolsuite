# Veilguard and Andromeda

How Dragon Age: The Veilguard (DAV) and Mass Effect: Andromeda (MEA) differ from DAI. Profile details are in [game-data.md](game-data.md).

## Mass Effect: Andromeda

MEA is close to DAI, and most of the shared code paths cover both.

- `StandardAssetLoader`, `MEADeobfuscator`, ebx version 2.
- Patch in `Patch`, and the whole `Update` folder is linked into ModData.
- Applied by `SuperBundleAction` like DAI. The biggest superbundles start first, and bundles no mod touches are copied as raw bytes instead of being decoded and written again (both DAI and MEA only).
- cas.cat has extra header fields and a list of encrypted entries. `WriteArchiveData` keeps them.
- Chunk entries carry `bundledSize`, which the apply sets from the range (or the chunk's size when it has none).
- Texture headers are version 13 (`Texture.Read`). The custom pool id (from version 12) moves the fields after it by 4, so mip count is at 30, first mip at 31, chunk id at 32, mip sizes at 48. Version 13 also adds 16 bytes before the name hash.
- Old .fbmods for MEA stored whole texture chunks. `SplitLegacyTextureChunk` splits them at the header's first mip, the way the Editor's texture import does (`Utils.CompressTexture`). The bundle's `chunkMeta` holds the first mip too (found by `h32`, the hash of the texture's name) and has to match the header, or a split texture can load forever. Old mods don't store it, so it's taken from the header. DAI doesn't do this, see [dai.md](dai.md).
- Steam copies launch through `steam://run` like DAI's.
- Data numbers: cache revision 1, ModData version 4.
- The Editor saves MEA projects and mods in the Frosty 1.0.6 formats, like DAI (see [editor.md](editor.md)).

## Dragon Age: The Veilguard

DAV is a much newer Frostbite and shares little with DAI.

- `CasAssetLoader`, no deobfuscator, ebx version 6 (RIFF ebx, `EbxReaderRiff` and `EbxWriterRiff`).
- Needs a key (`DragonAgeTheVeilguard.key` in Frosty's folder, asked for the first time). Never ship it.
- Everything is in `Data`, there's no Patch or Update folder. ModData rebuilds the `Data` folder layout and links each cas file (`GetBaseLinks`).
- Applied by `CasBundleAction` (`Actions/CasModExecutor.cs`). New data goes into new cas files after the game's.
- The EA app and Steam builds have different `head` numbers and slightly different types, so each has its own SDK (`DragonAgeTheVeilguardSDK` and `DragonAgeTheVeilguardSDK_EA`). The known heads are in `GameVersions` in `ProfilesLibrary.cs`, and need adding to when the game updates. A mod made on one platform that fails on the other gets a message naming the platform.
- The cache is several times bigger than any other game's. `CasAssetLoader.Veilguard.cs` reads each bundle's asset lists straight from its bytes on the worker threads, and `CacheReadStream` reads the cache file in blocks.
- The game's own `chunkMeta` never holds a `firstMip`, so `CasBundleAction` doesn't write one here. The first mip is in the texture header.
- In the toc, each bundle starts with nine big endian numbers: bundle offset and size (both 0 here), offset of the flags, number of entries (the bundle's own one included), three times the offset of the entry list (0x24), 0, and the number of entries again. What the game uses the last one for is unknown.
- Data numbers: cache revision 0, ModData version 9.
- Lists and boxed values in an ebx have a reflection id in the EBXX section. It belongs to the path of fields that leads to the list, not to the asset, and `SharedTypeDescriptors.ebx` lists the ids per path. Mods from before Frosty wrote them have 0 there. Some of those crash the game without DEX (proven in game with two music mods), others work. 'Fill In Missing IDs' puts them in while applying (`EbxReflectionIds`).

### Meshes

What the Editor's mesh import relies on, checked against the whole game in December 2026 (a census of 8,929 meshes and a round trip of 541 outfits):

- Each LOD has named visible sections and unnamed depth sections (ZOnly and Shadow). A section's `MaterialId` is its index in the mesh asset's `Materials` list.
- Most materials have a depth section of their own. A material without one shares another's, and in 99.4% of the game's part LODs that's the first Shadow depth section without UVs. 7,661 depth sections hold two parts or more, none of them with UVs.
- Whether a depth section has `TexCoord0` follows the material's shader. `Character_Wardrobe_Master` has none, `Human_BodySkin_Master` and `Character_Wardrobe_Master_2Sided_Alpha` have it.
- A part is only drawn into the depth pass when the game ships the shader the part's material is linked to together with that depth section's exact vertex layout. The whole-game count gives 431 of those pairs over 131 shaders and 23 layouts, and Replace Shaders used to break the pairing, which is what made imported outfits smear under FSR, XeSS and frame generation. The import, Export Mod, Launch and the Mod Manager's repair now rebuild a mesh's depth copies from its drawn sections to match its links (`DepthCopyRepair`, `ShippedDepthLayouts`). Kill Depth Sections is the one exception: while it is ticked, emptied copies are left empty at the import and at export.
- Body paint and tattoos smear unless every part of the body writes depth, not only the skin. Proven in game: a mesh whose skin copy is right but whose armour copy isn't still has smeared paint.
- `m_unknownHash2` on a depth section is one value per mesh and layout and is never recomputed. A copy that gets a layout the mesh never had keeps the hash of the section it replaces; proven in game on Met's rings.
- `BonesPerVertex` keeps the bone count in its low 4 bits. The high 4 bits are kept as they are (meaning unknown). A vertex's bones fill 8 slots from the end: `BoneIndices` and `BoneWeights` are slots 4 to 7, `BoneIndices2` and `BoneWeights2` slots 0 to 3. Depth sections on LOD 2 to 5 often have only the first pair and a limit of 4, 2 or 1 bones.
- The per-bone bounding boxes and the surface area can stay as the game has them. Rebuilding them on import was tried and changed nothing in game.

### Launch

Like the other newer games, DAV needs Frosty's `CryptBase.dll` in the game folder. On some Windows 10 setups it loaded too late and the game closed about a second after starting.

So by default Frosty also drops a `version.dll` proxy into the game folder (`StartupShim`, built from the C source in `FrostyModSupport/ThirdParty/FrostyStartup/src`). The game imports version.dll at startup, so the proxy loads before any game code. It forwards the real version APIs to `System32\version.dll` and pulls in CryptBase.dll as a load-time dependency. `version.dll.frosty` holds the SHA256 of the copy Frosty installed, so Frosty only ever replaces or removes its own copy and leaves another tool's version.dll alone. The option is 'Veilguard Early Mod Loader' (`EarlyModLoader`, default on). Off removes the proxy.

### Dex mods

Format 7 .fbmods can carry a `DexResource`: a zip of files for DAV Extender (DEX, a separate DAV mod). At the end of the apply, each mod's zip is extracted to `ModData\<pack>\Data\DAVExtender\<mod file name>\`, and that folder is cleared first on every build. DEX itself is a separate install: the Mod Manager's Install menu item just opens its Nexus page. When `d3d11.dll` or `DAVE.asi` is in the DAV game folder, the Mod Manager shows its Dex tab.
