# Veilguard cloth

How Dragon Age: The Veilguard stores a cloth mesh (cape, skirt, hair with physics, jewelry), as far as we have decoded it. What the Editor does with it on mesh import is in [editor.md](editor.md#veilguard-cloth-meshes).

The layouts below were checked against the game's own files: 667 cloth meshes and 569 simulation files. What the game does with a field is only stated where it was tested in game. The rest is marked **unverified**.

## The three assets

A `ClothObjectBlueprint` holds a `ClothEntityData` that names three assets:

| Field | Asset | Res |
|---|---|---|
| `Mesh` | `SkinnedMeshAsset`, named `X_mesh` | `MeshSet` |
| `ClothWrapping` | `ClothWrappingAsset`, named `X_ClothWrappingAsset` | `EAClothEntityData` (0x85ea8656) |
| `Cloth` | `ClothAsset` | `EAClothAssetData` (0x85ac783d), through the `ClothAssetResource` field |

- The mesh and the wrapping come in pairs: 667 of each.
- The simulation is shared more: 569 files. 164 meshes use a simulation that at least one other mesh also uses (66 shared files, up to 7 meshes on one), for example a character's variant of a generic outfit.
- Both res types start with the same 16 bytes: `BNRY`, a big-endian 2, `LTLE`, then a 32 bit 1. Nearly every array in them starts with a 32 bit 1 and its count.

## Mesh vertex data

A cloth mesh section has two extra vertex elements:

- `BlendWeights` (one float): how much the vertex follows the cloth. 0 means the vertex follows the bones only (tested in game). The game's meshes have many such vertices.
- `RegionIds` (one int).

FBX export writes both as vertex colour layers with those names, red channel, 8 bits. So a region id above 255 doesn't survive the FBX (107 game meshes have them), and the blend is rounded to 1/255.

## Wrapping res (`EAClothEntityData`)

Ties every mesh vertex to the simulation.

| Part | Layout |
|---|---|
| Header, 24 bytes | the 16 bytes above, a 1, then the LOD count at +20 |
| Per LOD, 52 byte header | vertex count at +4, entry size at +12 (12 or 64), weight size at +24 (4 or 32) |
| Per LOD, weights | weight size bytes for every vertex |
| Per LOD, point numbers | 16 bit numbers for every vertex, entry size minus weight size bytes each |
| Trailer | rigid pieces, see below |

- Entries are in vertex buffer order over all sections of the LOD. The count must equal the mesh LOD's vertex total, or the cloth explodes in game (tested).
- **12 byte entry** (653 meshes): 3 weight bytes, 1 blend byte, 4 point numbers. The fourth weight is 255 minus the other three. The blend byte is the mesh's `BlendWeights` times 255, rounded down, in every game file.
- **64 byte entry** (14 meshes): 32 bytes of weights and 16 point numbers. By the sizes that is 15 weights and the blend at 16 bits each, which is **unverified**.
- A **point number** is a triangle slot of the simulation (see the triangle list below). A number at or past the simulation's slot count is a rigid piece.
- A vertex with blend 0 still has a normal entry in the game's files.
- A repainted blend has to be written to the blend byte here as well as to the mesh. With both changed, a part painted to 0 follows the bones in game (tested).

### Rigid pieces

Clasps, pendants and other stiff parts hang on the cloth as rigid pieces. All vertices of a piece use the piece's number four times with full weight.

The trailer holds them, in two halves. All numbers are 32 bit:

| Part | Layout |
|---|---|
| Start | a 1 and the LOD count |
| Per LOD | a 1, the piece count, a slot count, 8 bytes per piece, then that many triangle slot numbers: the slots the pieces ride on (one or two per piece where we looked) |
| Then | a 1 and the LOD count again |
| Per LOD | a 1, the piece count, a 1, then one matrix per piece (four rows of three floats, each row after a 1) |

This reads to the last byte on all 667 wrappings. A mesh without rigid pieces has a trailer of 16 bytes plus 24 per LOD, 160 for six LODs. 98 meshes have rigid pieces. The trailer doesn't change with the vertex count. What the 8 bytes per piece hold and how the piece matrix is built are **unverified**.

## Simulation res (`EAClothAssetData`)

In file order. Nothing is aligned: single bytes sit between the settings, so later offsets are odd.

| Part | Holds |
|---|---|
| 0x00, 32 bytes | the 16 bytes above, then 0x30, 1, 1, 0 as 32 bit numbers. Same in every file |
| 0x20, 167 bytes | solver settings. The first float is gravity (-9.81 in about half the files). The rest is not labelled |
| 0xC7 | two 32 bit counts: the point count plus 2, and the size of the first point group |
| 0xCF | rest positions: a 16 byte header (1, point count, 0, 1), then x, y, z, 0 for every point from 0xDF on, model space, metres |
| next | normals: the same 16 byte header, then x, y, z, 1 for every point |
| next | three link blocks. Each: a 1, a count, one more number, then all first points (16 bit), all second points, all rest lengths (float) |
| next | two float arrays with one value per point, padded to a multiple of 8 |
| next | tether sets (0 to 10): a 1 and the set count, then per set the same layout as a link block |
| next | 13 bytes per tether set (a 1, a flag byte and two floats), then a table that lists every point number once |
| next | a header, then the triangle list: 4 numbers of 16 bits per slot (three points and a flag mask). The slot count is a multiple of 8, and unused slots hold the point count three times |
| middle | point to triangle tables, a bone list, bone numbers and bone weights per point (4 or 8 each where we looked), collision shapes fixed to bones (rotation, position, sizes, bone), and small arrays per point |
| end | 12 bytes (1, slot count, 1), then 64 bytes per triangle slot: a matrix of four rows, each a 32 bit 1 and three floats |

What holds in every file:

- A link's rest length is the distance between its two rest positions, to the last digit.
- A tether's length is the straight distance between its two points.
- Link and tether counts are multiples of 8, and the float arrays per point are padded to a multiple of 8. The extra entries are filler (repeated pairs in the lists we looked at), so leave them alone.
- Every point after the first group has a value above 0 in the first of the two float arrays. In 482 files every point of the first group has 0 there. Our reading is that the first group is pinned to the bones and the rest is simulated, **unverified**.
- The triangle matrix of an unused slot is the identity. Seven triangles in the whole game have two points in the same place, and their matrix is all zeros.

The middle section is about 43% of all bytes. We know what kinds of data are in it, not every field.

## How a vertex follows the cloth

Each simulation triangle has a frame: the edge from its first to its second point, the unit normal scaled to that edge's length, the edge from its first to its third point, with the origin at the triangle's centre. The matrix stored for the slot is the inverse of that frame at rest. This fits all 162,887 triangles in the game.

So a mesh vertex is skinned to up to 4 triangles (16 in the 64 byte kind) the way it would be to bones. It doesn't have to lie on the cloth, and a vertex far from its triangles swings on a long lever. That matches what we saw in game: geometry moved away from the cloth it follows spikes and moves on its own. The game does use the stored matrix, and doesn't build its own at load. Tested in game on one cape: with the lower simulation points moved down and the stored matrices left alone, the mesh hung visibly lower. With the matrices recalculated for the moved points, it hung where it always does.

## What depends on the cloth's shape

The dragon wings share one structure over several shapes. Between two of them only these differ:

1. rest positions
2. normals
3. the rest lengths of the three link blocks
4. tether lengths
5. one float array per point in the middle section: the length of a path along the first link block back to the first point group. The game goes outward from the first group one link at a time, and a point takes the shortest way through the points one step nearer, which is not always the shortest way overall. Added up in single precision, that rule gives every value of all 556 files that have a first group and points outside it, to the last bit. 11 files have no first group (rings, bracelets, a hair card, a feather and a few more), and we haven't found the rule for their array
6. the triangle matrices

The index tables, bone weights, collision shapes and the two float arrays after the links are the same. The normals equal the triangles' area weighted normals in 492 files and not in the other 77.

Tested in game on one cape: the lower half of the simulation points moved down by up to 16 cm, with numbers 1 to 5 recalculated, once with the game's triangle matrices and once with new ones. The game loaded both and the cloth moved normally. A second test followed a mesh edit: the hanging part of the cape was reshaped by up to 18 cm, the simulation points outside the first group were moved along with it and numbers 1 to 6 rewritten to match. In game the cape kept its new shape and moved normally. With the game's own simulation file the same mesh came out creased.

The Editor can do this on mesh import: see Reshape Cloth Simulation in [editor.md](editor.md#veilguard-cloth-meshes).
